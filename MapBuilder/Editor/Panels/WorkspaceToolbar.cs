using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using static MapBuilder.EditorFields;

namespace MapBuilder;

internal sealed class WorkspaceToolbar(WorkspaceGui gui, WorkspaceStyles styles, PrefabLibraryPanel prefabPanel,
    WorkspaceToolbar.LibraryActions libraryActions, WorkspaceToolbar.EditActions editActions,
    WorkspaceToolbar.ViewActions viewActions)
{
    private static readonly GUILayoutOption[] NaturalWidth = [GUILayout.ExpandWidth(false)];
    private static readonly GUILayoutOption[] StepWidth = [GUILayout.Width(24f)];
    private static readonly GUILayoutOption[] ElevationSize = [GUILayout.Width(48f), GUILayout.Height(25f)];
    private static readonly GUILayoutOption[] DraftWidth = [GUILayout.MinWidth(0f), GUILayout.MaxWidth(300f)];
    private readonly Dictionary<(string Label, string Tooltip), GUIContent> buttonContents = new();
    private readonly Dictionary<string, float> buttonWidths = new();

    // Normal and active buttons share font, padding and margins for this workspace.
    private float ButtonWidth(string label)
    {
        if (!buttonWidths.TryGetValue(label, out float width))
        {
            width = styles.ButtonStyle.CalcSize(ButtonContent(label)).x;
            buttonWidths.Add(label, width);
        }
        return width;
    }

    private bool Choice(string label, string tooltip, bool active)
    {
        GUIStyle style = active ? styles.ActiveButtonStyle : styles.ButtonStyle;
        Rect rect = GUILayoutUtility.GetRect(Mathf.Ceil(ButtonWidth(label)), style.fixedHeight, style, NaturalWidth);
        return GUI.Button(rect, ButtonContent(label, tooltip), style);
    }

    // Only fixed toolbar choices belong here. Draft names change as the user types.
    private GUIContent ButtonContent(string label, string tooltip = "")
    {
        var key = (label, tooltip);
        if (!buttonContents.TryGetValue(key, out var content))
        {
            content = new GUIContent(label, tooltip);
            buttonContents.Add(key, content);
        }
        return content;
    }

    internal readonly record struct LibraryActions(Action Compare, Action Save, Action CapturePhoto,
        Action? PlaceInCampaign, Action? ManageCampaign, Action Playtest);

    internal readonly record struct EditActions(Action<WorkspaceTool> SelectTool, Action Undo, Action Redo,
        Action Duplicate, Action Delete, Action Focus, Action<PlacementMode> SetSnap, Action<float> SetAngle,
        Action<int> RotatePlacement, Action<float> SetElevation, Action<float> ChangeElevation, Action<string> SetStatus);

    internal readonly record struct State(StationDraft Draft, bool IsDirty, int MissingModules, bool CanPlaytest,
        WorkspaceTool Tool, bool HasModule, bool HasSelection);

    internal readonly record struct ViewActions(Action<ViewportViewMode> SetMode, Action<ViewportBackground> SetBackground,
        Action ToggleGuides, Action ToggleRoofs, Action ToggleLighting, Action ToggleCatalog, Action ToggleWiring);

    internal readonly record struct ViewState(ViewportViewMode Mode, ViewportBackground Background, bool ShowGuides,
        bool ShowRoofs, bool EvenLighting, bool CatalogVisible, bool Maximized, bool ShowWiring);

    internal static float Height => 94f + (WrapShading ? 28f : 0f) + (WrapBackground ? 28f : 0f);
    private static bool WrapShading => Screen.width < 1080;
    private static bool WrapBackground => Screen.width < 1340;

    private static readonly (string Label, ViewportViewMode Mode)[] ViewModes =
    [
        ("Normal", ViewportViewMode.Normal), ("LOD", ViewportViewMode.Lod),
        ("Wireframe", ViewportViewMode.Wireframe), ("Clay", ViewportViewMode.Clay)
    ];
    private enum Icon { Select, Move, Rotate, Place, Room, Entry, Free, Grid, Surface, Connector }

    private static readonly (PlacementMode Mode, Icon Icon, string Label, string Help)[] SnapModes =
    [
        (PlacementMode.Free, Icon.Free, "Free", "Free follows the pointer on the construction plane."),
        (PlacementMode.Grid, Icon.Grid, "Grid", "Grid aligns pieces to the 1.25 m tile centers."),
        (PlacementMode.Surface, Icon.Surface, "Surface",
            "Surface touches the hit face. Furniture and props face away from walls. Roof pieces align to wall tops and roof tiles. M cycles modes."),
        (PlacementMode.Connector, Icon.Connector, "Connector",
            "Connector joins compatible edges and thresholds. It uses the grid when no match is near.")
    ];
    internal static int PlacementModeCount => SnapModes.Length;
    internal static readonly string[] ModeHelp = SnapModes.Select(mode => mode.Help).ToArray();
    private float shownElevation = float.NaN;
    private string elevationText = "0";

    internal void Draw(State state, ViewState view)
    {
        DrawLibraryRow(state);
        DrawEditingRow(state, view);
        DrawSettingsRow(state.Draft.Grid, state.Tool, view);
    }

    private void DrawLibraryRow(State state)
    {
        GUILayout.BeginHorizontal();
        gui.Heading("Map Builder");
        GUILayout.Space(6f);
        gui.Button("New", prefabPanel.NewDraft);
        gui.Button("Open", prefabPanel.OpenLibrary);
        gui.Button("Samples", prefabPanel.OpenSamples);
        gui.StyledButton(ButtonContent("Compare", "Place a stock station or library prefab beside the draft."),
            libraryActions.Compare, styles.ButtonStyle, true);
        gui.StyledButton(ButtonContent("Save", "Overwrite the current library file, or open Save As if unsaved."), libraryActions.Save, styles.ButtonStyle, true);
        gui.StyledButton(ButtonContent("Save As", "Save a new copy under another name in the library."),
            prefabPanel.ShowSaveAs, styles.ButtonStyle, true);
        bool compact = Screen.width < 1000;
        gui.StyledButton(ButtonContent(compact ? "Import" : "Import Prefab", "Add a standalone .station.json to your library."),
            prefabPanel.ShowImportPrefab, styles.ButtonStyle, true);
        gui.StyledButton(ButtonContent(compact ? "Export" : "Export Prefab", "Share the current draft as a standalone .station.json."),
            prefabPanel.ShowExportPrefab, styles.ButtonStyle, true);
        gui.Button(compact ? "ZIP" : "Package Prefab", prefabPanel.ShowPackage);
        gui.StyledButton(ButtonContent("Photo", "Capture a clean 1280×720 photo of the current view into the station's Photos folder."),
            libraryActions.CapturePhoto, styles.ButtonStyle, true);
        GUILayout.Space(6f);
        string draftLabel = state.Draft.Name + (state.IsDirty ? "  *" : "");
        GUILayout.Label(new GUIContent(draftLabel, draftLabel), styles.HeadingStyle, DraftWidth);
        if (state.MissingModules > 0) GUILayout.Label($"Missing modules: {state.MissingModules}");
        GUILayout.FlexibleSpace();
        if (libraryActions.PlaceInCampaign is { } place) gui.Button("Place in campaign", place);
        if (libraryActions.ManageCampaign is { } manage) gui.Button("Campaign stations", manage);
        gui.Button("Help", () => prefabPanel.Show(PrefabLibraryPanel.Dialog.Help));
        gui.StyledButton(ButtonContent("Playtest", "Walk the draft from the entry marker."), libraryActions.Playtest,
            styles.PlayButtonStyle, state.CanPlaytest);
        GUILayout.EndHorizontal();
    }

    private void DrawEditingRow(State state, ViewState view)
    {
        GUILayout.BeginHorizontal();
        ToolButton(state.Tool, WorkspaceTool.Select, Icon.Select, "Select", "Select tool · 1");
        ToolButton(state.Tool, WorkspaceTool.Move, Icon.Move, "Move", "Move tool · 2");
        ToolButton(state.Tool, WorkspaceTool.Rotate, Icon.Rotate, "Rotate", "Rotate tool · 3");
        GUILayout.Space(10f);
        ToolButton(state.Tool, WorkspaceTool.Place, Icon.Place, "Place", "Place tool · 4");
        ToolButton(state.Tool, WorkspaceTool.Room, Icon.Room, "Room", "Room tool · B");
        ToolButton(state.Tool, WorkspaceTool.Entry, Icon.Entry, "Entry", "Entry tool · P");
        GUILayout.Space(8f);
        ToolbarButton("Undo", "Ctrl+Z", editActions.Undo, enabled: state.Draft.CanUndo);
        ToolbarButton("Redo", "Ctrl+Y or Ctrl+Shift+Z", editActions.Redo, enabled: state.Draft.CanRedo);
        ToolbarButton("Duplicate", "", editActions.Duplicate, enabled: state.HasModule);
        ToolbarButton("Delete", "", editActions.Delete, enabled: state.HasSelection);
        ToolbarButton("Focus", "F · Frame the selection or the whole station.", editActions.Focus);

        AlignViewControls(WrapShading);
        GUILayout.Label("Shading", styles.ButtonLabelStyle, NaturalWidth);
        foreach ((string label, ViewportViewMode mode) in ViewModes)
            ChoiceButton(label, "Station shading", view.Mode == mode, viewActions.SetMode, mode);
        GUILayout.Space(16f);
        ToolbarButton("Asset library", view.Maximized ? "Shift+Space · Restore the panels." : "Show or hide the asset library.",
            viewActions.ToggleCatalog, view.CatalogVisible && !view.Maximized, !view.Maximized);
        GUILayout.EndHorizontal();
    }

    private void DrawSettingsRow(StationGrid grid, WorkspaceTool tool, ViewState view)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Snap", styles.ButtonLabelStyle, NaturalWidth);
        foreach (var (mode, icon, label, help) in SnapModes)
            IconButton(icon, label, help, grid.Mode == mode, editActions.SetSnap, mode);
        GUILayout.Space(8f);
        GUILayout.Label("Angle", styles.ButtonLabelStyle, NaturalWidth);
        ChoiceButton("15°", "G · Toggle 15° and 90°", grid.AngleStep == 15f, editActions.SetAngle, 15f);
        ChoiceButton("90°", "G · Toggle 15° and 90°", grid.AngleStep == 90f, editActions.SetAngle, 90f);
        gui.StyledButton(ButtonContent("−", "Rotate preview counterclockwise · Shift+R"),
            () => editActions.RotatePlacement(-1), styles.ButtonStyle, tool == WorkspaceTool.Place, StepWidth);
        gui.StyledButton(ButtonContent("+", "Rotate preview clockwise · R"),
            () => editActions.RotatePlacement(1), styles.ButtonStyle, tool == WorkspaceTool.Place, StepWidth);
        GUILayout.Space(8f);
        DrawElevation(grid.Elevation);
        AlignViewControls(WrapBackground);
        GUILayout.Label("Background", styles.ButtonLabelStyle, NaturalWidth);
        for (int index = 0; index < ViewportBackgroundRenderer.Names.Length; index++)
        {
            var background = (ViewportBackground)index;
            ChoiceButton(ViewportBackgroundRenderer.Names[index], "Viewport background", view.Background == background,
                viewActions.SetBackground, background);
        }

        GUILayout.Space(16f);
        GUILayout.Label("Show", styles.ButtonLabelStyle, NaturalWidth);
        ToolbarButton("Guides", "Show room bounds, doorway links, and the spawn marker.", viewActions.ToggleGuides, view.ShowGuides);
        ToolbarButton("Show wiring", "Trace all named module connections in the viewport.", viewActions.ToggleWiring, view.ShowWiring);
        ToolbarButton("Roofs", "Show roofs and attached fixtures.", viewActions.ToggleRoofs, view.ShowRoofs);
        ToolbarButton("Shadows", "Use stronger shading from the key light. Turn off for even fill lighting.",
            viewActions.ToggleLighting, !view.EvenLighting);
        GUILayout.EndHorizontal();
    }

    private static void AlignViewControls(bool wrap)
    {
        if (wrap)
        {
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
        }
        else
        {
            GUILayout.Space(16f);
        }
        GUILayout.FlexibleSpace();
    }

    private void ChoiceButton<T>(string label, string tooltip, bool active, Action<T> edit, T value)
    {
        if (Choice(label, tooltip, active)) QueueChoice(edit, value);
    }

    private void ToolbarButton(string label, string tooltip, Action action, bool active = false, bool enabled = true)
    {
        bool previous = GUI.enabled;
        if (!enabled) GUI.enabled = false;
        if (Choice(label, tooltip, active)) gui.QueueButton(action);
        if (!enabled) GUI.enabled = previous;
    }

    private void DrawElevation(float elevation)
    {
        GUILayout.Label("Floor Y", styles.ButtonLabelStyle, NaturalWidth);
        if (shownElevation != elevation)
        {
            shownElevation = elevation;
            elevationText = Number(shownElevation);
        }
        elevationText = gui.TextField("Elevation", elevationText, ElevationSize);
        gui.Button("Set", () =>
        {
            if (TryNumber(elevationText, out float y)) editActions.SetElevation(y);
            else editActions.SetStatus("Enter a finite elevation.");
        }, true, NaturalWidth);
        gui.StyledButton(ButtonContent("−", "Numpad − · Lower Floor Y one slab"),
            () => editActions.ChangeElevation(-StockCatalog.SlabHeight), styles.ButtonStyle, true, StepWidth);
        gui.StyledButton(ButtonContent("+", "Numpad + · Raise Floor Y one slab"),
            () => editActions.ChangeElevation(StockCatalog.SlabHeight), styles.ButtonStyle, true, StepWidth);
    }

    private void QueueChoice<T>(Action<T> edit, T value) => gui.QueueButton(() => edit(value));

    private void ToolButton(WorkspaceTool current, WorkspaceTool option, Icon icon, string label, string tooltip) =>
        IconButton(icon, label, tooltip, current == option, editActions.SelectTool, option);

    private void IconButton<T>(Icon icon, string label, string tooltip, bool active, Action<T> edit, T value)
    {
        var style = active ? styles.ActiveButtonStyle : styles.ButtonStyle;
        Rect rect = GUILayoutUtility.GetRect(ButtonWidth(label) + 20f, style.fixedHeight, style,
            NaturalWidth);
        if (GUI.Button(rect, ButtonContent("", tooltip), style))
        {
            QueueChoice(edit, value);
        }
        if (Event.current.type != EventType.Repaint) return;
        DrawToolIcon(icon, new Vector2(rect.x + 13f, rect.center.y), active ? Workspace.AccentColor : style.normal.textColor);
        GUI.Label(new Rect(rect.x + 25f, rect.y, rect.width - 25f, rect.height), label, styles.ButtonLabelStyle);
    }

    private static void DrawToolIcon(Icon icon, Vector2 center, Color color)
    {
        void Stroke(float x, float y, float a, float b) =>
            ViewportGuides.Line(center + new Vector2(x, y), center + new Vector2(a, b), color, 1.5f);

        void Square()
        {
            Stroke(-6, -6, 6, -6); Stroke(6, -6, 6, 6);
            Stroke(6, 6, -6, 6); Stroke(-6, 6, -6, -6);
        }

        switch (icon)
        {
            case Icon.Select:
                Stroke(-5, 5, -5, -6); Stroke(-5, -6, 5, 0); Stroke(5, 0, -1, 1); Stroke(-1, 1, -5, 5);
                break;
            case Icon.Move:
                Stroke(-7, 0, 7, 0); Stroke(0, -7, 0, 7);
                Stroke(4, -3, 7, 0); Stroke(4, 3, 7, 0);
                Stroke(-3, -4, 0, -7); Stroke(3, -4, 0, -7);
                break;
            case Icon.Rotate:
                Stroke(-6, -2, -2, -6); Stroke(-2, -6, 3, -6); Stroke(3, -6, 6, -2);
                Stroke(6, -2, 6, 3); Stroke(6, 3, 2, 6); Stroke(2, 6, -3, 6);
                Stroke(2, -1, 6, 3); Stroke(6, 3, 8, -1);
                break;
            case Icon.Place:
                Stroke(0, -7, 7, -3); Stroke(7, -3, 7, 4); Stroke(7, 4, 0, 7);
                Stroke(0, 7, -7, 4); Stroke(-7, 4, -7, -3); Stroke(-7, -3, 0, -7);
                Stroke(-7, -3, 0, 1); Stroke(0, 1, 7, -3); Stroke(0, 1, 0, 7);
                break;
            case Icon.Room:
                Square(); Stroke(-3, -3, 3, -3); Stroke(3, -3, 3, 3);
                break;
            case Icon.Entry:
                Stroke(-2, -7, 6, -7); Stroke(6, -7, 6, 7); Stroke(6, 7, -2, 7);
                Stroke(-7, 0, 3, 0); Stroke(0, -3, 3, 0); Stroke(0, 3, 3, 0);
                break;
            case Icon.Free:
                Stroke(-7, 5, 0, 1); Stroke(0, 1, 7, 5); Stroke(-7, 5, 7, 5); Stroke(0, 1, 0, -6);
                break;
            case Icon.Grid:
                Square(); Stroke(-6, 0, 6, 0); Stroke(0, -6, 0, 6);
                break;
            case Icon.Surface:
                Stroke(-7, 5, 0, 1); Stroke(0, 1, 7, 5); Stroke(0, -7, 0, -1);
                Stroke(-3, -4, 0, -1); Stroke(3, -4, 0, -1);
                break;
            case Icon.Connector:
                Stroke(-7, 1, -2, -4); Stroke(-2, -4, 2, 0); Stroke(2, 0, 7, -5);
                Stroke(-7, 5, -2, 0); Stroke(-2, 0, 2, 4); Stroke(2, 4, 7, -1);
                break;
        }
    }
}
