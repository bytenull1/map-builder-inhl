using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>Recovers object-local meshes from build-time batches while the authored scene transforms are intact.</summary>
internal sealed class StockStaticBatches(List<Mesh> ownedMeshes, ManualLogSource? log)
{
    private readonly Dictionary<Mesh, BatchData?> buffers = [];
    private readonly HashSet<Mesh> reportedSlices = [];

    internal void RestoreMesh(Transform source, Transform copy, string path)
    {
        if (!source.TryGetComponent(out MeshRenderer renderer) || !renderer.isPartOfStaticBatch ||
            !source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;

        Mesh batch = filter.sharedMesh;
        MeshFilter target = copy.GetComponent<MeshFilter>();
        MeshRenderer targetRenderer = copy.GetComponent<MeshRenderer>();
        StockDefaultsBindings.ClearStaticBatch(targetRenderer);
        // An unavailable slice must never be projected as the whole scene mesh.
        target.sharedMesh = null;
        if (!buffers.TryGetValue(batch, out BatchData? data))
        {
            try { data = new BatchData(batch); }
            catch (Exception error)
            {
                log?.LogWarning($"[assets] Could not read static batch '{batch.name}' at {path}: {error.Message}");
            }
            buffers.Add(batch, data);
        }
        if (data == null) return;

        try
        {
            Material[] materials = renderer.sharedMaterials;
            Matrix4x4 toLocal = source.worldToLocalMatrix * StockDefaultsBindings.BatchToWorld(renderer);
            Mesh mesh = data.Extract(source.name, renderer.subMeshStartIndex, materials.Length, toLocal);
            ownedMeshes.Add(mesh);
            target.sharedMesh = mesh;
            targetRenderer.sharedMaterials = materials;
        }
        catch (Exception error)
        {
            if (reportedSlices.Add(batch))
                log?.LogWarning($"[assets] Could not restore static batch '{batch.name}' at {path}: {error.Message}");
        }
    }

    private sealed class BatchData
    {
        private readonly Mesh mesh;
        private readonly byte[][] vertices;
        private readonly byte[] indices;
        private readonly VertexAttributeDescriptor[] attributes;
        private byte[] vertexScratch = [];
        private int[] indexScratch = [];

        internal BatchData(Mesh mesh)
        {
            this.mesh = mesh;
            attributes = mesh.GetVertexAttributes();
            vertices = new byte[mesh.vertexBufferCount][];
            if (mesh.isReadable)
            {
                using Mesh.MeshDataArray snapshot = Mesh.AcquireReadOnlyMeshData(mesh);
                for (int stream = 0; stream < vertices.Length; stream++)
                    vertices[stream] = snapshot[0].GetVertexData<byte>(stream).ToArray();
                indices = snapshot[0].GetIndexData<byte>().ToArray();
                return;
            }
            // Build-time batches are GPU-only. Read each buffer once during the scene snapshot.
            for (int stream = 0; stream < vertices.Length; stream++)
            {
                using GraphicsBuffer vertexBuffer = mesh.GetVertexBuffer(stream);
                vertices[stream] = Read(vertexBuffer);
            }
            using GraphicsBuffer indexBuffer = mesh.GetIndexBuffer();
            indices = Read(indexBuffer);
        }

        private static byte[] Read(GraphicsBuffer buffer)
        {
            var bytes = new byte[checked(buffer.count * buffer.stride)];
            buffer.GetData(bytes);
            return bytes;
        }

        internal Mesh Extract(string name, int first, int count, Matrix4x4 toLocal)
        {
            if (first < 0 || count <= 0 || count > mesh.subMeshCount - first)
                throw new InvalidDataException("Invalid static batch submesh range.");

            int startVertex = int.MaxValue;
            int endVertex = 0;
            var submeshes = new SubMeshDescriptor[count];
            for (int i = 0; i < count; i++)
            {
                SubMeshDescriptor submesh = mesh.GetSubMesh(first + i);
                submeshes[i] = submesh;
                startVertex = Math.Min(startVertex, submesh.firstVertex);
                endVertex = Math.Max(endVertex, submesh.firstVertex + submesh.vertexCount);
            }
            int vertexCount = endVertex - startVertex;
            if (vertexCount <= 0 || endVertex > mesh.vertexCount)
                throw new InvalidDataException("Invalid static batch vertex range.");

            var result = new Mesh { name = name, indexFormat = mesh.indexFormat };
            try
            {
                result.SetVertexBufferParams(vertexCount, attributes);
                Matrix4x4 normalToLocal = toLocal.inverse.transpose;
                bool mirrored = toLocal.determinant < 0f;
                for (int stream = 0; stream < vertices.Length; stream++)
                {
                    int stride = mesh.GetVertexBufferStride(stream);
                    int byteLength = vertexCount * stride;
                    if (vertexScratch.Length < byteLength) vertexScratch = new byte[byteLength];
                    Buffer.BlockCopy(vertices[stream], startVertex * stride, vertexScratch, 0, byteLength);
                    TransformAttribute(vertexScratch, byteLength, stride, stream, VertexAttribute.Position, toLocal, mirrored);
                    TransformAttribute(vertexScratch, byteLength, stride, stream, VertexAttribute.Normal, normalToLocal, mirrored);
                    TransformAttribute(vertexScratch, byteLength, stride, stream, VertexAttribute.Tangent, toLocal, mirrored);
                    result.SetVertexBufferData(vertexScratch, 0, 0, byteLength, stream);
                }
                result.subMeshCount = count;
                bool is16Bit = mesh.indexFormat == IndexFormat.UInt16;
                for (int i = 0; i < count; i++)
                {
                    SubMeshDescriptor submesh = submeshes[i];
                    int indexCount = submesh.indexCount;
                    if (indexScratch.Length < indexCount) indexScratch = new int[indexCount];
                    int vertexDelta = submesh.baseVertex - startVertex;
                    int indexStart = submesh.indexStart;
                    if (is16Bit)
                    {
                        for (int j = 0; j < indexCount; j++)
                            indexScratch[j] = BitConverter.ToUInt16(indices, (indexStart + j) * sizeof(ushort)) + vertexDelta;
                    }
                    else
                    {
                        for (int j = 0; j < indexCount; j++)
                            indexScratch[j] = BitConverter.ToInt32(indices, (indexStart + j) * sizeof(int)) + vertexDelta;
                    }
                    if (mirrored && submesh.topology == MeshTopology.Triangles)
                    {
                        for (int j = 0; j < indexCount; j += 3)
                            (indexScratch[j + 1], indexScratch[j + 2]) = (indexScratch[j + 2], indexScratch[j + 1]);
                    }
                    result.SetIndices(indexScratch, 0, indexCount, submesh.topology, i, calculateBounds: false);
                }
                result.RecalculateBounds();
                return result;
            }
            catch
            {
                Object.Destroy(result);
                throw;
            }
        }

        private void TransformAttribute(byte[] data, int byteLength, int stride, int stream, VertexAttribute attribute,
            Matrix4x4 matrix, bool mirrored)
        {
            if (!mesh.HasVertexAttribute(attribute) || mesh.GetVertexAttributeStream(attribute) != stream) return;
            VertexAttributeFormat format = mesh.GetVertexAttributeFormat(attribute);
            if (format is not (VertexAttributeFormat.Float32 or VertexAttributeFormat.Float16))
                throw new InvalidDataException($"Unsupported static batch {attribute} format {format}.");

            int offset = mesh.GetVertexAttributeOffset(attribute);
            bool isPosition = attribute == VertexAttribute.Position;
            bool flipTangentSign = mirrored && attribute == VertexAttribute.Tangent;
            if (format == VertexAttributeFormat.Float32)
            {
                for (int index = offset; index < byteLength; index += stride)
                {
                    var value = new Vector3(
                        BitConverter.ToSingle(data, index),
                        BitConverter.ToSingle(data, index + sizeof(float)),
                        BitConverter.ToSingle(data, index + 2 * sizeof(float)));
                    value = isPosition ? matrix.MultiplyPoint3x4(value) : matrix.MultiplyVector(value).normalized;
                    BitConverter.TryWriteBytes(data.AsSpan(index, sizeof(float)), value.x);
                    BitConverter.TryWriteBytes(data.AsSpan(index + sizeof(float), sizeof(float)), value.y);
                    BitConverter.TryWriteBytes(data.AsSpan(index + 2 * sizeof(float), sizeof(float)), value.z);
                    if (flipTangentSign)
                    {
                        int sign = index + 3 * sizeof(float);
                        BitConverter.TryWriteBytes(data.AsSpan(sign, sizeof(float)), -BitConverter.ToSingle(data, sign));
                    }
                }
            }
            else
            {
                for (int index = offset; index < byteLength; index += stride)
                {
                    var value = new Vector3(
                        Mathf.HalfToFloat(BitConverter.ToUInt16(data, index)),
                        Mathf.HalfToFloat(BitConverter.ToUInt16(data, index + sizeof(ushort))),
                        Mathf.HalfToFloat(BitConverter.ToUInt16(data, index + 2 * sizeof(ushort))));
                    value = isPosition ? matrix.MultiplyPoint3x4(value) : matrix.MultiplyVector(value).normalized;
                    BitConverter.TryWriteBytes(data.AsSpan(index, sizeof(ushort)), Mathf.FloatToHalf(value.x));
                    BitConverter.TryWriteBytes(data.AsSpan(index + sizeof(ushort), sizeof(ushort)), Mathf.FloatToHalf(value.y));
                    BitConverter.TryWriteBytes(data.AsSpan(index + 2 * sizeof(ushort), sizeof(ushort)), Mathf.FloatToHalf(value.z));
                    if (flipTangentSign)
                    {
                        int sign = index + 3 * sizeof(ushort);
                        BitConverter.TryWriteBytes(data.AsSpan(sign, sizeof(ushort)),
                            Mathf.FloatToHalf(-Mathf.HalfToFloat(BitConverter.ToUInt16(data, sign))));
                    }
                }
            }
        }
    }
}
