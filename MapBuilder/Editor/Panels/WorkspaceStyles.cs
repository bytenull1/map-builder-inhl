using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class WorkspaceStyles : IDisposable
{
    internal static readonly Color BarColor = new Color32(20, 20, 20, 255);
    private readonly List<Texture2D> styleTextures = [];
    private static readonly GUIContent ExpandGroup = new("", "Expand group");
    private static readonly GUIContent CollapseGroup = new("", "Collapse group");
    private Texture2D? closedArrow;
    private Texture2D? openArrow;
    // Prepare creates the entire style set before the first draw.
    internal GUISkin EditorSkin { get; private set; } = null!;
    internal GUIStyle ButtonStyle { get; private set; } = null!;
    internal GUIStyle ActiveButtonStyle { get; private set; } = null!;
    internal GUIStyle PlayButtonStyle { get; private set; } = null!;
    internal GUIStyle ButtonLabelStyle { get; private set; } = null!;
    internal GUIStyle HeadingStyle { get; private set; } = null!;
    internal GUIStyle AssetCardStyle { get; private set; } = null!;
    internal GUIStyle ActiveAssetCardStyle { get; private set; } = null!;
    internal GUIStyle TreeStyle { get; private set; } = null!;
    internal GUIStyle ActiveTreeStyle { get; private set; } = null!;
    internal GUIStyle CameraAxisStyle { get; private set; } = null!;
    internal GUIStyle TextStyle { get; private set; } = null!;
    internal GUIStyle FooterStyle { get; private set; } = null!;
    internal GUIStyle WorldLabelStyle { get; private set; } = null!;
    internal GUIStyle AssetFunctionStyle { get; private set; } = null!;
    internal GUIStyle AssetLabelStyle { get; private set; } = null!;
    internal GUIStyle WrappedLabelStyle { get; private set; } = null!;
    internal GUIStyle StationNameStyle { get; private set; } = null!;
    internal GUIStyle RichWrappedLabelStyle { get; private set; } = null!;
    internal GUIStyle PrefabTitleStyle { get; private set; } = null!;
    internal GUIStyle MutedCenteredStyle { get; private set; } = null!;
    internal GUIStyle ListButtonStyle { get; private set; } = null!;
    internal GUIStyle ActiveListButtonStyle { get; private set; } = null!;
    internal GUIStyle WellBoxStyle { get; private set; } = null!;

    internal void Prepare()
    {
        if (ButtonStyle != null) return;
        Texture2D idle = ColorTexture(new Color32(47, 47, 47, 255));
        Texture2D hover = ColorTexture(new Color32(67, 67, 67, 255));
        Texture2D selected = ColorTexture(new Color32(83, 83, 83, 255));
        Texture2D play = ColorTexture(new Color32(151, 66, 65, 255));
        Texture2D field = ColorTexture(new Color32(21, 21, 21, 255));
        ButtonStyle = new GUIStyle(GUI.skin.button)
        {
            fixedHeight = 24f,
            margin = new RectOffset(2, 2, 2, 2),
            padding = new RectOffset(7, 7, 0, 0),
            border = new RectOffset(),
            fontSize = 12
        };
        ButtonStyle.normal.background = idle;
        ButtonStyle.normal.textColor = new Color32(224, 224, 224, 255);
        ButtonStyle.hover.background = hover;
        ButtonStyle.hover.textColor = Color.white;
        ButtonStyle.active.background = selected;
        ButtonStyle.active.textColor = Color.white;
        ButtonStyle.focused.background = idle;
        ButtonStyle.focused.textColor = ButtonStyle.normal.textColor;
        ActiveButtonStyle = new GUIStyle(ButtonStyle);
        ActiveButtonStyle.normal.background = selected;
        ActiveButtonStyle.normal.textColor = Color.white;
        PlayButtonStyle = new GUIStyle(ButtonStyle);
        PlayButtonStyle.normal.background = play;
        PlayButtonStyle.normal.textColor = new Color32(250, 238, 238, 255);
        PlayButtonStyle.hover.background = ColorTexture(new Color32(169, 76, 74, 255));
        PlayButtonStyle.active.background = ColorTexture(new Color32(129, 53, 53, 255));
        PlayButtonStyle.focused.background = play;
        PlayButtonStyle.focused.textColor = PlayButtonStyle.normal.textColor;
        PlayButtonStyle.fontStyle = FontStyle.Bold;
        PlayButtonStyle.padding = new RectOffset(14, 14, 0, 0);
        HeadingStyle = new GUIStyle(GUI.skin.label)
        { fontStyle = FontStyle.Bold, fontSize = 13, fixedHeight = 24f, clipping = TextClipping.Clip };
        WrappedLabelStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
        StationNameStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            wordWrap = false,
            clipping = TextClipping.Ellipsis,
            fixedHeight = 24f
        };
        RichWrappedLabelStyle = new GUIStyle(WrappedLabelStyle)
        {
            richText = true,
            fontSize = 12,
            padding = new RectOffset(4, 4, 2, 2),
            normal = { textColor = new Color32(216, 216, 216, 255) }
        };
        PrefabTitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 15,
            fixedHeight = 24f,
            clipping = TextClipping.Clip,
            normal = { textColor = Color.white }
        };
        MutedCenteredStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            fontSize = 12,
            normal = { textColor = new Color32(152, 152, 152, 255) }
        };
        ListButtonStyle = new GUIStyle(ButtonStyle)
        {
            fixedHeight = 26f,
            alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip,
            padding = new RectOffset(9, 8, 0, 0)
        };
        ActiveListButtonStyle = new GUIStyle(ListButtonStyle);
        ActiveListButtonStyle.normal.background = selected;
        ActiveListButtonStyle.normal.textColor = Workspace.AccentColor;
        ActiveListButtonStyle.hover.background = selected;
        ActiveListButtonStyle.hover.textColor = Workspace.AccentColor;
        WellBoxStyle = new GUIStyle(GUIStyle.none)
        {
            padding = new RectOffset(6, 6, 6, 6),
            margin = new RectOffset(0, 0, 0, 0)
        };
        WellBoxStyle.normal.background = field;
        ButtonLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fixedHeight = 24f };
        TreeStyle = new GUIStyle(ButtonStyle) { fixedHeight = 20f, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
        ActiveTreeStyle = new GUIStyle(TreeStyle);
        ActiveTreeStyle.normal.background = selected;
        ActiveTreeStyle.normal.textColor = Workspace.AccentColor;
        CameraAxisStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 10,
            fontStyle = FontStyle.Bold,
            padding = new RectOffset(),
            normal = { textColor = BarColor }
        };
        AssetCardStyle = new GUIStyle(ButtonStyle) { fixedHeight = 0f };
        ActiveAssetCardStyle = new GUIStyle(ActiveButtonStyle) { fixedHeight = 0f };
        TextStyle = new GUIStyle(GUI.skin.textField)
        {
            fontSize = 12,
            fixedHeight = 24f,
            border = new RectOffset(),
            padding = new RectOffset(7, 7, 4, 3)
        };
        TextStyle.normal.background = field;
        TextStyle.hover.background = field;
        TextStyle.active.background = idle;
        TextStyle.focused.background = idle;
        FooterStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 12,
            normal = { textColor = new Color32(191, 191, 191, 255) }
        };
        AssetFunctionStyle = new GUIStyle(FooterStyle)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 10,
            padding = new RectOffset(0, 0, 0, 0)
        };
        WorldLabelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(4, 4, 0, 0),
            wordWrap = false,
            clipping = TextClipping.Clip,
            normal = { textColor = Color.white }
        };
        AssetLabelStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 12,
            padding = new RectOffset(1, 1, 0, 0),
            wordWrap = true,
            clipping = TextClipping.Clip
        };
        EditorSkin = Object.Instantiate(GUI.skin);
        EditorSkin.hideFlags = HideFlags.HideAndDontSave;
        closedArrow = ArrowTexture(Vector2Int.right, Color.clear);
        openArrow = ArrowTexture(Vector2Int.down, Color.clear);
        Texture2D track = ColorTexture(new Color32(31, 31, 31, 255));
        Texture2D thumbHover = ColorTexture(new Color32(105, 105, 105, 255));
        EditorSkin.verticalScrollbar = TrackStyle(GUI.skin.verticalScrollbar, 12f, 0f);
        EditorSkin.horizontalScrollbar = TrackStyle(GUI.skin.horizontalScrollbar, 0f, 12f);
        EditorSkin.verticalScrollbarThumb = ThumbStyle(GUI.skin.verticalScrollbarThumb, 12f, 0f);
        EditorSkin.horizontalScrollbarThumb = ThumbStyle(GUI.skin.horizontalScrollbarThumb, 0f, 12f);
        EditorSkin.verticalScrollbarUpButton = StepStyle(GUI.skin.verticalScrollbarUpButton, Vector2Int.up);
        EditorSkin.verticalScrollbarDownButton = StepStyle(GUI.skin.verticalScrollbarDownButton, Vector2Int.down);
        EditorSkin.horizontalScrollbarLeftButton = StepStyle(GUI.skin.horizontalScrollbarLeftButton, Vector2Int.left);
        EditorSkin.horizontalScrollbarRightButton = StepStyle(GUI.skin.horizontalScrollbarRightButton, Vector2Int.right);
        EditorSkin.horizontalSlider = TrackStyle(GUI.skin.horizontalSlider, 0f, 12f);
        EditorSkin.horizontalSliderThumb = ThumbStyle(GUI.skin.horizontalSliderThumb, 10f, 12f);

        GUIStyle TrackStyle(GUIStyle source, float width, float height) =>
            FlatStyle(source, track, track, track, width, height);

        GUIStyle ThumbStyle(GUIStyle source, float width, float height) =>
            FlatStyle(source, selected, thumbHover, thumbHover, width, height);

        GUIStyle StepStyle(GUIStyle source, Vector2Int direction) =>
            FlatStyle(source, ArrowTexture(direction, new Color32(31, 31, 31, 255)),
                ArrowTexture(direction, new Color32(48, 48, 48, 255)),
                ArrowTexture(direction, new Color32(59, 59, 59, 255)), 12f, 12f);
    }

    internal bool DisclosureButton(Rect rect, bool expanded)
    {
        bool clicked = GUI.Button(rect, expanded ? CollapseGroup : ExpandGroup, GUIStyle.none);
        Texture2D? arrow = expanded ? openArrow : closedArrow;
        if (Event.current.type == EventType.Repaint && arrow != null)
            GUI.DrawTexture(new Rect(rect.center.x - 6f, rect.center.y - 6f, 12f, 12f), arrow);
        return clicked;
    }

    private static GUIStyle FlatStyle(GUIStyle source, Texture2D normal, Texture2D hover, Texture2D active,
        float width, float height)
    {
        var style = new GUIStyle(source)
        {
            fixedWidth = width,
            fixedHeight = height,
            border = new RectOffset(),
            padding = new RectOffset()
        };
        style.normal.background = normal;
        style.hover.background = hover;
        style.active.background = active;
        style.focused.background = normal;
        return style;
    }

    private Texture2D ArrowTexture(Vector2Int direction, Color background)
    {
        const int size = 12;
        var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
        var side = new Vector2Int(-direction.y, direction.x);
        var center = new Vector2Int(5, 5);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2Int offset = new Vector2Int(x, y) - center;
                int depth = offset.x * direction.x + offset.y * direction.y;
                int lateral = offset.x * side.x + offset.y * side.y;
                bool inside = depth >= -2 && depth <= 2 && Mathf.Abs(lateral) <= (2 - depth) / 2;
                texture.SetPixel(x, y, inside ? new Color32(184, 184, 184, 255) : background);
            }
        }
        texture.Apply();
        styleTextures.Add(texture);
        return texture;
    }

    private Texture2D ColorTexture(Color color)
    {
        var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, color);
        texture.Apply();
        styleTextures.Add(texture);
        return texture;
    }

    public void Dispose()
    {
        if (EditorSkin != null) Object.Destroy(EditorSkin);
        foreach (Texture2D texture in styleTextures) Object.Destroy(texture);
    }
}
