using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>
/// Shows the stock player's body standing on the playtest spawn point alongside its facing arrow.
/// See docs/playtest.md.
/// </summary>
internal sealed class SpawnMarker(GameManager game, ManualLogSource log, Transform parent, int layer) : IDisposable
{
    private readonly GeneratedMeshes meshes = new();
    private Material? guideMaterial;
    private PlayerModelBindings.PlayerModel? model;
    private bool failed;

    /// <summary>Height of the player capsule, or a default before the model exists.</summary>
    internal float Height => model?.Height ?? 1.8f;

    /// <summary>
    /// Place the model with its feet on the pose, or hide it when the pose is null.
    /// Returns true when the model is visible, so the caller can draw the arrow at its feet.
    /// </summary>
    internal bool Show(Pose? pose)
    {
        if (pose is not { } spawn)
        {
            if (model is { } hidden && hidden.Root != null) hidden.Root.SetActive(false);
            return false;
        }
        if (model == null && !failed) Build();
        if (model is not { } shown || shown.Root == null) return false;
        Vector3 forward = Vector3.ProjectOnPlane(spawn.rotation * Vector3.forward, Vector3.up);
        Quaternion yaw = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
        shown.Root.transform.SetLocalPositionAndRotation(spawn.position + Vector3.up * shown.FeetOffset, yaw);
        shown.Root.SetActive(true);
        return true;
    }

    private void Build()
    {
        try
        {
            PlayerModelBindings.PlayerModel player = PlayerModelBindings.Create(game, parent, layer);
            model = player;
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader != null)
            {
                // Keep the guide visible through closed roofs and the opaque LOD shell.
                guideMaterial = new Material(shader) { name = "Map Builder Entry", renderQueue = (int)RenderQueue.Overlay };
                guideMaterial.SetColor("_Color", ViewportGuides.MissingColor);
                guideMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
                guideMaterial.SetInt("_ZWrite", 0);
                guideMaterial.SetInt("_Cull", (int)CullMode.Off);
            }
            else guideMaterial = ViewportWireframe.CreateUnlitWireMaterial("Map Builder Entry", ViewportGuides.MissingColor);
            if (guideMaterial == null) return;
            var suit = player.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (suit == null) throw new InvalidOperationException("The stock player model has no skinned suit.");
            // The baked pose is readable even when the imported mesh is GPU-only. Normalize the
            // stock rig's import scale to the player capsule and seat the feet at Entry.
            Mesh baked = new();
            try
            {
                suit.BakeMesh(baked);
                Vector3[] vertices = baked.vertices;
                Quaternion rotation = Quaternion.Inverse(player.Root.transform.rotation) * suit.transform.rotation;
                for (int index = 0; index < vertices.Length; index++) vertices[index] = rotation * vertices[index];
                baked.vertices = vertices;
                baked.RecalculateBounds();
                Bounds bounds = baked.bounds;
                if (bounds.size.y < 0.001f) throw new InvalidOperationException("The stock suit pose has no height.");
                float scale = player.Height / bounds.size.y;
                var feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                for (int index = 0; index < vertices.Length; index++)
                {
                    vertices[index] = (vertices[index] - feet) * scale - Vector3.up * player.FeetOffset;
                }
                baked.vertices = vertices;
                baked.RecalculateBounds();
                Mesh? edges = ViewportWireframe.BuildWireframeEdgeMesh(baked, coplanarDot: 0.92f);
                if (edges == null) throw new InvalidOperationException("The stock suit pose has no drawable edges.");
                meshes.Own(edges);
                foreach (Renderer renderer in player.Root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                var wire = new GameObject("Entry wireframe") { layer = layer };
                wire.transform.SetParent(player.Root.transform, false);
                wire.AddComponent<MeshFilter>().sharedMesh = edges;
                MeshRenderer outline = wire.AddComponent<MeshRenderer>();
                outline.sharedMaterial = guideMaterial;
                outline.shadowCastingMode = ShadowCastingMode.Off;
                outline.receiveShadows = false;
            }
            finally { Object.Destroy(baked); }
        }
        catch (Exception error)
        {
            failed = true;
            if (model is { } created && created.Root != null)
            {
                created.Root.SetActive(false);
                Object.Destroy(created.Root);
            }
            model = null;
            Dispose();
            log.LogWarning($"[internals] Spawn marker player model unavailable, using the arrow: {error.Message}");
        }
    }

    public void Dispose()
    {
        meshes.Release();
        if (guideMaterial != null) Object.Destroy(guideMaterial);
    }
}
