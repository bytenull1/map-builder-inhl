using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal static class StationLodVolumes
{
    // Test each connection against a real piece so the growing envelope cannot absorb detached parts.
    internal static IEnumerable<Bounds> ConnectedVolumes(List<Bounds> pieces, Vector3 gap)
    {
        var visited = new bool[pieces.Count];
        var pending = new Queue<int>();
        for (int i = 0; i < pieces.Count; i++)
        {
            if (visited[i]) continue;
            visited[i] = true;
            pending.Enqueue(i);
            Bounds total = pieces[i];
            while (pending.TryDequeue(out int current))
            {
                Bounds reach = pieces[current];
                reach.Expand(gap * 2f);
                for (int j = 0; j < pieces.Count; j++)
                {
                    if (visited[j] || !reach.Intersects(pieces[j])) continue;
                    visited[j] = true;
                    pending.Enqueue(j);
                    total.Encapsulate(pieces[j]);
                }
            }
            yield return total;
        }
    }

    /// <summary>
    /// Greedily coalesce touching axis-aligned structural LOD boxes along X, Z, and Y so multi-tile
    /// exterior decks, EVA airlock bulkheads, and level-1 elevator/tower walls emit clean solid slabs.
    /// </summary>
    internal static void CoalesceAxisAlignedBoxes(List<Bounds> boxes)
    {
        const float eps = 0.06f;
        bool merged = true;
        while (merged && boxes.Count > 1)
        {
            merged = false;
            for (int i = 0; i < boxes.Count; i++)
            {
                Bounds a = boxes[i];
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Bounds b = boxes[j];
                    if (Contains(a, b, eps))
                    {
                        boxes.RemoveAt(j);
                        merged = true;
                        j--;
                        continue;
                    }
                    if (Contains(b, a, eps))
                    {
                        a = b;
                        boxes[i] = a;
                        boxes.RemoveAt(j);
                        merged = true;
                        j--;
                        continue;
                    }
                    bool sameX = Mathf.Abs(a.min.x - b.min.x) <= eps && Mathf.Abs(a.max.x - b.max.x) <= eps;
                    bool sameY = Mathf.Abs(a.min.y - b.min.y) <= eps && Mathf.Abs(a.max.y - b.max.y) <= eps;
                    bool sameZ = Mathf.Abs(a.min.z - b.min.z) <= eps && Mathf.Abs(a.max.z - b.max.z) <= eps;
                    bool touchX = a.min.x <= b.max.x + eps && b.min.x <= a.max.x + eps;
                    bool touchY = a.min.y <= b.max.y + eps && b.min.y <= a.max.y + eps;
                    bool touchZ = a.min.z <= b.max.z + eps && b.min.z <= a.max.z + eps;
                    if ((sameY && sameZ && touchX) || (sameX && sameY && touchZ) || (sameX && sameZ && touchY))
                    {
                        a.Encapsulate(b);
                        boxes[i] = a;
                        boxes.RemoveAt(j);
                        merged = true;
                        j--;
                    }
                }
            }
        }

    }

    internal static bool Contains(Bounds outer, Bounds inner, float tolerance) =>
        inner.min.x >= outer.min.x - tolerance && inner.max.x <= outer.max.x + tolerance &&
        inner.min.y >= outer.min.y - tolerance && inner.max.y <= outer.max.y + tolerance &&
        inner.min.z >= outer.min.z - tolerance && inner.max.z <= outer.max.z + tolerance;

    internal static bool IsAxisAligned(Quaternion rot)
    {
        Vector3 f = rot * Vector3.forward;
        Vector3 u = rot * Vector3.up;
        return (Mathf.Max(Mathf.Abs(f.x), Mathf.Max(Mathf.Abs(f.y), Mathf.Abs(f.z))) > 0.999f) &&
               (Mathf.Max(Mathf.Abs(u.x), Mathf.Max(Mathf.Abs(u.y), Mathf.Abs(u.z))) > 0.999f);
    }
}
