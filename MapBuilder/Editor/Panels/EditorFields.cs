using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MapBuilder;

internal static class EditorFields
{
    private static readonly GUIContent[] Axes = [new("X"), new("Y"), new("Z")];
    private static readonly GUILayoutOption[] AxisWidth = [GUILayout.Width(11f)];
    private static readonly GUILayoutOption[] FieldWidth = [GUILayout.MinWidth(28f)];
    private static readonly Dictionary<string, string[]> VectorNames = new();

    internal static void DrawVector(DrawPanelTextField textField, string label, string[] fields)
    {
        GUILayout.Label(label);
        DrawAxes(textField, label, fields);
    }

    internal static void DrawAxes(DrawPanelTextField textField, string label, string[] fields)
    {
        if (!VectorNames.TryGetValue(label, out var names))
        {
            names = [label + "X", label + "Y", label + "Z"];
            VectorNames.Add(label, names);
        }
        GUILayout.BeginHorizontal();
        for (int axis = 0; axis < 3; axis++)
        {
            GUILayout.Label(Axes[axis], AxisWidth);
            fields[axis] = textField(names[axis], fields[axis], FieldWidth);
        }
        GUILayout.EndHorizontal();
    }

    internal static string Number(float value) => value.ToString("G7", CultureInfo.InvariantCulture);

    internal static void Fill(string[] fields, Vector3 value)
    {
        for (int axis = 0; axis < 3; axis++) fields[axis] = Number(value[axis]);
    }

    internal static bool TryVector(string[] fields, out Vector3 vector)
    {
        vector = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            if (!TryNumber(fields[axis], out float value)) return false;
            vector[axis] = value;
        }
        return true;
    }

    internal static bool TryNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        float.IsFinite(value);
}
