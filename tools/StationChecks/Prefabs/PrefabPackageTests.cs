using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MapBuilder;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabPackageTests
{
    private const string Model = """{"name":"Supply crate","elements":[]}""";
    private readonly Guid model = Guid.NewGuid();
    private string AssetId => $"{PrefabPackages.AssetPrefix}{model:N}";

    [Fact]
    public void SharedModelsSurviveUninstall()
    {
        using var author = new PrefabTestLibrary();
        using var receiver = new PrefabTestLibrary();
        string authorAssets = Directory.CreateDirectory(Path.Combine(author.DirectoryPath, "Assets")).FullName;
        File.WriteAllText(Path.Combine(authorAssets, $"{model:N}.bbmodel"), Model);
        StationLibrary source = author.Open();
        StationLibrary target = receiver.Open();
        StationDraft first = Install("Receiving", source, target);
        StationDraft second = Install("Warehouse", source, target);

        Assert.Equal(2, target.Packages.Entries().Count());
        Assert.Equal(model, Assert.Single(target.Packages.ManagedModels()));
        Assert.Empty(target.Packages.PersonalModels());
        Assert.All(target.OpenEntries().Where(entry => entry.PackageId.HasValue), entry => Assert.Null(entry.WritablePath));

        string saves = Directory.CreateDirectory(Path.Combine(receiver.DirectoryPath, "saves")).FullName;
        string campaign = Path.Combine(saves, "Docked.json");
        File.WriteAllText(campaign, $$"""
            {"MapBuilderStations":{"stations":[{"prefab":{"modules":[{"assetId":"{{AssetId}}"}]} }] } }
            """);
        var open = target.OpenEntries().Single(entry => entry.PackageId == first.Id);
        target.Activate(open.Read(), null, fromRecovery: false, source: open);
        target.UninstallPackage(first.Id);
        Assert.False(target.HasSavedPrefab);
        Assert.True(target.Dirty);
        Assert.Equal(first.Id, target.Draft.Id);
        target.Activate(target.NewDraft(), null, fromRecovery: false);
        Assert.Equal(second.Id, Assert.Single(target.Packages.Entries()).Id);
        Assert.Contains("Warehouse [installed ZIP]", target.ModelUsage(saves, [])[model]);
        target.Packages.Uninstall(second.Id);
        Assert.Empty(target.Packages.Entries());
        Assert.Equal("Docked.json", Assert.Single(target.ModelUsage(saves, [])[model]));
        File.Delete(campaign);
        Assert.Empty(target.ModelUsage(saves, []));

        target.Packages.ArchiveModel(model, () => Assert.Empty(target.ModelUsage(saves, [])));
        Assert.Null(target.Packages.FindModel(model));
        Assert.Equal(model, Assert.Single(target.Packages.ArchivedModels()));
        target.Packages.RestoreModel(model);
        Assert.Equal(model, Assert.Single(target.Packages.ManagedModels()));
    }

    [Fact]
    public void InstallReusesModelWithoutOwningIt()
    {
        using var author = new PrefabTestLibrary();
        using var receiver = new PrefabTestLibrary();
        foreach (string root in new[] { author.DirectoryPath, receiver.DirectoryPath })
        {
            string assets = Directory.CreateDirectory(Path.Combine(root, "Assets")).FullName;
            File.WriteAllText(Path.Combine(assets, $"{model:N}.bbmodel"), Model);
        }

        StationLibrary target = receiver.Open();
        StationDraft draft = Install("Receiving", author.Open(), target);
        target.Packages.Uninstall(draft.Id);
        Assert.Empty(target.Packages.ManagedModels());
        Assert.Equal(model, Assert.Single(target.Packages.PersonalModels()));
    }

    [Fact]
    public void ZipCannotWriteOutsideThePackageDirectories()
    {
        using var files = new PrefabTestLibrary();
        using var input = new MemoryStream();
        using (var zip = new ZipArchive(input, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("Photos/../../Outside.png");
        }

        input.Position = 0;
        StationLibrary library = files.Open();
        Assert.Throws<InvalidDataException>(() => library.Packages.Install(input));
        Assert.Empty(library.Packages.Entries());
        Assert.Empty(library.Packages.ManagedModels());
    }

    [Fact]
    public void CatalogResolvesFilesAndReleaseAssets()
    {
        var entry = new JObject
        {
            ["stationId"] = Guid.NewGuid().ToString(),
            ["name"] = "Receiving",
            ["author"] = "Author",
            ["version"] = "1.0.0",
            ["gameBuild"] = "0.9.0.5",
            ["minMapBuilder"] = "1.0.0",
            ["description"] = "A freight station.",
            ["download"] = "downloads/receiving-v1.0.0.zip",
            ["screenshot"] = "photos/receiving.png",
            ["sha256"] = new string('a', 64)
        };
        var catalog = new JObject { ["schemaVersion"] = 1, ["prefabs"] = new JArray(entry) };
        using var folderReader = new StringReader(catalog.ToString());
        var folder = Assert.Single(OnlinePrefabCatalog.Parse(folderReader));
        Assert.EndsWith("/main/prefab-gallery/downloads/receiving-v1.0.0.zip", folder.Download.AbsolutePath);
        Assert.EndsWith("/main/prefab-gallery/photos/receiving.png", folder.Screenshot!.AbsolutePath);
        entry["download"] = "https://github.com/author/stations/releases/download/v1/receiving.zip";
        using var releaseReader = new StringReader(catalog.ToString());
        Assert.Equal("github.com", Assert.Single(OnlinePrefabCatalog.Parse(releaseReader)).Download.Host);
    }

    [Theory]
    [InlineData("1.0.0", "1.1.0", true)]
    [InlineData("1.1.0", "1.1.0", true)]
    [InlineData("1.1.0.0", "1.1.0", true)]
    [InlineData("1.1", "1.1.0", true)]
    [InlineData("1.1.1", "1.1.0", false)]
    [InlineData("1.2.0", "1.1.0", false)]
    public void CatalogCompatibilityChecksNormalizedMapBuilderVersionOnly(string minimum, string plugin, bool expected)
    {
        var entry = new OnlinePrefabCatalog.Entry(Guid.NewGuid(), "Switchyard", "Author", new Version("1.0.0"),
            "0.9.0.5", new Version(minimum), "Description",
            new Uri("https://github.com/bytenull1/map-builder-inhl/releases/download/v1/switchyard.zip"),
            null, new string('a', 64));

        Assert.Equal(expected, OnlinePrefabCatalog.IsCompatible(entry, new Version(plugin)));
    }

    [Fact]
    public void InvalidLaterModelRollsBackTheInstallation()
    {
        using var files = new PrefabTestLibrary();
        StationLibrary library = files.Open();
        StationDraft draft = NewDraft("Receiving");
        Guid broken = Guid.NewGuid();
        draft.Place($"{PrefabPackages.AssetPrefix}{broken:N}", Pose.identity, Vector3.one, null);
        using var input = new MemoryStream();
        using (var zip = new ZipArchive(input, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write("Prefab.station.json", StationFile.Record(draft, draft.Name).ToString());
            Write($"Assets/{model:N}.bbmodel", Model);
            Write($"Assets/{broken:N}.bbmodel", "{}");

            void Write(string path, string value)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(value);
            }
        }

        input.Position = 0;
        Assert.Throws<InvalidDataException>(() => library.Packages.Install(input));
        Assert.Empty(library.Packages.Entries());
        Assert.Empty(library.Packages.ManagedModels());
    }

    private StationDraft Install(string name, StationLibrary source, StationLibrary target)
    {
        StationDraft draft = NewDraft(name);
        string path = Path.Combine(Path.GetDirectoryName(source.RecoveryPath)!, name + ".zip");
        source.Packages.Export(path, draft, null);
        using var input = File.OpenRead(path);
        StationDraft installed = target.Packages.Install(input, draft.Id);
        Assert.Equal(draft.Id, installed.Id);
        Assert.Equal(AssetId, Assert.Single(installed.Modules.Values).AssetId);
        return installed;
    }

    private StationDraft NewDraft(string name)
    {
        var draft = new StationDraft("0.9.0.5") { Name = name };
        draft.Place(AssetId, Pose.identity, Vector3.one, null);
        return draft;
    }
}
