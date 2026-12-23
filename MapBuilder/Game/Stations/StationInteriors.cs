using System.Collections.Generic;

namespace MapBuilder;

/// <summary>Reads the stock Disable interiors setting for Map Builder's room culling.</summary>
internal static class StationInteriors
{
    /// <summary>Stock <c>cullInteriors</c>: off keeps station interiors loaded while outside.</summary>
    internal static bool CullInteriors
    {
        get
        {
            SceneLoader? loader = SceneLoader.Instance;
            return loader != null && loader.GlobalData != null && loader.GlobalData.Settings.cullInteriors;
        }
    }

    internal static void LoadAll(IEnumerable<Room> rooms)
    {
        foreach (Room room in rooms)
        {
            if (room != null && !room.ContentEnabled) room.SetContentEnabled(true);
        }
    }
}
