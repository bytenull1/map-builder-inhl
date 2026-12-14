using System;
using UnityEngine;

namespace MapBuilder;

internal readonly record struct WorkspacePanelControls(
    Action<string> Heading, DrawPanelButton Button, DrawPanelTextField TextField,
    Action<GUIContent, Action, GUIStyle, bool> StyledButton);

internal delegate void DrawPanelButton(string label, Action edit, bool enabled = true, params GUILayoutOption[] options);
internal delegate string DrawPanelTextField(string name, string value, params GUILayoutOption[] options);
