using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class WorkspaceGui
{
    private readonly WorkspaceStyles styles;
    private readonly GUIContent heading = new();
    private readonly Dictionary<string, string> controlNames = new();
    private static readonly Color PanelColor = new Color32(29, 29, 29, 255);
    private bool clearGuiFocus;
    private Action? guiEdit;

    internal bool EditingText { get; private set; }

    internal WorkspacePanelControls Controls { get; }

    internal WorkspaceGui(WorkspaceStyles styles)
    {
        this.styles = styles;
        Controls = new(Heading, Button, TextField,
            (content, edit, style, enabled) => StyledButton(content, edit, style, enabled));
    }

    internal void Queue(Action edit) => guiEdit = edit;

    internal void QueueButton(Action edit)
    {
        GUI.FocusControl(null);
        Queue(edit);
    }

    internal void ClearFocusNextDraw() => clearGuiFocus = true;

    internal void UpdateFocus(bool modal, Rect viewport)
    {
        if (!clearGuiFocus && (modal || Event.current.type != EventType.MouseDown ||
            !viewport.Contains(Event.current.mousePosition))) return;
        GUI.FocusControl(null);
        clearGuiFocus = false;
    }

    internal void ReadFocus() =>
        EditingText = GUI.GetNameOfFocusedControl().StartsWith("MapBuilder.", StringComparison.Ordinal);

    /// <summary>
    /// Consume the action queued by the immediate-mode GUI before the frame's viewport input.
    /// Clear the queue first so the action is run once.
    /// </summary>
    internal void ApplyQueuedEdit()
    {
        Action? edit = guiEdit;
        guiEdit = null;
        edit?.Invoke();
    }

    internal static void BeginPanel(Rect rect)
    {
        Workspace.FillRect(rect, PanelColor);
        Workspace.FillRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color32(66, 66, 66, 255));
        GUILayout.BeginArea(new Rect(rect.x + 8f, rect.y + 5f, rect.width - 16f, rect.height - 10f));
    }

    internal void Heading(string label)
    {
        heading.text = label;
        Heading(heading);
    }

    internal void Heading(GUIContent label) =>
        DrawHeading(GUILayoutUtility.GetRect(label, styles.HeadingStyle), label, styles.HeadingStyle);

    internal static void DrawHeading(Rect rect, GUIContent label, GUIStyle style)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color old = GUI.contentColor;
        GUI.contentColor = new Color32(232, 232, 232, 255);
        GUI.Label(rect, label, style);
        GUI.contentColor = old;
    }

    internal void Button(string label, Action edit, bool enabled = true, params GUILayoutOption[] options)
    {
        bool old = GUI.enabled;
        GUI.enabled = old && enabled;
        if (GUILayout.Button(label, styles.ButtonStyle, options)) QueueButton(edit);
        GUI.enabled = old;
    }

    internal void StyledButton(GUIContent content, Action edit, GUIStyle style, bool enabled,
        params GUILayoutOption[] options)
    {
        bool old = GUI.enabled;
        GUI.enabled = old && enabled;
        if (GUILayout.Button(content, style, options))
        {
            QueueButton(edit);
        }
        GUI.enabled = old;
    }

    internal string TextField(string name, string value, params GUILayoutOption[] options)
    {
        // Field names are fixed control IDs, independent of draft content.
        if (!controlNames.TryGetValue(name, out string? control))
        {
            control = "MapBuilder." + name;
            controlNames.Add(name, control);
        }
        GUI.SetNextControlName(control);
        return GUILayout.TextField(value, styles.TextStyle, options);
    }
}
