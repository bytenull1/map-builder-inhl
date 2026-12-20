using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class WorkspaceGrid : IDisposable
{
    private Mesh? grid;
    private Material? gridMaterial;
    private Material? majorGridMaterial;
    private Transform? gridTransform;
    private (int MinX, int MaxX, int MinZ, int MaxZ) gridBounds;
    private (int MinX, int MaxX, int MinZ, int MaxZ) draftTileBounds;
    private int draftBoundsVersion = -1;
    private readonly List<Vector3> gridVertices = [];
    private readonly List<int> gridMinorIndices = [];
    private readonly List<int> gridMajorIndices = [];

    internal bool Visible => gridTransform != null && gridTransform.gameObject.activeSelf;

    internal void SetVisible(bool visible)
    {
        if (gridTransform != null) gridTransform.gameObject.SetActive(visible);
    }

    internal void Build(GameObject gridObject)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) throw new InvalidOperationException("Workspace grid shader unavailable.");
        gridMaterial = new Material(shader);
        majorGridMaterial = new Material(shader);
        grid = new Mesh { name = "Workspace grid" };
        gridObject.AddComponent<MeshFilter>().sharedMesh = grid;
        gridObject.AddComponent<MeshRenderer>().sharedMaterials = [gridMaterial, majorGridMaterial];
        gridTransform = gridObject.transform;
        RebuildGridMesh(-20, 20, -20, 20);
    }

    private void RefreshDraftTileBounds(StationDraft draft)
    {
        if (draftBoundsVersion == draft.Version) return;
        draftBoundsVersion = draft.Version;
        float step = StockCatalog.HorizontalStep;
        int minX = -8, maxX = 8, minZ = -8, maxZ = 8;
        bool hasAny = false;
        void Include(Vector3 point)
        {
            int tx = Mathf.FloorToInt(point.x / step);
            int tz = Mathf.FloorToInt(point.z / step);
            if (!hasAny)
            {
                minX = maxX = tx;
                minZ = maxZ = tz;
                hasAny = true;
            }
            else
            {
                if (tx < minX) minX = tx;
                if (tx > maxX) maxX = tx;
                if (tz < minZ) minZ = tz;
                if (tz > maxZ) maxZ = tz;
            }
        }
        foreach (StationRoom room in draft.Rooms.Values)
        {
            Include(room.Bounds.min);
            Include(room.Bounds.max);
        }
        foreach (StationModule module in draft.Modules.Values) Include(module.Pose.position);
        draftTileBounds = hasAny ? (minX - 12, maxX + 12, minZ - 12, maxZ + 12) : (-20, 20, -20, 20);
    }

    internal void Update(StationDraft draft, Camera camera)
    {
        if (grid == null || gridTransform == null) return;
        RefreshDraftTileBounds(draft);
        float step = StockCatalog.HorizontalStep;
        float height = gridTransform.localPosition.y;
        Vector3 camLocal = camera.transform.localPosition;
        float altitude = Mathf.Abs(camLocal.y - height);
        Vector3 focus = camLocal;
        if (Mathf.Abs(camera.transform.forward.y) > 0.05f)
        {
            float distance = (height - camLocal.y) / camera.transform.forward.y;
            if (distance > 0f) focus = camLocal + camera.transform.forward * Mathf.Min(distance, 180f);
        }
        int viewRadius = Mathf.Clamp(Mathf.CeilToInt((altitude * 1.5f + 18f) / step), 20, 100);
        int camX = Mathf.RoundToInt(focus.x / step);
        int camZ = Mathf.RoundToInt(focus.z / step);

        static int FloorStep(int value) => value >= 0 ? (value / 5) * 5 : ((value - 4) / 5) * 5;
        static int CeilStep(int value) => value >= 0 ? ((value + 4) / 5) * 5 : (value / 5) * 5;

        int minX = FloorStep(Mathf.Min(draftTileBounds.MinX, Mathf.Min(camX - viewRadius, -20)));
        int maxX = CeilStep(Mathf.Max(draftTileBounds.MaxX, Mathf.Max(camX + viewRadius, 20)));
        int minZ = FloorStep(Mathf.Min(draftTileBounds.MinZ, Mathf.Min(camZ - viewRadius, -20)));
        int maxZ = CeilStep(Mathf.Max(draftTileBounds.MaxZ, Mathf.Max(camZ + viewRadius, 20)));

        const int maxSpan = 240;
        if (maxX - minX > maxSpan)
        {
            int center = FloorStep(Mathf.Clamp(camX, draftTileBounds.MinX, draftTileBounds.MaxX));
            minX = center - maxSpan / 2;
            maxX = center + maxSpan / 2;
        }
        if (maxZ - minZ > maxSpan)
        {
            int center = FloorStep(Mathf.Clamp(camZ, draftTileBounds.MinZ, draftTileBounds.MaxZ));
            minZ = center - maxSpan / 2;
            maxZ = center + maxSpan / 2;
        }

        var next = (minX, maxX, minZ, maxZ);
        if (next == gridBounds) return;
        RebuildGridMesh(minX, maxX, minZ, maxZ);
    }

    private void RebuildGridMesh(int minX, int maxX, int minZ, int maxZ)
    {
        if (grid == null) return;
        gridBounds = (minX, maxX, minZ, maxZ);
        float step = StockCatalog.HorizontalStep;
        int xLines = maxX - minX + 1;
        int zLines = maxZ - minZ + 1;
        gridVertices.Clear();
        gridMinorIndices.Clear();
        gridMajorIndices.Clear();
        int capacity = (xLines + zLines) * 2;
        if (gridVertices.Capacity < capacity) gridVertices.Capacity = capacity;

        for (int x = minX; x <= maxX; x++)
        {
            int index = gridVertices.Count;
            gridVertices.Add(new Vector3(x * step, 0f, minZ * step));
            gridVertices.Add(new Vector3(x * step, 0f, maxZ * step));
            List<int> bucket = x % 5 == 0 ? gridMajorIndices : gridMinorIndices;
            bucket.Add(index);
            bucket.Add(index + 1);
        }
        for (int z = minZ; z <= maxZ; z++)
        {
            int index = gridVertices.Count;
            gridVertices.Add(new Vector3(minX * step, 0f, z * step));
            gridVertices.Add(new Vector3(maxX * step, 0f, z * step));
            List<int> bucket = z % 5 == 0 ? gridMajorIndices : gridMinorIndices;
            bucket.Add(index);
            bucket.Add(index + 1);
        }

        grid.Clear();
        grid.SetVertices(gridVertices);
        grid.subMeshCount = 2;
        grid.SetIndices(gridMinorIndices, MeshTopology.Lines, 0);
        grid.SetIndices(gridMajorIndices, MeshTopology.Lines, 1);
        grid.RecalculateBounds();
    }

    internal Material? MinorMaterial => gridMaterial;
    internal Material? MajorMaterial => majorGridMaterial;

    internal void InvalidateBounds() => draftBoundsVersion = -1;

    internal void SetElevation(float height)
    {
        if (gridTransform != null) gridTransform.localPosition = Vector3.up * height;
    }

    public void Dispose()
    {
        if (grid != null) Object.Destroy(grid);
        if (gridMaterial != null) Object.Destroy(gridMaterial);
        if (majorGridMaterial != null) Object.Destroy(majorGridMaterial);
    }
}
