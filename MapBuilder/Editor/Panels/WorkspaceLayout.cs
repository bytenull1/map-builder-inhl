using System;
using UnityEngine;

namespace MapBuilder;

internal sealed class WorkspaceLayout(AssetBrowserPanel assetBrowser)
{
    private const float FooterHeight = 24f;
    private const float Divider = 2f;
    private static float PanelTop => WorkspaceToolbar.Height + Divider;
    private const float GripPadding = 4f;
    private static readonly int CatalogDividerId = "MapBuilder.CatalogDivider".GetHashCode();
    private static readonly int SideDividerId = "MapBuilder.SideDivider".GetHashCode();
    private static readonly int HierarchyDividerId = "MapBuilder.HierarchyDivider".GetHashCode();
    private float catalogFraction = 0.27f;
    private float hierarchyFraction = 0.35f;
    private float sideWidth = 302f;
    private float grabOffset;
    private int activeGrip;
    private int activeControl;
    private bool cancelResize;

    internal bool CatalogVisible { get; set; } = true;
    internal bool Maximized { get; set; }
    internal bool ShowsCatalog => CatalogVisible && !Maximized;
    internal bool IsResizing => activeGrip != 0;
    internal void CancelResize() => cancelResize = IsResizing;
    internal Rect Toolbar => new(0f, 0f, Screen.width, WorkspaceToolbar.Height);
    internal Rect Footer => new(0f, Screen.height - FooterHeight, Screen.width, FooterHeight);
    private float WorkHeight => Mathf.Max(1f, Footer.yMin - PanelTop);
    private float SideWidth => Maximized ? 0f : Mathf.Clamp(sideWidth, MinSideWidth, MaxSideWidth);
    private static float MinSideWidth => Mathf.Min(258f, Screen.width * 0.44f);
    private static float MaxSideWidth => Mathf.Max(MinSideWidth, Mathf.Min(Screen.width * 0.62f, Screen.width - 280f));
    internal float MainWidth => Mathf.Max(1f, Screen.width - SideWidth - (Maximized ? 0f : Divider));
    private float MaxCatalogHeight => Mathf.Max(1f, WorkHeight - 95f - Divider);
    private float MinCatalogHeight => Mathf.Min(Mathf.Max(142f, assetBrowser.CardSize + 54f), MaxCatalogHeight);
    internal float CatalogHeight => ShowsCatalog ? Mathf.Clamp(Screen.height * catalogFraction, MinCatalogHeight, MaxCatalogHeight) : 0f;
    internal Rect CatalogPanel => new(0f, Footer.yMin - CatalogHeight, MainWidth, CatalogHeight);
    internal Rect Viewport => new(0f, PanelTop, MainWidth, Mathf.Max(1f, WorkHeight - CatalogHeight - (ShowsCatalog ? Divider : 0f)));
    internal Rect CameraControls => new(Viewport.xMax - 74f, Viewport.yMin + 8f, 66f, 66f);
    private float SplitHeight => Mathf.Max(1f, WorkHeight - Divider);
    private float MinSplit => Mathf.Min(112f, SplitHeight * 0.5f);
    private float HierarchyHeight => Mathf.Clamp(SplitHeight * hierarchyFraction, MinSplit, SplitHeight - MinSplit);
    internal Rect HierarchyPanel => new(MainWidth + Divider, PanelTop, SideWidth, HierarchyHeight);
    internal Rect DetailPanel => new(MainWidth + Divider, HierarchyPanel.yMax + Divider, SideWidth, SplitHeight - HierarchyHeight);
    private Rect SideEdge => new(MainWidth, PanelTop, Divider, WorkHeight);
    private Rect HierarchyEdge => new(HierarchyPanel.x, HierarchyPanel.yMax, SideWidth, Divider);
    private Rect CatalogEdge => new(0f, Viewport.yMax, MainWidth, Divider);

    internal bool IsViewportInput(Vector2 pointer) =>
        activeGrip == 0 && Viewport.Contains(pointer) && !CameraControls.Contains(pointer) &&
        (Maximized || !Grip(SideEdge, vertical: true).Contains(pointer)) &&
        (!ShowsCatalog || !Grip(CatalogEdge, vertical: false).Contains(pointer));

    internal void DrawDividers(bool modal, Action<Action> queueResize)
    {
        if (cancelResize)
        {
            ReleaseResize();
            cancelResize = false;
        }
        Workspace.FillRect(new Rect(0f, Toolbar.yMax, Screen.width, Divider), WorkspaceStyles.BarColor);
        if (Maximized) return;
        if (ShowsCatalog)
            DrawDivider(CatalogDividerId, CatalogEdge, vertical: false, modal, queueResize);
        DrawDivider(SideDividerId, SideEdge, vertical: true, modal, queueResize);
        DrawDivider(HierarchyDividerId, HierarchyEdge, vertical: false, modal, queueResize);
    }

    private void QueueResize(Action<Action> queue, int id, float position)
    {
        if (id == CatalogDividerId)
        {
            queue(() => catalogFraction =
                Mathf.Clamp(Footer.yMin - position - Divider, MinCatalogHeight, MaxCatalogHeight) / Screen.height);
        }
        else if (id == SideDividerId)
        {
            queue(() => sideWidth = Mathf.Clamp(Screen.width - position - Divider, MinSideWidth, MaxSideWidth));
        }
        else
        {
            queue(() => hierarchyFraction =
                Mathf.Clamp(position - PanelTop, MinSplit, SplitHeight - MinSplit) / SplitHeight);
        }
    }

    private static Rect Grip(Rect edge, bool vertical) => vertical
        ? new Rect(edge.x - GripPadding, edge.y, edge.width + 2f * GripPadding, edge.height)
        : new Rect(edge.x, edge.y - GripPadding, edge.width, edge.height + 2f * GripPadding);

    private void ReleaseResize()
    {
        if (GUIUtility.hotControl == activeControl) GUIUtility.hotControl = 0;
        activeControl = 0;
        activeGrip = 0;
    }

    private void DrawDivider(int id, Rect edge, bool vertical, bool modal, Action<Action> queueResize)
    {
        int control = GUIUtility.GetControlID(id, FocusType.Passive);
        Event input = Event.current;
        bool dragging = activeGrip == id && GUIUtility.hotControl == control;
        if (activeGrip == id && !dragging) ReleaseResize();
        bool hovered = !modal && Grip(edge, vertical).Contains(input.mousePosition);
        Workspace.FillRect(edge, hovered || dragging ? new Color32(112, 112, 112, 255) : WorkspaceStyles.BarColor);
        Rect marker = vertical ? new Rect(edge.x, edge.center.y - 18f, Divider, 36f)
            : new Rect(edge.center.x - 18f, edge.y, 36f, Divider);
        Workspace.FillRect(marker, new Color32(108, 108, 108, 255));
        if (dragging && (modal || input.rawType == EventType.MouseUp && input.button == 0))
        {
            ReleaseResize();
            if (!modal) input.Use();
            return;
        }
        if (modal) return;

        float position = vertical ? input.mousePosition.x : input.mousePosition.y;
        if (input.type == EventType.MouseDown && input.button == 0 && hovered && activeGrip == 0)
        {
            GUIUtility.hotControl = control;
            activeControl = control;
            activeGrip = id;
            grabOffset = (vertical ? edge.x : edge.y) - position;
            input.Use();
        }
        else if (dragging && input.type == EventType.MouseDrag)
        {
            QueueResize(queueResize, id, position + grabOffset);
            input.Use();
        }
    }
}
