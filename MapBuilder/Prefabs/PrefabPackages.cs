using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MapBuilder;

internal sealed class PrefabPackages(string root, IReadOnlyList<StockAsset> catalog)
{
    internal const string AssetPrefix = "custom.blockbench.";
    internal const string ModelDirectory = "PackageAssets";
    internal const string ModelExtension = ".bbmodel";
    internal const int MaxArchiveBytes = 128 * 1024 * 1024;
    private const int MaxEntries = 1024;
    private const int MaxModelBytes = 64 * 1024 * 1024;
    private const int MaxStationBytes = 16 * 1024 * 1024;
    private const int MaxDescriptionBytes = 64 * 1024;
    internal const string StationName = "Prefab.station.json";
    private const string DescriptionName = "description.md";

    internal string InstalledDirectory { get; } = Path.Combine(root, "InstalledPrefabs");
    internal string ModelsDirectory { get; } = Path.Combine(root, ModelDirectory);
    private string PersonalDirectory { get; } = Path.Combine(root, "Assets");
    internal string TrashDirectory { get; } = Path.Combine(root, "RemovedPrefabs");
    internal bool IsInstalled(Guid id) => Directory.Exists(Path.Combine(InstalledDirectory, id.ToString("N")));

    internal static IEnumerable<Guid> ModelIds(StationDraft draft) =>
        draft.Modules.Values.Select(module => module.AssetId).Distinct(StringComparer.Ordinal)
            .Where(id => id.StartsWith(AssetPrefix, StringComparison.Ordinal)).Select(id =>
                Guid.TryParseExact(id[AssetPrefix.Length..], "N", out Guid model)
                    ? model : throw new InvalidDataException($"Invalid custom model ID '{id}'."));

    private static string ModelName(Guid id) => id.ToString("N") + ModelExtension;

    internal string? FindModel(Guid id)
    {
        string personal = Path.Combine(PersonalDirectory, ModelName(id));
        if (File.Exists(personal)) return personal;
        string? legacy = WorldPacks.Files(PersonalDirectory, ModelExtension).FirstOrDefault(file =>
            Path.GetFileName(file).Equals(ModelName(id), StringComparison.OrdinalIgnoreCase));
        if (legacy != null) return legacy;
        string packaged = Path.Combine(ModelsDirectory, ModelName(id));
        return File.Exists(packaged) ? packaged : null;
    }

    internal string ModelLabel(Guid id, bool archived = false)
    {
        string? file = archived ? Path.Combine(TrashDirectory, "Models", ModelName(id)) : FindModel(id);
        if (file == null) return $"Missing model {id:N}";
        StockAsset? asset = catalog.FirstOrDefault(entry => entry.Id == AssetPrefix + id.ToString("N"));
        if (asset != null) return asset.Name;
        using var reader = File.OpenText(file);
        using var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
        if (!json.Read() || json.TokenType != JsonToken.StartObject)
            throw new InvalidDataException("Expected a JSON object.");
        while (json.Read())
        {
            if (json.Depth == 1 && json.TokenType == JsonToken.PropertyName)
            {
                if (string.Equals((string?)json.Value, "name", StringComparison.Ordinal))
                {
                    if (!json.Read()) break;
                    return json.TokenType == JsonToken.String ? (string?)json.Value ?? ModelName(id) : ModelName(id);
                }
                if (json.Read()) json.Skip();
            }
        }
        return ModelName(id);
    }

