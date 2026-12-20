using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    internal static readonly Color BarColor = WorkspaceStyles.BarColor;
    private readonly WorkspaceStyles styles = new();

    internal static void FillRect(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
