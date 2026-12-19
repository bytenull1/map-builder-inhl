using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MapBuilder;

internal sealed partial class Workspace
{
    internal static readonly Color AccentColor = new(0.53f, 0.86f, 0.98f);

    private Vector2 inspectorScroll;
    private bool inspectRoom;

    internal void Draw(Key toggle)
    {
        if (Playtest is { } test)
        {
            test.Draw(toggle);
            return;
        }
        styles.Prepare();
        GUISkin previousSkin = GUI.skin;
        GUI.skin = styles.EditorSkin;
        try
        {
            DrawWorkspace();
        }
        finally
        {
            GUI.skin = previousSkin;
        }
    }

    private void DrawWorkspace()
    {
        bool modal = prefabPanel.Current != PrefabLibraryPanel.Dialog.None;
        gui.UpdateFocus(modal, panelLayout.Viewport);

        DrawOverlays();
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && !modal;
        WorkspaceGui.BeginPanel(panelLayout.Toolbar);
        toolbar.Draw(new(Draft, IsDirty, projection.MissingModules, canPlaytest, tool, selectedModule.HasValue,
            selectedModule.HasValue || inspectRoom),
            new(ViewMode, viewportBackground.Current, showGuides, showCeilings, editorScene.UsesFillLights,
                panelLayout.CatalogVisible, panelLayout.Maximized, showWiring));
        GUILayout.EndArea();
        panelLayout.DrawDividers(modal, gui.Queue);

        if (panelLayout.ShowsCatalog)
        {
            WorkspaceGui.BeginPanel(panelLayout.CatalogPanel);
            DrawCatalog();
            GUILayout.EndArea();
        }

        if (!panelLayout.Maximized)
        {
            WorkspaceGui.BeginPanel(panelLayout.HierarchyPanel);
            DrawOutliner();
            GUILayout.EndArea();
            WorkspaceGui.BeginPanel(panelLayout.DetailPanel);
            DrawInspector();
            GUILayout.EndArea();
        }
        if (!modal) DrawCameraViews();
        GUI.enabled = enabled;

        if (modal) DrawLibraryDialog();
        else if (status.StartsWith("Cannot ", StringComparison.Ordinal) || status.Contains(" failed. ", StringComparison.Ordinal))
        {
            var message = new GUIContent(status);
            float width = Mathf.Min(panelLayout.MainWidth - 32f, 760f);
            float height = styles.WrappedLabelStyle.CalcHeight(message, width - 20f) + 12f;
            Rect banner = new(16f, panelLayout.CameraControls.yMax + 6f, width, height);
            FillRect(banner, new Color32(44, 30, 21, 245));
            Color previous = GUI.contentColor;
            GUI.contentColor = ViewportGuides.MissingColor;
            GUI.Label(new Rect(banner.x + 10f, banner.y + 6f, width - 20f, height - 12f), message, styles.WrappedLabelStyle);
            GUI.contentColor = previous;
        }
        FillRect(panelLayout.Footer, BarColor);
        Rect footerText = panelLayout.Footer;
        footerText.xMin += 10f;
        GUI.Label(footerText, status.Length > 0 ? status :
            !string.IsNullOrEmpty(GUI.tooltip) ? GUI.tooltip : ViewMode == ViewportViewMode.Lod && HasHiddenModules()
                ? "Draft uses detailed geometry while pieces are hidden." : ComparisonViewHint ?? string.Empty,
            styles.FooterStyle);
        gui.ReadFocus();
    }

    private WorkspacePanelControls PanelControls => gui.Controls;

    private void DrawOutliner() =>
        hierarchy.Draw(Draft, activeRoom, selectedModule, inspectRoom, isolatedRoom,
            PanelControls, styles,
            new(() => SetTool(WorkspaceTool.Room), () => { activeRoom = null; inspectRoom = false; }, ToggleRoomIsolation,
                SelectHierarchyRoom, SelectHierarchyModule, gui.QueueButton), selectedModules, hiddenModules, unpickableModules);

    private void SelectHierarchyRoom(Guid id)
    {
        if (isolatedRoom.HasValue && isolatedRoom != id) SetIsolatedRoom(null);
        CancelGesture();
        SelectModule(null);
        activeRoom = id;
        inspectRoom = true;
    }

