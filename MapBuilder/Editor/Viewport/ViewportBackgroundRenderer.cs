using System;
using BepInEx.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal enum ViewportBackground { NeutralGray, Space, Blueprint }


internal sealed class ViewportBackgroundRenderer(ConfigEntry<ViewportBackground> setting, WorkspaceGrid grid,
    Func<string, GameObject> createChild) : IDisposable
{
    internal static readonly string[] Names = ["Neutral Gray", "Space", "Blueprint"];
    private GameObject? starField;
    private Mesh? starMesh;
    private Material? starMaterial;

    internal ViewportBackground Current => setting.Value;

    internal void UpdatePosition(Camera camera)
    {
        if (starField == null) return;
        bool showStars = Current == ViewportBackground.Space && !camera.orthographic;
        if (starField.activeSelf != showStars) starField.SetActive(showStars);
        if (showStars) starField.transform.position = camera.transform.position;
    }

    internal void Select(ViewportBackground background, Camera camera)
    {
        setting.Value = background;
        Apply(camera);
    }

    internal void Apply(Camera camera)
    {
        var (background, minor, major) = setting.Value switch
        {
            ViewportBackground.Space => (new Color32(9, 11, 16, 255), new Color32(43, 47, 54, 255), new Color32(64, 71, 81, 255)),
            ViewportBackground.Blueprint => (new Color32(28, 65, 97, 255), new Color32(52, 90, 118, 255), new Color32(78, 120, 148, 255)),
            _ => (new Color32(66, 66, 66, 255), new Color32(86, 86, 86, 255), new Color32(111, 111, 111, 255))
        };
        camera.backgroundColor = background;
        if (grid.MinorMaterial != null) grid.MinorMaterial.color = minor;
        if (grid.MajorMaterial != null) grid.MajorMaterial.color = major;
        bool space = setting.Value == ViewportBackground.Space;
        if (space && starField == null) BuildStarField(camera);
        UpdatePosition(camera);
    }

    internal void ApplySpaceForCapture(Camera camera)
    {
        camera.backgroundColor = new Color32(9, 11, 16, 255);
        if (starField == null) BuildStarField(camera);
        if (starField != null)
        {
            starField.SetActive(true);
            starField.transform.position = camera.transform.position;
        }
    }

    private void BuildStarField(Camera camera)
    {
        if (grid.MinorMaterial == null) return;
        starField = createChild("Space background");
        starField.transform.position = camera.transform.position;
        starMaterial = new Material(grid.MinorMaterial.shader) { color = new Color32(124, 136, 155, 255) };
        starMesh = new Mesh { name = "Map Builder stars" };

        const int count = 2050;
        const float radius = 255f;
        var vertices = new Vector3[count * 4];
        var triangles = new int[count * 6];
        var random = new System.Random(709);
        for (int index = 0; index < count; index++)
        {
            float y = (float)random.NextDouble() * 2f - 1f;
            float angle = (float)random.NextDouble() * 2f * Mathf.PI;
            float horizontal = Mathf.Sqrt(1f - y * y);
            Vector3 outward = new(Mathf.Cos(angle) * horizontal, y, Mathf.Sin(angle) * horizontal);
            Vector3 center = outward * radius;
            float size = 0.08f + Mathf.Pow((float)random.NextDouble(), 5f) * 0.35f;
            Vector3 right = Vector3.Cross(Vector3.up, outward).normalized * size;
            Vector3 up = Vector3.Cross(outward, right);
            int vertex = index * 4;
            vertices[vertex] = center - right - up;
            vertices[vertex + 1] = center - right + up;
            vertices[vertex + 2] = center + right + up;
            vertices[vertex + 3] = center + right - up;
            int triangle = index * 6;
            triangles[triangle] = triangles[triangle + 3] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }

        starMesh.vertices = vertices;
        starMesh.triangles = triangles;
        starField.AddComponent<MeshFilter>().sharedMesh = starMesh;
        MeshRenderer renderer = starField.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = starMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public void Dispose()
    {
        if (starMesh != null) Object.Destroy(starMesh);
        if (starMaterial != null) Object.Destroy(starMaterial);
    }
}
