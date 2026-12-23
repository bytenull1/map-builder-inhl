using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed partial class PrefabLibraryPanel
{
    private static readonly Version PluginVersion = new(MapBuilderPlugin.PluginVersion);
    private string[] packageModels = [];
    private bool packageHasMissingModels;
    private (Guid Id, string Label, string Uses, bool Unused, bool Archived)[] managedModels = [];
    private Vector2 packageScroll;
    private string onlineSearch = "";
    private CancellationTokenSource? onlineCancellation;
    private CancellationTokenSource? screenshotCancellation;
    private Task<OnlinePrefabCatalog.Entry[]>? catalogRequest;
    private Task<byte[]>? packageRequest;
    private Task<byte[]>? screenshotRequest;
    private OnlinePrefabCatalog.Entry[] onlineEntries = [];
    private OnlinePrefabCatalog.Entry? onlineSelected;
    private Texture2D? onlineScreenshot;

    internal void ShowPackage() => Run("Prepare prefab ZIP", () =>
    {
        Guid[] ids = PrefabPackages.ModelIds(library.Draft).ToArray();
        packageModels = ids.Select(id => library.Packages.ModelLabel(id)).ToArray();
        packageHasMissingModels = ids.Any(id => library.Packages.FindModel(id) == null);
        packageScroll = Vector2.zero;
        sharingPath = library.DefaultPackagePath();
        Show(Dialog.Package);
    });

    private void ShowZipInstall()
    {
        sharingPath = "";
        Show(Dialog.InstallZip);
    }

    private void ShowPackageModels()
    {
        packageScroll = Vector2.zero;
        Show(Dialog.Models);
        RefreshPackageModels();
    }

    private void RefreshPackageModels()
    {
        Dictionary<Guid, List<string>>? usage = null;
        if (modelUsage != null) Run("Check model references", () => usage = modelUsage());
        Run("Read prefab models", () =>
        {
            Guid[] personal = library.Packages.PersonalModels();
            managedModels = library.Packages.ManagedModels().Except(personal).Concat(personal).Select(id =>
            {
                List<string>? uses = null;
                usage?.TryGetValue(id, out uses);
                bool own = personal.Contains(id);
                return (id, $"{library.Packages.ModelLabel(id)} [{(own ? "My Models" : "Prefab ZIP")}]",
                    usage == null ? "Usage unavailable" : uses == null ? "Unused" : string.Join(", ", uses),
                    !own && usage != null && uses == null, false);
            }).Concat(library.Packages.ArchivedModels().Select(id =>
                (id, library.Packages.ModelLabel(id, archived: true), "Archived", false, true))).ToArray();
        });
    }

    private void DrawPackageDialog(View view)
    {
        switch (Current)
        {
            case Dialog.Package:
                view.Controls.Heading("Package Prefab");
                GUILayout.Label($"Models used by {library.Draft.Name}", view.WrappedLabel);
                packageScroll = GUILayout.BeginScrollView(packageScroll, GUILayout.ExpandHeight(true));
                foreach (string model in packageModels) GUILayout.Label(model, view.WrappedLabel);
                if (packageModels.Length == 0) GUILayout.Label("This prefab uses stock assets.", view.WrappedLabel);
                GUILayout.EndScrollView();
                GUILayout.Label("Full path for the new ZIP");
                sharingPath = view.Controls.TextField("PackageOutput", sharingPath);
                view.Controls.Button("Export ZIP", () => Run("Package prefab", () =>
                {
                    string path = sharingPath.Trim().Trim('"');
                    library.Packages.Export(path, library.Draft, library.DraftSourcePath);
                    Close();
                    setStatus($"Packaged {Path.GetFileName(path)}.");
                }), !packageHasMissingModels);
                break;
            case Dialog.InstallZip:
                view.Controls.Heading("Install Prefab ZIP");
                GUILayout.Label("Full path to a Map Builder prefab ZIP", view.WrappedLabel);
                sharingPath = view.Controls.TextField("PackageInput", sharingPath);
                view.Controls.Button("Install ZIP", () => Run("Install prefab ZIP", () =>
                {
                    string path = sharingPath.Trim().Trim('"');
                    if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Enter a full path ending in .zip.");
                    using var input = File.OpenRead(path);
                    InstallPackage(input);
                }));
                break;
            case Dialog.Models:
                DrawPackageModels(view);
                break;
            case Dialog.Online:
                DrawOnline(view);
                break;
        }
    }

    private void DrawPackageModels(View view)
    {
        view.Controls.Heading("Prefab Models");
        bool hasHistory = library.Draft.CanUndo || library.Draft.CanRedo;
        if (hasHistory) GUILayout.Label("Open a fresh draft before archiving models. Undo and redo may still need them.", view.WrappedLabel);
        packageScroll = GUILayout.BeginScrollView(packageScroll, GUILayout.ExpandHeight(true));
        foreach (var model in managedModels)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{model.Label} · {model.Uses}", view.WrappedLabel, GUILayout.ExpandWidth(true));
            if (model.Archived)
                view.Controls.Button("Restore", () => Run("Restore prefab model", () =>
                {
                    library.Packages.RestoreModel(model.Id);
                    modelsChanged?.Invoke(null);
                    RefreshPackageModels();
                }));
            else if (model.Unused)
                view.Controls.Button("Archive", () => Confirm($"Archive {model.Label}?", "Archive model", () =>
                {
                    ShowPackageModels();
                    Run("Archive prefab model", () =>
                    {
                        library.Packages.ArchiveModel(model.Id, () =>
                        {
                            if (library.Draft.CanUndo || library.Draft.CanRedo || modelUsage == null || modelUsage().ContainsKey(model.Id))
                                throw new InvalidDataException("The model may still be in use.");
                        });
                        modelsChanged?.Invoke(model.Id);
                        RefreshPackageModels();
                    });
                }), !hasHistory);
            GUILayout.EndHorizontal();
        }
        if (managedModels.Length == 0) GUILayout.Label("No models installed from prefab ZIPs.", view.WrappedLabel);
        GUILayout.EndScrollView();
        view.Controls.Button("Refresh usage", RefreshPackageModels);
    }

    private void InstallPackage(Stream stream, Guid? expected = null)
    {
        StationDraft installed = library.Packages.Install(stream, expected);
        CancelOnline();
        OpenLibrary();
        modelsChanged?.Invoke(null);
        setStatus($"Installed {installed.Name}. Open it from the prefab library.");
    }

    private void ShowOnline()
    {
        CancelOnline();
        onlineSearch = "";
        packageScroll = Vector2.zero;
        Show(Dialog.Online);
        onlineCancellation = new CancellationTokenSource();
        catalogRequest = OnlinePrefabCatalog.FetchAsync(onlineCancellation.Token);
    }

    private void DrawOnline(View view)
    {
        view.Controls.Heading("Browse Online Prefabs");
        if (catalogRequest != null)
        {
            GUILayout.Label("Loading catalog…", view.WrappedLabel);
            return;
        }
        onlineSearch = view.Controls.TextField("PrefabCatalogSearch", onlineSearch);
        GUILayout.BeginHorizontal();
        packageScroll = GUILayout.BeginScrollView(packageScroll, GUILayout.Width(260f), GUILayout.ExpandHeight(true));
        foreach (var entry in onlineEntries)
        {
            if (!entry.Name.Contains(onlineSearch, StringComparison.OrdinalIgnoreCase) &&
                !entry.Author.Contains(onlineSearch, StringComparison.OrdinalIgnoreCase)) continue;
            view.Controls.StyledButton(new GUIContent(entry.Name), () => SelectOnline(entry),
                entry == onlineSelected ? view.ActiveListButton : view.ListButton, packageRequest == null);
        }
        if (onlineEntries.Length == 0) GUILayout.Label("No listings available.", view.WrappedLabel);
        GUILayout.EndScrollView();
        if (onlineSelected is { } selected)
        {
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Label(selected.Name, view.PrefabTitle);
            GUILayout.Label($"{selected.Author} · {selected.Version} · Game {selected.GameBuild}", view.WrappedLabel);
            if (onlineScreenshot != null)
            {
                Rect image = GUILayoutUtility.GetRect(240f, 175f, GUILayout.ExpandWidth(true), GUILayout.Height(175f));
                if (Event.current.type == EventType.Repaint) GUI.DrawTexture(image, onlineScreenshot, ScaleMode.ScaleToFit);
            }
            GUILayout.Label(selected.Description, view.WrappedLabel);
            bool compatible = OnlinePrefabCatalog.IsCompatible(selected, PluginVersion);
            bool installed = library.Packages.IsInstalled(selected.StationId);
            string label = installed ? "Installed"
                : !compatible ? $"Requires Map Builder {selected.MinimumMapBuilder}"
                : packageRequest != null ? "Downloading…" : "Install";
            view.Controls.Button(label, () =>
            {
                if (onlineCancellation != null)
                    packageRequest = OnlinePrefabCatalog.FetchPackageAsync(selected, onlineCancellation.Token);
            }, compatible && !installed && packageRequest == null);
            GUILayout.EndVertical();
        }
        GUILayout.EndHorizontal();
        view.Controls.Button("Refresh catalog", ShowOnline, packageRequest == null);
        view.Controls.Button("Back to Open", () => { CancelOnline(); OpenLibrary(); });
    }

    private void SelectOnline(OnlinePrefabCatalog.Entry entry)
    {
        CancelScreenshot();
        if (onlineScreenshot != null) Object.Destroy(onlineScreenshot);
        onlineScreenshot = null;
        onlineSelected = entry;
        if (entry.Screenshot is { } image && onlineCancellation != null)
        {
            screenshotCancellation = CancellationTokenSource.CreateLinkedTokenSource(onlineCancellation.Token);
            screenshotRequest = OnlinePrefabCatalog.FetchScreenshotAsync(image, screenshotCancellation.Token);
        }
    }

    internal void UpdateOnline()
    {
        if (Current != Dialog.Online) return;
        if (catalogRequest is { IsCompleted: true } listing)
        {
            catalogRequest = null;
            Run("Load online catalog", () => onlineEntries = listing.GetAwaiter().GetResult());
        }
        if (screenshotRequest is { IsCompleted: true } shot)
        {
            screenshotRequest = null;
            Run("Load online preview", () =>
            {
                byte[] bytes = shot.GetAwaiter().GetResult();
                var image = new Texture2D(2, 2);
                try
                {
                    if (!image.LoadImage(bytes, markNonReadable: true)) throw new InvalidDataException("Could not decode the screenshot.");
                    onlineScreenshot = image;
                }
                finally
                {
                    if (onlineScreenshot != image) Object.Destroy(image);
                }
            });
        }
        if (packageRequest is { IsCompleted: true } download)
        {
            packageRequest = null;
            if (onlineSelected is not { } entry) return;
            Run("Install online prefab", () =>
            {
                using var stream = new MemoryStream(download.GetAwaiter().GetResult(), writable: false);
                InstallPackage(stream, entry.StationId);
            });
        }
    }

    private void CancelOnline()
    {
        onlineCancellation?.Cancel();
        onlineCancellation?.Dispose();
        onlineCancellation = null;
        Forget(catalogRequest);
        Forget(packageRequest);
        CancelScreenshot();
        catalogRequest = null;
        packageRequest = null;
        onlineEntries = [];
        onlineSelected = null;
        if (onlineScreenshot != null) Object.Destroy(onlineScreenshot);
        onlineScreenshot = null;
    }

    private void CancelScreenshot()
    {
        screenshotCancellation?.Cancel();
        screenshotCancellation?.Dispose();
        screenshotCancellation = null;
        Forget(screenshotRequest);
        screenshotRequest = null;
    }

    private static void Forget(Task? task) => task?.ContinueWith(
        failed => { _ = failed.Exception; }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
}
