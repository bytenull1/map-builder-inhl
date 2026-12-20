using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class DraftHierarchyPanel(Func<StationModule, string> moduleName)
{
    private static readonly GUILayoutOption[] SearchWidth = [GUILayout.ExpandWidth(true)];
    private static readonly GUILayoutOption[] ClearWidth = [GUILayout.Width(24f)];
    private static readonly GUILayoutOption[] FillPanel = [GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)];
    private const float RowHeight = 22f;
    private readonly HashSet<string> expanded = [];
    private readonly List<Row> rows = [];
    private readonly Dictionary<Guid, Group> roomGroups = [];
    private readonly Group shared = new("Shared", "Shared");
    private readonly Group unassigned = new("Unassigned", "Unassigned");
    private Vector2 scroll;
    private string query = "";
    private Guid? revealModule;
    private int draftVersion = -1;
    private bool rebuild = true;

    private sealed record Group(string Key, string Name, Guid? RoomId = null)
    {
        internal List<StationModule> Members { get; } = [];
    }

    private readonly record struct Row(Group Group, Guid? Module, string Label, bool Expanded = false);

    internal readonly record struct Actions(Action StartRoom, Action ClearRoom, Action ToggleIsolation,
        Action<Guid> SelectRoom, Action<Guid, bool> SelectModule, Action<Action> Queue);

    private static readonly GUIContent Hidden = new("H", "Hidden in the viewport. Select this row to show the piece in the Inspector.");
    private static readonly GUIContent Locked = new("L", "Viewport picking locked");
    private static readonly GUIContent HiddenAndLocked = new("HL", "Hidden in the viewport and picking locked");

    internal void Expand(Guid room)
    {
        rebuild |= expanded.Add(room.ToString());
    }

    internal void Reveal(Guid id) => revealModule = id;

    internal void Reset()
    {
        draftVersion = -1;
        scroll = Vector2.zero;
        expanded.Clear();
        query = "";
        revealModule = null;
        rebuild = true;
    }

    private void BuildRows(StationDraft draft)
    {
        roomGroups.Clear();
        shared.Members.Clear();
        unassigned.Members.Clear();
        foreach (StationRoom room in draft.Rooms.Values)
            roomGroups.Add(room.Id, new Group(room.Id.ToString(), room.Name, room.Id));
        foreach (StationModule module in draft.Modules.Values)
            if (module.RoomId is { } roomId && roomGroups.TryGetValue(roomId, out Group? group))
                group.Members.Add(module);
            else (module.Shared ? shared : unassigned).Members.Add(module);

        rows.Clear();
        foreach (Group group in roomGroups.Values) AddGroup(group);
        if (shared.Members.Count > 0) AddGroup(shared);
        if (unassigned.Members.Count > 0) AddGroup(unassigned);
        draftVersion = draft.Version;
        rebuild = false;
    }

    private void AddGroup(Group group)
    {
        int header = rows.Count;
        bool searching = query.Length > 0;
        bool showMembers = searching || expanded.Contains(group.Key);
        bool groupMatches = Matches(group.Name);
        rows.Add(new Row(group, null, $"{group.Name} ({group.Members.Count})", showMembers));
        if (showMembers)
        {
            foreach (StationModule module in group.Members)
            {
                string label = moduleName(module);
                if (groupMatches || Matches(label) || Matches(module.AssetId))
                    rows.Add(new Row(group, module.Id, label));
            }
        }
        if (!groupMatches && rows.Count == header + 1) rows.RemoveAt(header);
    }

    private bool Matches(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void ApplyReveal(StationDraft draft, float viewHeight)
    {
        if (revealModule is not { } id) return;
        revealModule = null;
        if (!draft.Modules.TryGetValue(id, out StationModule? module)) return;
        string key = module.RoomId is { } owner && draft.Rooms.ContainsKey(owner)
            ? owner.ToString() : (module.Shared ? shared : unassigned).Key;
        rebuild |= expanded.Add(key);
        if (rebuild) BuildRows(draft);
        int index = rows.FindIndex(row => row.Module == id);
        if (index < 0)
        {
            query = "";
            BuildRows(draft);
            index = rows.FindIndex(row => row.Module == id);
        }
        if (index >= 0)
        {
            float top = index * RowHeight;
            scroll.y = Mathf.Max(0f, Mathf.Clamp(scroll.y, top + RowHeight - viewHeight, top));
        }
    }

    internal void Draw(StationDraft draft, Guid? activeRoom, Guid? selectedModule, bool inspectRoom,
        Guid? isolatedRoom, WorkspacePanelControls gui, WorkspaceStyles styles, Actions actions,
        HashSet<Guid> selected, HashSet<Guid> hidden, HashSet<Guid> unpickable)
    {
        GUILayout.BeginHorizontal();
        gui.Heading("Hierarchy");
        GUILayout.FlexibleSpace();
        gui.Button("Draw room", actions.StartRoom);
        gui.Button(isolatedRoom.HasValue ? "Show all" : "Isolate room", actions.ToggleIsolation,
            isolatedRoom.HasValue || activeRoom.HasValue);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        string typed = gui.TextField("HierarchySearch", query, SearchWidth);
        if (typed.Length == 0 && Event.current.type == EventType.Repaint &&
            GUI.GetNameOfFocusedControl() != "MapBuilder.HierarchySearch")
        {
            Rect hint = GUILayoutUtility.GetLastRect();
            hint.xMin += 7f;
            GUI.Label(hint, "Search hierarchy");
        }
        gui.Button("×", () => SetQuery(""), query.Length > 0, ClearWidth);
        if (activeRoom.HasValue) gui.Button("Clear active", actions.ClearRoom, !isolatedRoom.HasValue);
        GUILayout.EndHorizontal();
        SetQuery(typed);

        Rect view = GUILayoutUtility.GetRect(0f, 0f, FillPanel);
        if (Event.current.type == EventType.Layout) return;
        if (rebuild || draftVersion != draft.Version) BuildRows(draft);
        ApplyReveal(draft, view.height);
        if (rows.Count == 0)
        {
            GUI.Label(new Rect(view.x, view.y, view.width, 24f),
                query.Length > 0 ? "No matching rooms or pieces." : "No rooms or pieces.");
            return;
        }

        float contentHeight = rows.Count * RowHeight;
        GUIStyle scrollbar = GUI.skin.verticalScrollbar;
        float gutter = contentHeight > view.height ? scrollbar.fixedWidth + scrollbar.margin.left : 0f;
        float width = Mathf.Max(20f, view.width - gutter);
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, width, contentHeight));
        int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
        int last = Mathf.Min(rows.Count, Mathf.CeilToInt((scroll.y + view.height) / RowHeight));
        for (int index = first; index < last; index++)
        {
            Row row = rows[index];
            float y = index * RowHeight;
            if (row.Module is { } module)
            {
                Workspace.FillRect(new Rect(30f, y, 1f, RowHeight), new Color32(100, 100, 100, 255));
                bool locked = unpickable.Contains(module);
                if (hidden.Contains(module)) GUI.Label(new Rect(3f, y, 27f, 20f), locked ? HiddenAndLocked : Hidden);
                else if (locked) GUI.Label(new Rect(3f, y, 27f, 20f), Locked);
                if (selectedModule == module)
                    Workspace.FillRect(new Rect(41f, y, 2f, 20f), Workspace.AccentColor);
                bool toggle = Event.current.control;
                if (GUI.Button(new Rect(44f, y, width - 44f, 20f), row.Label,
                    selected.Contains(module) ? styles.ActiveTreeStyle : styles.TreeStyle))
                    QueueModule(actions, module, toggle);
                continue;
            }
            bool canExpand = query.Length == 0 && row.Group.Members.Count > 0;
            if (canExpand && styles.DisclosureButton(new Rect(0f, y, 20f, 20f), row.Expanded))
            {
                if (!expanded.Remove(row.Group.Key)) expanded.Add(row.Group.Key);
                rebuild = true;
            }
            Rect labelRect = new(22f, y, width - 22f, 20f);
            if (row.Group.RoomId is not { } room)
            {
                GUI.Label(labelRect, row.Label);
                continue;
            }
            bool active = activeRoom == room;
            string label = room == isolatedRoom ? $"Isolated · {row.Label}" : active ? $"Active · {row.Label}" : row.Label;
            if (GUI.Button(labelRect, label, active && inspectRoom ? styles.ActiveTreeStyle : styles.TreeStyle))
                QueueRoom(actions, room);
        }
        GUI.EndScrollView();
    }

    private static void QueueModule(Actions actions, Guid module, bool toggle) =>
        actions.Queue(() => actions.SelectModule(module, toggle));

    private static void QueueRoom(Actions actions, Guid room) =>
        actions.Queue(() => actions.SelectRoom(room));

    private void SetQuery(string value)
    {
        if (value == query) return;
        query = value;
        scroll = Vector2.zero;
        rebuild = true;
    }
}