    internal void Export(string path, StationDraft draft, string? sourcePath)
    {
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Enter a full path ending in .zip.");
        var models = ModelIds(draft).ToDictionary(id => id, id => FindModel(id) ??
            throw new InvalidDataException($"Restore missing model {id:N} before packaging."));
        var record = StationFile.Record(draft, draft.Name);
        string? description = PrefabSummary.ReadDescription(draft, sourcePath);
        if (!string.IsNullOrWhiteSpace(description)) record["description"] = description;
        StationFile.Read(record, catalog);
        StationFile.WriteAtomic(path, replace: false, stream =>
        {
            long total = 0;
            int count = 0;
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var writer = new StringWriter())
                {
                    using (var json = new JsonTextWriter(writer))
                        record.WriteTo(json);
                    Add(StationName, Encoding.UTF8.GetBytes(writer.ToString()), MaxStationBytes);
                }
                foreach (var (id, file) in models) Add("Assets/" + ModelName(id), ReadFile(file, MaxModelBytes), MaxModelBytes);
                int index = 2;
                foreach (var photo in PrefabSummary.FindPhotos(sourcePath))
                {
                    byte[] image;
                    try { image = PrefabPhoto.Read(photo.Path); }
                    catch (InvalidDataException) { continue; }
                    string extension = image[0] == 137 ? ".png" : ".jpg";
                    string label = Path.GetFileNameWithoutExtension(photo.Path) == "01 Exterior"
                        ? "01 Exterior" : $"{index++:D2} View";
                    Add($"Photos/{label}{extension}", image, PrefabPhoto.MaxFileBytes);
                }

                void Add(string name, byte[] data, int limit)
                {
                    total += data.Length;
                    if (++count > MaxEntries || data.Length > limit || total > MaxArchiveBytes)
                        throw new InvalidDataException("The prefab package exceeds its file count or size limit.");
                    using var output = zip.CreateEntry(name).Open();
                    output.Write(data, 0, data.Length);
                }
            }
            if (stream.Length > MaxArchiveBytes) throw new InvalidDataException("The ZIP exceeds 128 MiB.");
        });
    }

    internal StationDraft Install(Stream stream, Guid? expectedId = null)
    {
        using var gate = Lock();
        if (stream.Length > MaxArchiveBytes) throw new InvalidDataException("The ZIP exceeds 128 MiB.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("The ZIP contains too many files.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        int photos = 0;
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            int limit = EntryLimit(name);
            if (limit == 0 || entry.Length > limit || !paths.Add(name) ||
                (name.StartsWith("Photos/", StringComparison.Ordinal) && ++photos > PrefabPhoto.MaxGalleryPhotos))
                throw new InvalidDataException($"Unexpected, oversized, or duplicate package entry '{name}'.");
            total += entry.Length;
            if (total > MaxArchiveBytes) throw new InvalidDataException("The expanded package exceeds 128 MiB.");
            entries.Add(name, entry);
        }
        if (!entries.Remove(StationName, out var station)) throw new InvalidDataException($"The ZIP needs {StationName}.");
        byte[] stationBytes = ReadEntry(station);
        using var reader = new StreamReader(new MemoryStream(stationBytes));
        StationDraft draft = StationFile.Read(StationFile.ReadJson(reader), catalog);
        if (expectedId is { } id && id != draft.Id) throw new InvalidDataException("The station ID differs from the online listing.");
        string destination = Path.Combine(InstalledDirectory, draft.Id.ToString("N"));
        if (Directory.Exists(destination)) throw new InvalidDataException("This prefab is already installed.");
        var models = ModelIds(draft).ToDictionary(model => "Assets/" + ModelName(model));
        foreach (string model in models.Keys)
        {
            if (!entries.ContainsKey(model)) throw new InvalidDataException($"The ZIP is missing {model}.");
        }
        if (entries.Keys.Any(name => name.StartsWith("Assets/", StringComparison.Ordinal) && !models.ContainsKey(name)))
            throw new InvalidDataException("The ZIP contains a model the station does not use.");

        string staging = Path.Combine(root, ".package-" + Guid.NewGuid().ToString("N"));
        string prefabFolder = Path.Combine(staging, "Prefab");
        var added = new List<string>();
        Directory.CreateDirectory(prefabFolder);
        try
        {
            File.WriteAllBytes(Path.Combine(prefabFolder, StationName), stationBytes);
            File.WriteAllText(Path.Combine(staging, "name.txt"), draft.Name);
            foreach (var (name, entry) in entries)
            {
                byte[] bytes = ReadEntry(entry);
                if (models.TryGetValue(name, out Guid model))
                {
                    using var modelReader = new StreamReader(new MemoryStream(bytes));
                    JObject data = StationFile.ReadJson(modelReader);
                    if (data["elements"] is not JArray) throw new InvalidDataException($"Invalid Blockbench model '{name}'.");
                    string? existing = FindModel(model);
                    if (existing != null)
                    {
                        if (!ReadFile(existing, MaxModelBytes).AsSpan().SequenceEqual(bytes))
                            throw new InvalidDataException($"Model {model:N} already exists with different contents.");
                        continue;
                    }
                    string archived = Path.Combine(TrashDirectory, "Models", ModelName(model));
                    if (File.Exists(archived) && !ReadFile(archived, MaxModelBytes).AsSpan().SequenceEqual(bytes))
                        throw new InvalidDataException($"Archived model {model:N} has different contents.");
                    string path = Path.Combine(ModelsDirectory, ModelName(model));
                    StationFile.WriteAtomic(path, replace: false, output => output.Write(bytes, 0, bytes.Length));
                    added.Add(path);
                    continue;
                }
                if (name.StartsWith("Photos/", StringComparison.Ordinal)) PrefabPhoto.Validate(bytes);
                string file = Path.Combine(prefabFolder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(file) ?? prefabFolder);
                File.WriteAllBytes(file, bytes);
            }
            Directory.CreateDirectory(InstalledDirectory);
            Directory.Move(staging, destination);
            return draft;
        }
        catch
        {
            foreach (string file in added) File.Delete(file);
            throw;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    internal void Uninstall(Guid id)
    {
        using var gate = Lock();
        string name = id.ToString("N");
        Directory.CreateDirectory(TrashDirectory);
        Directory.Move(Path.Combine(InstalledDirectory, name),
            Path.Combine(TrashDirectory, name + "-" + Guid.NewGuid().ToString("N")));
    }

    internal Guid[] ArchivedModels() => ModelFiles(Path.Combine(TrashDirectory, "Models"));
    internal Guid[] ManagedModels() => ModelFiles(ModelsDirectory);
    internal Guid[] PersonalModels() => ModelFiles(PersonalDirectory);

    internal IEnumerable<(Guid Id, string Name, string Path)> Entries()
    {
        if (!Directory.Exists(InstalledDirectory)) yield break;
        foreach (string folder in Directory.EnumerateDirectories(InstalledDirectory).OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.Combine(folder, "name.txt");
            string station = Path.Combine(folder, "Prefab", StationName);
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out Guid id) && File.Exists(station))
                yield return (id, File.Exists(name) ? File.ReadAllText(name) : id.ToString("N"), station);
        }
    }

    private static Guid[] ModelFiles(string directory)
    {
        var ids = new List<Guid>();
        foreach (string file in WorldPacks.Files(directory, ModelExtension))
        {
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out Guid id))
                ids.Add(id);
        }
        return ids.ToArray();
    }

    internal void ArchiveModel(Guid id, Action verifyUnused) => MoveModel(id, restore: false, verifyUnused);
    internal void RestoreModel(Guid id) => MoveModel(id, restore: true, null);

    private void MoveModel(Guid id, bool restore, Action? verifyUnused)
    {
        using var gate = Lock();
        verifyUnused?.Invoke();
        string archived = Path.Combine(TrashDirectory, "Models");
        string source = restore ? archived : ModelsDirectory;
        string target = restore ? ModelsDirectory : archived;
        Directory.CreateDirectory(target);
        string file = Path.Combine(source, ModelName(id));
        string destination = Path.Combine(target, ModelName(id));
        if (!restore && File.Exists(destination) && ReadFile(file, MaxModelBytes).AsSpan().SequenceEqual(ReadFile(destination, MaxModelBytes)))
        {
            File.Delete(file);
            return;
        }
        File.Move(file, destination);
    }

    private FileStream Lock()
    {
        Directory.CreateDirectory(root);
        return new FileStream(Path.Combine(root, ".packages.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static int EntryLimit(string name)
    {
        if (name == StationName) return MaxStationBytes;
        if (name == DescriptionName) return MaxDescriptionBytes;
        if (name.StartsWith("Assets/", StringComparison.Ordinal) && name.EndsWith(ModelExtension, StringComparison.Ordinal) &&
            Guid.TryParseExact(name[7..^ModelExtension.Length], "N", out Guid id) && name == "Assets/" + ModelName(id))
            return MaxModelBytes;
        if (name.StartsWith("Photos/", StringComparison.Ordinal) && name.Length is >= 13 and <= 64 && name[7] is >= '0' and <= '9' &&
            name[7..].All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ' or '.' or '-' or '_') &&
            (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
             name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
            return PrefabPhoto.MaxFileBytes;
        return 0;
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var reader = new BinaryReader(entry.Open());
        byte[] data = reader.ReadBytes((int)entry.Length);
        if (data.Length != entry.Length || reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException($"Invalid length for {entry.FullName}.");
        return data;
    }

    private static byte[] ReadFile(string file, int limit)
    {
        using var reader = new BinaryReader(File.OpenRead(file));
        long length = reader.BaseStream.Length;
        if (length > limit) throw new InvalidDataException($"'{Path.GetFileName(file)}' exceeds its package size limit.");
        byte[] data = reader.ReadBytes((int)length);
        if (data.Length != length || reader.BaseStream.ReadByte() != -1)
            throw new IOException($"'{Path.GetFileName(file)}' changed while it was read.");
        return data;
    }
}
