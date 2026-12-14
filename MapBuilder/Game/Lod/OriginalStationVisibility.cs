using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal static class OriginalStationVisibility
{
    // Use authored state. The snapshot is inactive, and live rooms may be culled or save-modified.
    internal static bool IsVariant(Transform node) =>
        node.TryGetComponent(out EventObject _) ||
        node.TryGetComponent(out MaintenanceBot bot) && StockDefaultsBindings.StartsDisabled(bot) ||
        node.TryGetComponent(out Grabbable item) && StockDefaultsBindings.StartsDisabled(item);

    internal static void RemoveVariants(Transform parent)
    {
        for (int index = parent.childCount - 1; index >= 0; index--)
        {
            Transform child = parent.GetChild(index);
            if (IsVariant(child)) Object.DestroyImmediate(child.gameObject);
            else RemoveVariants(child);
        }
    }
}