    private void SelectHierarchyModule(Guid id, bool toggle)
    {
        if (Draft.Modules.TryGetValue(id, out StationModule? module) && !InRoomView(Draft, module))
            SetIsolatedRoom(null);
        if (tool == WorkspaceTool.Place) SetTool(WorkspaceTool.Select);
        else CancelGesture();
        SelectModule(id, reveal: false, toggle: toggle);
    }

    private void AddRoom(Bounds bounds)
    {
        SetIsolatedRoom(null);
        CancelGesture();
        int number = Draft.Rooms.Count + 1;
        while (Draft.Rooms.Values.Any(room => room.Name == $"Room {number}")) number++;
        SelectModule(null);
        activeRoom = Draft.AddRoom($"Room {number}", bounds, claimUnassigned: true).Id;
        hierarchy.Expand(activeRoom.Value);
        inspectRoom = true;
    }

    private DraftInspectorPanel.EditContext InspectorContext() => new(Draft, activeRoom,
        canPlaytest && projection.MissingModules == 0, PanelControls, styles.WrappedLabelStyle, styles.ButtonLabelStyle, styles.ActiveButtonStyle,
        styles.ButtonStyle, value => status = value, () => SetTool(WorkspaceTool.Entry), () => inspectRoom = false,
        module => prefabPanel.Run("Dock approach", () => BeginPlaytest(module)), RoomAt);

    private void DrawInspector()
    {
        GUILayout.BeginHorizontal();
        gui.Heading("Inspector");
        GUILayout.FlexibleSpace();
        if (hiddenModules.Count > 0 || unpickableModules.Count > 0)
            gui.StyledButton(new GUIContent("Reset objects", "Reset viewport visibility and picking for all pieces"),
                ResetObjectControls, styles.ButtonStyle, true);
        GUILayout.EndHorizontal();
        inspectorScroll = GUILayout.BeginScrollView(inspectorScroll);
        if (tool == WorkspaceTool.Entry)
        {
            GUILayout.Label("Click a floor inside one room. The spawn faces the camera's heading.", styles.WrappedLabelStyle);
            gui.Button("Edit entry coordinates", ShowEntryCoordinates);
        }
        else if (tool == WorkspaceTool.Room) GUILayout.Label("Drag between opposite floor-tile centers to draw a room.", styles.WrappedLabelStyle);
        else if (inspectRoom && activeRoom is { } id && Draft.Rooms.TryGetValue(id, out StationRoom? room)) inspector.DrawRoom(room, InspectorContext());
        else if (Selected() is { } module)
        {
            if (selectedModules.Count > 1)
                GUILayout.Label($"{selectedModules.Count} pieces selected · {projection.ModuleName(module)}", styles.WrappedLabelStyle);
            GUILayout.BeginHorizontal();
            gui.StyledButton(new GUIContent(hiddenModules.Contains(module.Id) ? "Show piece" : "Hide piece",
                "Toggle the primary piece’s viewport visibility"), () => ToggleModuleVisibility(module.Id),
                styles.ButtonStyle, true);
            gui.StyledButton(new GUIContent(unpickableModules.Contains(module.Id) ? "Unlock picking" : "Lock picking",
                "Toggle viewport picking on the primary piece"), () => ToggleModulePicking(module.Id),
                styles.ButtonStyle, true);
            GUILayout.EndHorizontal();
            if (tool is WorkspaceTool.Move or WorkspaceTool.Rotate || selectedModules.Count > 1)
            {
                GUILayout.BeginHorizontal();
                gui.Button(localAxes ? "Local axes" : "Global axes", () => { CancelGesture(); localAxes = !localAxes; });
                if (selectedModules.Count > 1)
                    gui.Button(useSelectionCenter ? "Center" : "Pivot", () =>
                    {
                        CancelGesture();
                        useSelectionCenter = !useSelectionCenter;
                    });
                GUILayout.EndHorizontal();
            }
            if (selectedModules.Count == 1)
            {
                inspector.DrawModule(module, InspectorContext());
                DrawWiringInspector(module);
            }
            else GUILayout.Label("Use the viewport handles to transform the selection.", styles.WrappedLabelStyle);
        }
        else GUILayout.Label("Select a piece or a room to edit it.");
        GUILayout.EndScrollView();
    }
}
