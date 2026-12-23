using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace MapBuilder;

internal static class OnlinePrefabCatalog
{
    // The catalog is public when the project repository is published.
    private static readonly Uri Catalog = new("https://raw.githubusercontent.com/bytenull1/map-builder-inhl/main/prefab-gallery/catalog.json");
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    internal sealed record Entry(Guid StationId, string Name, string Author, Version Version, string GameBuild,
        Version MinimumMapBuilder, string Description, Uri Download, Uri? Screenshot, string Sha256);

    internal static bool IsCompatible(Entry entry, Version pluginVersion) =>
        NormalizeVersion(entry.MinimumMapBuilder) <= NormalizeVersion(pluginVersion);

    private static Version NormalizeVersion(Version version) =>
        new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));

    internal static async Task<Entry[]> FetchAsync(CancellationToken cancellation)
    {
        byte[] bytes = await DownloadAsync(Catalog, 512 * 1024, cancellation).ConfigureAwait(false);
        using var reader = new StreamReader(new MemoryStream(bytes));
        return Parse(reader);
    }

    internal static Entry[] Parse(TextReader reader)
    {
        JObject document = StationFile.ReadJson(reader);
        if ((int?)document["schemaVersion"] != 1 || document["prefabs"] is not JArray { Count: <= 256 } entries)
            throw new InvalidDataException("The online prefab catalog uses an unsupported format.");
        var result = entries.Select(entry =>
        {
            if (entry is not JObject row ||
                !Guid.TryParse((string?)row["stationId"], out Guid id) || id == Guid.Empty ||
                !Version.TryParse((string?)row["version"], out Version? version) ||
                !Version.TryParse((string?)row["minMapBuilder"], out Version? minimum))
                throw new InvalidDataException("An online prefab listing has an invalid ID or version.");
            string hash = Text(row, "sha256", 64);
            if (hash.Length != 64 || !hash.All(Uri.IsHexDigit))
                throw new InvalidDataException("An online prefab listing has an invalid SHA-256.");
            return new Entry(id, Text(row, "name", 100), Text(row, "author", 100), version,
                Text(row, "gameBuild", 64), minimum, Text(row, "description", 3000),
                Link(Text(row, "download", 1500)), row["screenshot"] == null ? null : Link(Text(row, "screenshot", 1500)), hash);
        }).ToArray();
        if (result.Select(entry => entry.StationId).Distinct().Count() != result.Length)
            throw new InvalidDataException("The online catalog lists a station more than once.");
        return result;
    }

    private static string Text(JObject row, string key, int maxLength) =>
        row[key]?.Type == JTokenType.String && (string?)row[key] is { Length: > 0 } value && value.Length <= maxLength
            ? value : throw new InvalidDataException($"An online prefab listing has an invalid {key}.");

    private static Uri Link(string value) => new(Catalog, value);

    internal static async Task<byte[]> FetchPackageAsync(Entry entry, CancellationToken cancellation)
    {
        byte[] bytes = await DownloadAsync(entry.Download, PrefabPackages.MaxArchiveBytes, cancellation).ConfigureAwait(false);
        using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        if (!hash.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download did not match the catalog's SHA-256.");
        return bytes;
    }

    internal static async Task<byte[]> FetchScreenshotAsync(Uri uri, CancellationToken cancellation)
    {
        byte[] bytes = await DownloadAsync(uri, PrefabPhoto.MaxFileBytes, cancellation).ConfigureAwait(false);
        PrefabPhoto.Validate(bytes);
        return bytes;
    }

    private static async Task<byte[]> DownloadAsync(Uri uri, int limit, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        for (int redirect = 0; redirect < 5; redirect++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.Host is not ("github.com" or "raw.githubusercontent.com" or "release-assets.githubusercontent.com" or
                    "objects.githubusercontent.com"))
                throw new InvalidDataException("Online prefabs use public HTTPS links hosted by GitHub.");
            using HttpResponseMessage response =
                await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                uri = new Uri(uri, location);
                continue;
            }
            if (response.StatusCode == HttpStatusCode.NotFound && uri == Catalog)
                throw new IOException("The public prefab catalog is unavailable.");
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("The download exceeds its size limit.");
            using Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var output = new MemoryStream();
            byte[] buffer = new byte[64 * 1024];
            int count;
            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
            {
                if (output.Length + count > limit) throw new InvalidDataException("The download exceeds its size limit.");
                output.Write(buffer, 0, count);
            }
            return output.ToArray();
        }
        throw new IOException("The download redirected too many times.");
    }
}
