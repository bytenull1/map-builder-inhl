using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;

namespace MapBuilder;

/// <summary>
/// Owns the active draft, its saved state, and the recovery snapshot. See docs/station-prefabs.md.
/// </summary>
internal sealed partial class StationLibrary(string directory, string sourceBuild, IReadOnlyList<StockAsset> catalog,
    ManualLogSource log, string? pluginsDirectory = null)
{
    internal sealed record PrefabEntry(string Label, Func<StationDraft> Read, string? WritablePath = null,
        string? SourcePath = null, Guid? PackageId = null);
    internal sealed record PrefabImport(StationDraft Draft, string Destination, Action Write);

    internal string PrefabDirectory { get; } = Path.Combine(directory, "Prefabs");
    internal string RecoveryPath { get; } = Path.Combine(directory, "Recovery.station.json");
    internal PrefabPackages Packages { get; } = new(directory, catalog);
    internal string SourceBuild => sourceBuild;
    internal StationDraft Draft { get; private set; } = new(sourceBuild);
    internal string? CurrentPath { get; private set; }
    internal bool HasSavedPrefab => CurrentPath != null || readOnlyPrefab != null;
    internal bool Dirty => unsavedDraft || Draft.State != savedState;
    private (int History, StationGrid Grid) savedState = (0, StationGrid.Default);
    private bool unsavedDraft;
    private StationDraft? snapshotDraft;
    private (int History, StationGrid Grid) snapshotState;
    private PrefabEntry? readOnlyPrefab;

    internal StationDraft NewDraft() => new(sourceBuild);
    internal StationDraft Read(string path) => StationFile.Read(path, catalog);
    internal string[] Prefabs() => WorldPacks.PrefabFiles(PrefabDirectory);
    internal string CampaignPacksDirectory => Path.Combine(directory, "GlobalStations");
    internal string DefaultPackagePath() => DefaultExportPath()[..^StationFile.Extension.Length] + ".zip";
    internal string? DraftSourcePath => CurrentPath ?? readOnlyPrefab?.SourcePath;

    internal void UninstallPackage(Guid id)
    {
        Packages.Uninstall(id);
        if (readOnlyPrefab?.PackageId != id) return;
        readOnlyPrefab = null;
        unsavedDraft = true;
    }

    internal PrefabImport PrepareImport(string source, string name)
    {
        source = SharingPath(source);
        string destination = PathForName(name.Length == 0 ? FileLabel(source) : name);
        CheckSharingDestination(destination);
        using var stream = File.OpenText(source);
        var file = StationFile.ReadJson(stream);
        StationDraft draft = StationFile.Read(file, catalog);
        return new PrefabImport(draft, destination,
            () => WriteSharedPrefab(destination, () => StationFile.WriteJson(destination, file, replace: false)));
    }

    internal string DefaultExportPath()
    {
        string filename;
        try { filename = Path.GetFileName(PathForName(Draft.Name)); }
        catch (InvalidDataException) { filename = $"{Draft.Id:D}{StationFile.Extension}"; }
        return Path.Combine(directory, "Exports", filename);
    }

    internal string ExportDraft(string destination)
    {
        string path = SharingPath(destination);
        WriteSharedPrefab(path, () => StationFile.Write(path, Draft, Draft.Name, replace: false, catalog));
        return path;
    }

    private static string SharingPath(string input)
    {
        string path = input.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(StationFile.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Enter a full file path ending in {StationFile.Extension}.");
        return Path.GetFullPath(path);
    }

    private static void CheckSharingDestination(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
            throw new InvalidDataException($"'{Path.GetFileName(path)}' already exists. Choose a different filename.");
    }

    private static void WriteSharedPrefab(string path, Action write)
    {
        CheckSharingDestination(path);
        try { write(); }
        catch (IOException) { CheckSharingDestination(path); throw; }
    }

    internal PrefabEntry[] OpenEntries()
    {
        var entries = Prefabs().Select(path => new PrefabEntry(FileLabel(path), () => Read(path), path, path)).ToList();
        foreach (var (id, name, path) in Packages.Entries())
            entries.Add(new PrefabEntry($"{name} [installed ZIP]", () => Read(path), SourcePath: path, PackageId: id));
        if (pluginsDirectory != null)
        {
            foreach (string directory in WorldPacks.ModDirectories(pluginsDirectory))
            {
                // ModDirectories yields child directories under the plugin root.
                string source = Path.GetRelativePath(pluginsDirectory, Path.GetDirectoryName(directory)!);
                if (source == ".") source = "MapBuilder";
                foreach (string path in WorldPacks.PrefabFiles(Path.Combine(directory, "Prefabs")))
                    entries.Add(new PrefabEntry($"{FileLabel(path)} [{source} · read-only]", () => Read(path), SourcePath: path));
            }
        }
        entries.AddRange(MapBuilderApi.RegisteredPrefabs().Select(prefab =>
            new PrefabEntry($"{prefab.Name} [{prefab.Id} · read-only]", prefab.Snapshot.Clone)));
        return entries.ToArray();
    }

    internal StationDraft ReadSaved() => CurrentPath is { } path ? Read(path) :
        readOnlyPrefab?.Read() ?? throw new InvalidOperationException("The active draft has no saved prefab.");

    private const string SamplePrefix = "MapBuilder.Samples.";

    internal static IEnumerable<string> SampleNames() => EmbeddedSamples;

    private static readonly string[] EmbeddedSamples =
        typeof(StationLibrary).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(SamplePrefix, StringComparison.Ordinal) &&
                name.EndsWith(StationFile.Extension, StringComparison.Ordinal))
            .Select(name => name[SamplePrefix.Length..^StationFile.Extension.Length])
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal StationDraft ReadSample(string name)
    {
        using Stream sample = typeof(StationLibrary).Assembly.GetManifestResourceStream(SamplePrefix + name + StationFile.Extension)
            ?? throw new InvalidDataException($"Bundled sample '{name}' is missing.");
        using var reader = new StreamReader(sample);
        return StationFile.Read(StationFile.ReadJson(reader), catalog);
    }

    internal string PathForName(string name)
    {
        if (name.Length is 0 or > 100 || name.EndsWith(".", StringComparison.Ordinal) ||
            name.Any(c => c < ' ' || "<>:\"/\\|?*".Contains(c)))
            throw new InvalidDataException("Enter a station name of up to 100 characters that can be used as a Windows filename.");
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                "123456789¹²³".Contains(stem[3])))
            throw new InvalidDataException("Choose a name that is not a reserved Windows device name.");
        return Path.Combine(PrefabDirectory, name, name + StationFile.Extension);
    }

    internal static string FileLabel(string path) => Path.GetFileName(path)[..^StationFile.Extension.Length];

    internal void Activate(StationDraft draft, string? path, bool fromRecovery, bool fromTemplate = false,
        PrefabEntry? source = null)
    {
        Draft = draft;
        CurrentPath = path;
        readOnlyPrefab = source;
        savedState = draft.State;
        unsavedDraft = fromRecovery || fromTemplate;
        if (fromRecovery)
        {
            snapshotDraft = draft;
            snapshotState = draft.State;
        }
    }

    /// <summary>
    /// Commit the prefab before updating the active path and saved state. Clear recovery only for a
    /// snapshot of this draft.
    /// </summary>
    internal void Save(string path, string name, bool replace)
    {
        string? previousUpdatedAt = Draft.UpdatedAt;
        Draft.UpdatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            StationFile.Write(path, Draft, name, replace, catalog);
        }
        catch
        {
            Draft.UpdatedAt = previousUpdatedAt;
            throw;
        }
        Draft.Name = name;
        CurrentPath = path;
        readOnlyPrefab = null;
        savedState = Draft.State;
        unsavedDraft = false;
        if (snapshotDraft != Draft) return;
        try
        {
            File.Delete(RecoveryPath);
            snapshotDraft = null;
        }
        catch (Exception error)
        {
            log.LogWarning($"Saved prefab, but could not remove recovery snapshot '{RecoveryPath}': {error.Message}");
        }
    }

    /// <summary>
    /// Write a recovery snapshot when a dirty draft has changed since the last snapshot.
    /// </summary>
    /// <returns>A status message if writing fails, or <see langword="null"/> otherwise.</returns>
    internal string? Snapshot()
    {
        if (!Dirty || (snapshotDraft == Draft && snapshotState == Draft.State)) return null;
        try
        {
            StationFile.Write(RecoveryPath, Draft, Draft.Name, File.Exists(RecoveryPath), catalog);
            snapshotDraft = Draft;
            snapshotState = Draft.State;
            return null;
        }
        catch (Exception error)
        {
            log.LogWarning($"Could not write recovery snapshot '{RecoveryPath}': {error.Message}");
            return "Recovery snapshot could not be written. See the BepInEx log.";
        }
    }
}
