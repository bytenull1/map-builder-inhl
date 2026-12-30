using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace MapBuilder;

internal sealed class NativePreviewGate
{
    private static readonly FieldInfo? AnchorsField = GateField("gateAnchors");
    private static readonly FieldInfo? ClosedPositionField = GateField("startPos");
    private static readonly FieldInfo? TravelField = GateField("openedWidth");

    private readonly record struct Leaf(Transform Copy, Vector3 Closed, Vector3 Open);

    private readonly Transform gate;
    private readonly List<Leaf> leaves;
    private bool opened;

    private NativePreviewGate(Transform gate, List<Leaf> leaves)
    {
        this.gate = gate;
        this.leaves = leaves;
    }

    internal static NativePreviewGate? Copy(Gate source, IReadOnlyDictionary<Transform, Transform> geometry)
    {
        if (!geometry.TryGetValue(source.transform, out Transform gate) ||
            AnchorsField?.GetValue(source) is not Transform[] anchors || anchors.Length is 0 or > 4 ||
            ClosedPositionField?.GetValue(source) is not Vector2 closed ||
            TravelField?.GetValue(source) is not float travel || !(travel > 0f) || float.IsInfinity(travel))
            return null;

        var leaves = new List<Leaf>(anchors.Length);
        for (int i = 0; i < anchors.Length; i++)
        {
            Transform anchor = anchors[i];
            if (anchor == null) continue;
            if (!geometry.TryGetValue(anchor, out Transform copy)) return null;
            Vector3 start = copy.localPosition;
            Vector3 end = start;
            float direction = i % 2 == 0 ? 1f : -1f;
            if (i < 2)
            {
                start.x = closed.x * direction;
                end.x = (closed.x + travel) * direction;
            }
            else
            {
                start.y = closed.y * direction;
                end.y = (closed.y + travel) * direction;
            }
            leaves.Add(new Leaf(copy, start, end));
        }
        if (leaves.Count == 0) return null;

        foreach (Leaf leaf in leaves)
        {
            foreach (MeshFilter mesh in leaf.Copy.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mesh.sharedMesh == null) continue;
                Bounds bounds = mesh.sharedMesh.bounds;
                var collider = mesh.gameObject.AddComponent<BoxCollider>();
                collider.center = bounds.center;
                collider.size = bounds.size;
            }
        }
        var preview = new NativePreviewGate(gate, leaves);
        preview.SetOpen(true);
        return preview;
    }

    internal bool Update(Vector3 walker)
    {
        Vector3 local = gate.InverseTransformPoint(walker);
        float approach = opened ? 1.8f : 1.25f;
        return SetOpen(Mathf.Abs(local.x) < 0.95f && Mathf.Abs(local.y) < 1.5f && Mathf.Abs(local.z) < approach);
    }

    internal bool SetOpen(bool open)
    {
        if (opened == open) return false;
        opened = open;
        foreach (Leaf leaf in leaves)
            leaf.Copy.localPosition = open ? leaf.Open : leaf.Closed;
        return true;
    }

    private static FieldInfo? GateField(string name) =>
        typeof(Gate).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
}
