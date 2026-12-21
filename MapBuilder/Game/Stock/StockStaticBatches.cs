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
                    byte[] data = vertices[stream].AsSpan(startVertex * stride, vertexCount * stride).ToArray();
                    TransformAttribute(data, stride, stream, VertexAttribute.Position, toLocal, mirrored);
                    TransformAttribute(data, stride, stream, VertexAttribute.Normal, normalToLocal, mirrored);
                    TransformAttribute(data, stride, stream, VertexAttribute.Tangent, toLocal, mirrored);
                    result.SetVertexBufferData(data, 0, 0, data.Length, stream);
                }
                result.subMeshCount = count;
                for (int i = 0; i < count; i++)
                {
                    SubMeshDescriptor submesh = submeshes[i];
                    var localIndices = new int[submesh.indexCount];
                    for (int j = 0; j < localIndices.Length; j++)
                    {
                        int index = submesh.indexStart + j;
                        int vertex = mesh.indexFormat == IndexFormat.UInt16
                            ? BitConverter.ToUInt16(indices, index * sizeof(ushort))
                            : BitConverter.ToInt32(indices, index * sizeof(int));
                        localIndices[j] = vertex + submesh.baseVertex - startVertex;
                    }
                    if (mirrored && submesh.topology == MeshTopology.Triangles)
                    {
                        for (int j = 0; j < localIndices.Length; j += 3)
                            (localIndices[j + 1], localIndices[j + 2]) = (localIndices[j + 2], localIndices[j + 1]);
                    }
                    result.SetIndices(localIndices, submesh.topology, i, calculateBounds: false);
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

        private void TransformAttribute(byte[] data, int stride, int stream, VertexAttribute attribute,
            Matrix4x4 matrix, bool mirrored)
        {
            if (!mesh.HasVertexAttribute(attribute) || mesh.GetVertexAttributeStream(attribute) != stream) return;
            VertexAttributeFormat format = mesh.GetVertexAttributeFormat(attribute);
            if (format is not (VertexAttributeFormat.Float32 or VertexAttributeFormat.Float16))
                throw new InvalidDataException($"Unsupported static batch {attribute} format {format}.");

            bool half = format == VertexAttributeFormat.Float16;
            int componentSize = half ? sizeof(ushort) : sizeof(float);
            int offset = mesh.GetVertexAttributeOffset(attribute);
            bool flipTangentSign = mirrored && attribute == VertexAttribute.Tangent;
            for (int index = offset; index < data.Length; index += stride)
            {
                var value = new Vector3(ReadComponent(index), ReadComponent(index + componentSize),
                    ReadComponent(index + 2 * componentSize));
                value = attribute == VertexAttribute.Position
                    ? matrix.MultiplyPoint3x4(value) : matrix.MultiplyVector(value).normalized;
                WriteComponent(index, value.x);
                WriteComponent(index + componentSize, value.y);
                WriteComponent(index + 2 * componentSize, value.z);
                if (flipTangentSign)
                {
                    int sign = index + 3 * componentSize;
                    WriteComponent(sign, -ReadComponent(sign));
                }
            }

            float ReadComponent(int index) =>
                half ? Mathf.HalfToFloat(BitConverter.ToUInt16(data, index)) : BitConverter.ToSingle(data, index);

            void WriteComponent(int index, float value)
            {
                if (half) BitConverter.TryWriteBytes(data.AsSpan(index), Mathf.FloatToHalf(value));
                else BitConverter.TryWriteBytes(data.AsSpan(index), value);
            }
        }
    }
}
