using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace MapBuilder;

internal sealed partial class StationLibrary
{
    internal Dictionary<Guid, List<string>> ModelUsage(string savesDirectory, IEnumerable<(string Id, string Label)> active)
    {
        var usage = new Dictionary<Guid, List<string>>();
        foreach (Guid model in PrefabPackages.ModelIds(Draft)) Track(model, "Current draft");
        foreach (var (id, label) in active) TrackId(id, label);
        foreach (var entry in OpenEntries())
        {
            foreach (Guid model in PrefabPackages.ModelIds(entry.Read())) Track(model, entry.Label);
        }
        if (File.Exists(RecoveryPath)) Scan(RecoveryPath, "Recovery draft");
        ScanTree(CampaignPacksDirectory, StationFile.Extension);
        ScanPacks(CampaignPacksDirectory);
        ScanTree(Path.Combine(directory, "Exports"), StationFile.Extension);
        if (pluginsDirectory != null)
        {
            foreach (string folder in WorldPacks.ModDirectories(pluginsDirectory))
            {
                ScanTree(folder, StationFile.Extension);
                ScanPacks(Path.Combine(folder, "Packs"));
            }
        }
        ScanTree(savesDirectory, ".json");
        return usage;

        void ScanPacks(string folder)
        {
            foreach (string file in WorldPacks.Files(folder, StationPack.Extension))
            {
                foreach (var station in StationPack.Read(file).Stations)
                {
                    Scan(WorldPacks.PrefabPath(folder, station.PrefabFile), $"World Pack {Path.GetFileName(file)}");
                }
            }
        }

        void ScanTree(string folder, string extension)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                FileAttributes attributes = File.GetAttributes(path);
                bool directory = attributes.HasFlag(FileAttributes.Directory);
                if (!directory && !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) continue;
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException($"Could not check references through filesystem link {path}.");
                if (directory) ScanTree(path, extension);
                else Scan(path, Path.GetFileName(path));
            }
        }

        void Scan(string file, string label)
        {
            try
            {
                using var stream = File.OpenText(file);
                if (stream.BaseStream.Length > PrefabPackages.MaxArchiveBytes)
                    throw new InvalidDataException("File exceeds the scan limit.");
                using var json = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
                if (!json.Read() || json.TokenType != JsonToken.StartObject)
                    throw new InvalidDataException("Expected a JSON object.");
                while (json.Read())
                {
                    if (json.TokenType == JsonToken.String && json.Value is string id)
                        TrackId(id, label);
                }
            }
            catch (Exception error)
            {
                throw new InvalidDataException($"Could not check references in {file}: {error.Message}", error);
            }
        }

        void TrackId(string id, string label)
        {
            if (id.StartsWith(PrefabPackages.AssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(id[PrefabPackages.AssetPrefix.Length..], "N", out Guid model)) Track(model, label);
        }

        void Track(Guid model, string label)
        {
            if (!usage.TryGetValue(model, out var labels)) usage.Add(model, labels = []);
            if (!labels.Contains(label)) labels.Add(label);
        }
    }
}
