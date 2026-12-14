using UnityEngine;
using UnityEngine.InputSystem;

namespace MapBuilder;

internal sealed class PlaytestHud(StationDraft draft)
{
    private float terminalNoticeUntil;
    private string terminalNotice = "";
    private GUIStyle? terminalNoticeStyle;

    internal void ShowDisabledTerminal(string message)
    {
        terminalNotice = message;
        terminalNoticeUntil = Time.unscaledTime + 3f;
    }

    internal void Draw(Key toggle)
    {
        float width = Mathf.Min(420f, Screen.width - 20f);
        GUI.Box(new Rect((Screen.width - width) * 0.5f, 10f, width, 47f),
            $"{draft.Name}  |  Playtest\n{toggle} Return to editor  |  Disposable inventory & credits");
        if (Time.unscaledTime >= terminalNoticeUntil) return;
        terminalNoticeStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
            wordWrap = true,
            normal = { textColor = Color.white }
        };
        Rect notice = new((Screen.width - width) * 0.5f, 64f, width, 34f);
        Workspace.FillRect(notice, new Color32(21, 23, 26, 245));
        GUI.Label(notice, terminalNotice, terminalNoticeStyle);
    }
}
