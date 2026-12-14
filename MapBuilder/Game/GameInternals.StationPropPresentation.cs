using System.Reflection;
using UnityEngine;
using UnityEngine.Events;

namespace MapBuilder;

internal static class StationPropPresentationBindings
{
    internal static void DisconnectOriginalSceneEvents(GameObject clone)
    {
        // Unity remaps references inside one clone. A persistent callback outside it still targets
        // the installed station, so only keep local scene callbacks and prefab/resource references.
        foreach (MonoBehaviour behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) continue;
            for (System.Type? type = behaviour.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(UnityEventBase).IsAssignableFrom(field.FieldType) ||
                        field.GetValue(behaviour) is not UnityEventBase callbacks) continue;
                    for (int i = 0; i < callbacks.GetPersistentEventCount(); i++)
                    {
                        Object target = callbacks.GetPersistentTarget(i);
                        Transform? node = target switch
                        {
                            Component component when component != null => component.transform,
                            GameObject gameObject when gameObject != null => gameObject.transform,
                            _ => null
                        };
                        if (node != null && node.gameObject.scene.IsValid() && !node.IsChildOf(clone.transform))
                            callbacks.SetPersistentListenerState(i, UnityEventCallState.Off);
                    }
                }
            }
        }
    }

    internal static void StabilizeWorldSpaceUI(GameObject clone)
    {
        // Stock WorldSpace UI canvases place Image backings and TMP labels at identical Z = 0.
        // A small local -Z stagger (canvas scale ~0.01 -> ~0.5 mm panel, ~0.2 mm per depth level)
        // prevents coplanar z-fighting on both origin playtest and distant campaign stations.
        foreach (Canvas canvas in clone.GetComponentsInChildren<Canvas>(true))
        {
            if (canvas.renderMode != RenderMode.WorldSpace) continue;
            for (int i = 0; i < canvas.transform.childCount; i++)
            {
                Transform panel = canvas.transform.GetChild(i);
                Vector3 pos = panel.localPosition;
                pos.z -= 0.05f;
                panel.localPosition = pos;
                OffsetUiDepth(panel, 1);
            }
        }

        static void OffsetUiDepth(Transform parent, int depth)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.GetComponent<CanvasRenderer>() != null)
                {
                    Vector3 p = child.localPosition;
                    p.z -= 0.02f * depth;
                    child.localPosition = p;
                }
                OffsetUiDepth(child, depth + 1);
            }
        }
    }
}
