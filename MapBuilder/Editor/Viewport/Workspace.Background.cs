using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private void UpdateViewport()
    {
        Rect view = panelLayout.Viewport;
        Rect pixels = new(view.x, Screen.height - view.yMax, Mathf.Max(1f, view.width), view.height);
        if (Camera.pixelRect != pixels)
        {
            Camera.pixelRect = pixels;
            Camera.aspect = pixels.width / pixels.height;
        }
        viewportBackground.UpdatePosition(Camera);
    }
}
