using System.Globalization;
using UnityEngine;

namespace MapBuilder;

internal static class EditorFields
{
    internal static void DrawVector(DrawPanelTextField textField, string label, string[] fields)
    {
        GUILayout.Label(label);
        GUILayout.BeginHorizontal();
        const string axes = "XYZ";
        for (int axis = 0; axis < 3; axis++)
        {
            GUILayout.Label(axes[axis].ToString(), GUILayout.Width(11f));
            fields[axis] = textField(label + axes[axis], fields[axis], GUILayout.MinWidth(28f));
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
        !float.IsNaN(value) && !float.IsInfinity(value);
}
