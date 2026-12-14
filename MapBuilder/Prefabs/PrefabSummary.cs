using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MapBuilder;

/// <summary>
/// Discovers companion preview photos and formats prefab descriptions and stats for the Open Prefab menu.
/// See docs/station-prefabs.md.
/// </summary>
internal static class PrefabSummary
{
    internal readonly record struct PhotoItem(string Path, string Caption);

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg"];
    private static readonly StringComparer PathComparer =
        Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static string PhotosDirectory(string sourcePath)
    {
        string directory = Path.GetDirectoryName(sourcePath) ?? "";
        string stem = StationLibrary.FileLabel(sourcePath);
        return IsPerStationDirectory(directory, stem)
            ? Path.Combine(directory, "Photos")
            : Path.Combine(directory, stem, "Photos");
    }

    internal static string ExteriorPhotoPath(string sourcePath) =>
        Path.Combine(PhotosDirectory(sourcePath), "01 Exterior.png");

    internal static string NextPhotoPath(string sourcePath)
    {
        string photosDirectory = PhotosDirectory(sourcePath);
        int nextIndex = 2;
        if (Directory.Exists(photosDirectory))
        {
            try
            {
                foreach (string file in Directory.GetFiles(photosDirectory))
                {
                    if (!IsSupportedImage(file)) continue;
                    int index = LeadingIndex(Path.GetFileNameWithoutExtension(file));
                    if (index >= nextIndex) nextIndex = index + 1;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return Path.Combine(photosDirectory, $"{nextIndex:D2} View.png");
    }

    internal static PhotoItem[] FindPhotos(string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath)) return [];
        string? directory = Path.GetDirectoryName(sourcePath);
        if (string.IsNullOrEmpty(directory)) return [];
        string stem = StationLibrary.FileLabel(sourcePath);
        var paths = new List<string>();
        var seen = new HashSet<string>(PathComparer);

        void AddIfImage(string candidate)
        {
            if (paths.Count >= PrefabPhoto.MaxGalleryPhotos || !IsSupportedImage(candidate)) return;
            string full = Path.GetFullPath(candidate);
            if (seen.Add(full)) paths.Add(full);
        }

        void AddDirectoryImages(string folder)
        {
            if (paths.Count >= PrefabPhoto.MaxGalleryPhotos || !Directory.Exists(folder)) return;
            try
            {
                string[] files = Directory.GetFiles(folder);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    AddIfImage(file);
                    if (paths.Count >= PrefabPhoto.MaxGalleryPhotos) break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        if (IsPerStationDirectory(directory, stem))
        {
            AddDirectoryImages(Path.Combine(directory, "Photos"));
            AddDirectoryImages(directory);
        }
        else
        {
            AddDirectoryImages(Path.Combine(directory, stem, "Photos"));
            AddDirectoryImages(Path.Combine(directory, stem));
            if (paths.Count < PrefabPhoto.MaxGalleryPhotos && Directory.Exists(directory))
            {
                try
                {
                    string[] files = Directory.GetFiles(directory);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string file in files)
                    {
                        if (MatchesCompanionImage(Path.GetFileNameWithoutExtension(file), stem)) AddIfImage(file);
                        if (paths.Count >= PrefabPhoto.MaxGalleryPhotos) break;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        var items = new PhotoItem[paths.Count];
        for (int i = 0; i < paths.Count; i++)
        {
            items[i] = new PhotoItem(paths[i], PhotoCaption(paths[i], stem));
        }
        return items;
    }

    internal static string? ReadDescription(StationDraft draft, string? sourcePath)
    {
        if (!string.IsNullOrWhiteSpace(draft.Description)) return draft.Description;
        if (string.IsNullOrWhiteSpace(sourcePath)) return null;
        string? directory = Path.GetDirectoryName(sourcePath);
        if (string.IsNullOrEmpty(directory)) return null;
        string stem = StationLibrary.FileLabel(sourcePath);
        string[] candidates = IsPerStationDirectory(directory, stem)
            ? [Path.Combine(directory, stem + ".description.md"), Path.Combine(directory, "description.md")]
            : [Path.Combine(directory, stem + ".description.md")];
        foreach (string candidate in candidates)
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                string text = File.ReadAllText(candidate).Trim();
                if (text.Length > 0) return text;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    private static bool IsPerStationDirectory(string directory, string stem) =>
        PathComparer.Equals(Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), stem);

    private static int LeadingIndex(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsDigit(text[i])) i++;
        if (i == 0 || i >= text.Length || text[i] is not (' ' or '-' or '_' or '.')) return 0;
        return int.TryParse(text[..i], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;
    }

    internal static string BuildStats(StationDraft draft)
    {
        int rooms = draft.Rooms.Count;
        int modules = draft.Modules.Count;
        int docks = 0;
        int evaAirlocks = 0;
        foreach (StationModule module in draft.Modules.Values)
        {
            if (module.AssetId == StockCatalog.DockId) docks++;
            else if (module.AssetId == StockCatalog.EvaAirlockId) evaAirlocks++;
        }

        var parts = new List<string>(4)
        {
            CountLabel(rooms, "room", "rooms"),
            CountLabel(modules, "module", "modules")
        };
        if (docks > 0) parts.Add(CountLabel(docks, "dock", "docks"));
        if (evaAirlocks > 0) parts.Add(CountLabel(evaAirlocks, "EVA airlock", "EVA airlocks"));
        return string.Join(" · ", parts);
    }

    internal static string BuildMetadata(StationDraft draft, string? sourcePath)
    {
        string author = string.IsNullOrWhiteSpace(draft.Author) ? "Unknown" : draft.Author.Trim();
        string? updated = FormatUpdatedDate(draft.UpdatedAt, sourcePath);
        return updated == null ? $"Author: {author}" : $"Author: {author} · Updated: {updated}";
    }

    private static string? FormatUpdatedDate(string? updatedAt, string? sourcePath)
    {
        if (!string.IsNullOrWhiteSpace(updatedAt))
        {
            string trimmed = updatedAt.Trim();
            if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed))
            {
                return parsed.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            return trimmed;
        }
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return null;
        try
        {
            return File.GetLastWriteTime(sourcePath).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static string FormatDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return "<color=#9C9C9C><i>No player summary provided.</i></color>";
        string normalized = description.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        string[] lines = normalized.Split('\n');
        var output = new StringBuilder(normalized.Length + 64);
        bool previousBlank = true;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0)
            {
                if (!previousBlank && output.Length > 0)
                {
                    output.Append('\n');
                    previousBlank = true;
                }
                continue;
            }
            if (output.Length > 0) output.Append('\n');
            previousBlank = false;

            if (TryStripHeading(trimmed, out int level, out string heading))
            {
                string color = level == 1 ? "#FFFFFF" : "#E4ECF5";
                output.Append($"<color={color}><b>").Append(FormatInline(heading)).Append("</b></color>");
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                output.Append("  <color=#8AB4D8>•</color> ").Append(FormatInline(trimmed[2..].TrimStart()));
            }
            else
            {
                output.Append(FormatInline(trimmed));
            }
        }
        return output.ToString();
    }

    internal static string PhotoCaption(string photoPath, string stationStem)
    {
        string name = Path.GetFileNameWithoutExtension(photoPath).Trim();
        if (name.StartsWith(stationStem, StringComparison.OrdinalIgnoreCase))
        {
            string rest = name[stationStem.Length..].TrimStart();
            if (rest.StartsWith("-", StringComparison.Ordinal) || rest.StartsWith("_", StringComparison.Ordinal))
            {
                rest = rest[1..].TrimStart();
            }
            name = rest;
        }
        name = StripLeadingIndex(name).Replace('_', ' ').Trim();
        return name.Length > 0 ? name : "Preview";
    }

    private static bool IsSupportedImage(string path)
    {
        string extension = Path.GetExtension(path);
        foreach (string supported in ImageExtensions)
        {
            if (string.Equals(extension, supported, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static bool MatchesCompanionImage(string baseName, string stem)
    {
        if (string.Equals(baseName, stem, StringComparison.OrdinalIgnoreCase)) return true;
        if (!baseName.StartsWith(stem, StringComparison.OrdinalIgnoreCase) || baseName.Length <= stem.Length) return false;
        char separator = baseName[stem.Length];
        return separator is ' ' or '-' or '_';
    }

    private static string StripLeadingIndex(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsDigit(text[i])) i++;
        if (i == 0 || i >= text.Length) return text;
        if (text[i] is ' ' or '-' or '_' or '.')
        {
            return text[(i + 1)..].TrimStart(' ', '-', '_');
        }
        return text;
    }

    private static bool TryStripHeading(string line, out int level, out string heading)
    {
        int hashes = 0;
        while (hashes < line.Length && hashes < 3 && line[hashes] == '#') hashes++;
        if (hashes > 0 && hashes < line.Length && line[hashes] == ' ')
        {
            level = hashes;
            heading = line[(hashes + 1)..].Trim();
            return heading.Length > 0;
        }
        level = 0;
        heading = "";
        return false;
    }

    private static string FormatInline(string text)
    {
        string safe = text.Replace('<', '‹').Replace('>', '›');
        var result = new StringBuilder(safe.Length + 16);
        int i = 0;
        while (i < safe.Length)
        {
            if (safe[i] == '`')
            {
                int close = safe.IndexOf('`', i + 1);
                if (close > i + 1)
                {
                    result.Append("<color=#B8D8F0>").Append(safe, i + 1, close - i - 1).Append("</color>");
                    i = close + 1;
                    continue;
                }
            }
            if (i + 1 < safe.Length && safe[i] == '*' && safe[i + 1] == '*')
            {
                int close = safe.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (close > i + 2)
                {
                    result.Append("<b>").Append(safe, i + 2, close - i - 2).Append("</b>");
                    i = close + 2;
                    continue;
                }
            }
            if (safe[i] == '*')
            {
                int close = safe.IndexOf('*', i + 1);
                if (close > i + 1)
                {
                    result.Append("<i>").Append(safe, i + 1, close - i - 1).Append("</i>");
                    i = close + 1;
                    continue;
                }
            }
            result.Append(safe[i]);
            i++;
        }
        return result.ToString();
    }

    private static string CountLabel(int count, string singular, string plural) =>
        $"{count.ToString("N0", CultureInfo.InvariantCulture)} {(count == 1 ? singular : plural)}";
}
