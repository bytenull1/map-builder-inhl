using System;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private readonly ViewportShading shading;
    private readonly Action refreshComparisonView;

    internal ViewportViewMode ViewMode => shading.Mode;

    private bool NeedsDetailedDraft() => inspector.Scaling || HasHiddenModules();

    internal void SetViewMode(ViewportViewMode next)
    {
        if (next == ViewportViewMode.Lod) SetIsolatedRoom(null);
        shading.SetMode(next, Draft, Preview,
            assetIndex >= 0 && assetIndex < catalog.Count ? catalog[assetIndex].Category : null,
            showCeilings, refreshComparisonView);
    }

    private void UpdateViewMode() => shading.Update(Draft, showCeilings, refreshComparisonView);
}
