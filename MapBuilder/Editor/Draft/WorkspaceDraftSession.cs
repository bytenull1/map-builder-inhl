using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class WorkspaceDraftSession(StationLibrary library, DraftSceneProjection projection)
{
    private float nextRecovery;

    internal string? Replace(StationDraft draft, string? path, bool fromRecovery, bool fromTemplate,
        StationLibrary.PrefabEntry? source, Action? beforeActivate, Action prepareSwitch)
    {
        var staged = new List<Instance>();
        try
        {
            foreach (StationModule module in draft.Modules.Values) staged.Add(projection.CreateInstance(module, draft));
            beforeActivate?.Invoke();
        }
        catch
        {
            foreach (Instance instance in staged) DraftSceneProjection.DestroyInstance(instance);
            throw;
        }

        string? recoveryWarning = fromRecovery ? null : library.Snapshot();
        prepareSwitch();
        projection.Clear();
        library.Activate(draft, path, fromRecovery, fromTemplate, source);
        projection.Install(staged, library.Draft);
        return recoveryWarning;
    }

    internal string? SnapshotIfDue()
    {
        if (Time.unscaledTime < nextRecovery) return null;
        nextRecovery = Time.unscaledTime + 5f;
        return Snapshot();
    }

    internal string? Snapshot() => library.Snapshot();
}
