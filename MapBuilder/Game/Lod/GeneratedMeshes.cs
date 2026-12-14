using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapBuilder;

/// <summary>Owns runtime shell meshes from allocation through teardown.</summary>
internal sealed class GeneratedMeshes
{
    private readonly List<Mesh> meshes = [];

    internal void Own(Mesh mesh) => meshes.Add(mesh);

    internal Mesh Allocate(string name)
    {
        var mesh = new Mesh();
        Own(mesh);
        mesh.name = name;
        mesh.indexFormat = IndexFormat.UInt32;
        return mesh;
    }

    internal void Release()
    {
        foreach (Mesh mesh in meshes)
        {
            if (mesh != null) Object.Destroy(mesh);
        }
        meshes.Clear();
    }
}
