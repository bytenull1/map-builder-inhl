using System;
using System.Collections.Generic;
using BepInEx.Logging;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using Object = UnityEngine.Object;

using static MapBuilder.EditorFields;

namespace MapBuilder;


internal sealed partial class PrefabLibraryPanel(StationLibrary library, ManualLogSource log,
    PrefabLibraryPanel.ActivateDraft activate, Action opened, Action closed, Action<string> setStatus,
    Action<string>? onSaved = null, Action<Guid?>? modelsChanged = null,
    Func<Dictionary<Guid, List<string>>>? modelUsage = null,
    Func<Guid, string?>? prefabUsage = null) : IDisposable
{
    private sealed record LoadedPhoto(string Path, string Caption, Texture2D Texture);

    private static readonly Color WellColor = new Color32(21, 21, 21, 255);
    private static readonly Color BorderColor = new Color32(58, 58, 58, 255);

    internal enum Dialog
    {
        None, Open, Description, SaveAs, Import, Export, Confirm, EntryPoint, Samples, Campaign, CampaignStations, Compare,
        BlockbenchImport, Help, Package, InstallZip, Models, Online
    }
    internal Dialog Current { get; private set; }
    private StationLibrary.PrefabEntry[] prefabEntries = [];
    private StationLibrary.PrefabEntry? selectedEntry;
    private StationLibrary.PrefabEntry? lastClickedEntry;
    private float lastClickTime;
    private string selectedTitle = "";
    private string selectedStats = "";
    private string selectedMetadata = "";
    private string selectedDescription = "";
    private readonly List<LoadedPhoto> selectedPhotos = [];
    private int selectedPhotoIndex;
    private Vector2 prefabScroll;
    private Vector2 descriptionScroll;
    private Vector2 descriptionFullScroll;
    private Vector2 photoStripScroll;
    private Vector2 helpScroll;
    private string saveName = "";
    private string sharingPath = "";
    private string importName = "";
    private string confirmation = "";
    private string confirmationButton = "";
    private string confirmationDetail = "";
    private Action? confirmed;
    private readonly string[] entryPosition = new string[3];
    private readonly string[] entryRotation = new string[3];
    internal delegate void ActivateDraft(StationDraft draft, string? path, bool fromRecovery = false, bool fromTemplate = false,
        StationLibrary.PrefabEntry? source = null, Action? beforeActivate = null);

    internal readonly record struct View(WorkspacePanelControls Controls, GUIStyle WrappedLabel, GUIStyle RichWrappedLabel,
        GUIStyle PrefabTitle, GUIStyle MutedLabel, GUIStyle MutedCentered, GUIStyle ListButton, GUIStyle ActiveListButton,
        GUIStyle WellBox, Action<Rect> BeginPanel, Action<float> DrawCampaign, Action DrawCampaignStations,
        Action DrawStockComparison, Action DrawBlockbenchImport);

    internal void NewDraft() => ConfirmDiscard(() => activate(library.NewDraft(), null), "create a new station");

    internal void OpenLibrary() => Run("Open library", () =>
    {
        prefabEntries = library.OpenEntries();
        ClearSelection();
        prefabScroll = Vector2.zero;
        Show(Dialog.Open);
        if (prefabEntries.Length > 0) SelectEntry(prefabEntries[0]);
    });

    internal void OpenSamples()
    {
        prefabScroll = Vector2.zero;
        Show(Dialog.Samples);
    }

    private void RequestSample(string name) => Run("Open sample", () =>
    {
        StationDraft loaded = library.ReadSample(name);
        ConfirmDiscard(() => Run("Open sample", () => activate(loaded, null, fromTemplate: true)),
            "open this sample");
    });

    internal void ShowEntryCoordinates()
    {
        Fill(entryPosition, library.Draft.EntryPoint.position);
        Fill(entryRotation, library.Draft.EntryPoint.rotation.eulerAngles);
        Show(Dialog.EntryPoint);
    }

    internal void Draw(string status, View view)
    {
        float width = Mathf.Min(Current switch
        {
            Dialog.Open => 1160f,
            Dialog.Description => 920f,
            Dialog.Package or Dialog.InstallZip or Dialog.Models or Dialog.Online => 780f,
            Dialog.Help => 610f,
            Dialog.Campaign => 850f,
            Dialog.Import or Dialog.Export or Dialog.BlockbenchImport => 690f,
            _ => 460f
        }, Screen.width - 40f);
        float height = Mathf.Min(Current switch
        {
            Dialog.Open => 840f,
            Dialog.Description => 760f,
            Dialog.Package or Dialog.Models or Dialog.Online => 620f,
            Dialog.Help => 540f,
            Dialog.Samples => 380f,
            Dialog.Campaign => 690f,
            Dialog.CampaignStations => 380f,
            Dialog.Compare => 400f,
            _ => 245f
        }, Screen.height - 40f);
        Workspace.FillRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.035f, 0.06f, 0.70f));
        view.BeginPanel(new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height));
        switch (Current)
        {
            case Dialog.Open:
                DrawOpenPrefab(width - 16f, height - 10f, view);
                break;
            case Dialog.Description:
                DrawFullDescription(view);
                break;
            case Dialog.Samples:
                view.Controls.Heading("Station samples");
                prefabScroll = GUILayout.BeginScrollView(prefabScroll);
                foreach (string name in StationLibrary.SampleNames())
                    view.Controls.Button(name, () => RequestSample(name));
                GUILayout.EndScrollView();
                break;
            case Dialog.Campaign:
                view.DrawCampaign(height);
                break;
            case Dialog.CampaignStations:
                view.DrawCampaignStations();
                break;
            case Dialog.Compare:
                view.DrawStockComparison();
                break;
            case Dialog.BlockbenchImport:
                view.DrawBlockbenchImport();
                break;
            case Dialog.Package:
            case Dialog.InstallZip:
            case Dialog.Models:
            case Dialog.Online:
                DrawPackageDialog(view);
                break;
            case Dialog.SaveAs:
                view.Controls.Heading("Save As");
                GUILayout.Label("Station name");
                saveName = view.Controls.TextField("StationName", saveName);
                view.Controls.Button("Save", () => Run("Save prefab", () =>
                {
                    string name = saveName.Trim();
                    RequestSave(library.PathForName(name), name);
                }));
                break;
            case Dialog.Import:
                view.Controls.Heading("Import Prefab");
                GUILayout.Label("Full path to the .station.json file");
                sharingPath = view.Controls.TextField("ImportPath", sharingPath);
                GUILayout.Label("Save as in library (blank keeps the original name, no .station.json)");
                importName = view.Controls.TextField("ImportName", importName);
                view.Controls.Button("Import and open", RequestImportPrefab);
                break;
            case Dialog.Export:
                view.Controls.Heading("Export Prefab");
                GUILayout.Label(library.Dirty ? "The export includes your unsaved edits. The draft stays unsaved." :
                    "The export copies the current draft.", view.WrappedLabel);
                GUILayout.Label("Full destination path ending in .station.json");
                sharingPath = view.Controls.TextField("ExportPath", sharingPath);
                view.Controls.Button("Export current draft", RequestExportPrefab);
                break;
            case Dialog.Confirm:
                view.Controls.Heading(confirmation);
                if (confirmationDetail.Length > 0)
                    GUILayout.Label(confirmationDetail, view.WrappedLabel);
                view.Controls.Button(confirmationButton, () =>
                {
                    Action? action = confirmed;
                    Close();
                    action?.Invoke();
                });
                break;
            case Dialog.EntryPoint:
                view.Controls.Heading("Test entry point");
                DrawVector(view.Controls.TextField, "Position", entryPosition);
                DrawVector(view.Controls.TextField, "Rotation", entryRotation);
                view.Controls.Button("Apply entry point", () =>
                {
                    if (!TryVector(entryPosition, out Vector3 position) || !TryVector(entryRotation, out Vector3 angles))
                    {
                        setStatus("Enter finite XYZ positions and Euler angles.");
                        return;
                    }
                    library.Draft.SetEntryPoint(new Pose(position, Quaternion.Euler(angles)));
                    Close();
                });
                break;
            case Dialog.Help:
                DrawHelp(view);
                break;
        }
        if (status.Length > 0)
        {
            Color previous = GUI.contentColor;
            GUI.contentColor = ViewportGuides.MissingColor;
            GUILayout.Label(status, view.WrappedLabel);
            GUI.contentColor = previous;
        }
        if (Current == Dialog.Description)
        {
            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            view.Controls.Button("Back to Open Prefab", () => Show(Dialog.Open), true, GUILayout.Width(156f));
            GUILayout.FlexibleSpace();
            view.Controls.Button("Close", Close, true, GUILayout.Width(90f));
            GUILayout.EndHorizontal();
        }
        else if (Current != Dialog.Open)
        {
            view.Controls.Button(Current == Dialog.Help ? "Close" : "Cancel", Close);
        }
        GUILayout.EndArea();
    }

    private void DrawOpenPrefab(float contentWidth, float contentHeight, View view)
    {
        view.Controls.Heading("Open Prefab");
        float leftWidth = Mathf.Clamp(contentWidth * 0.24f, 210f, 270f);
        float photoHeight = Mathf.Clamp(contentHeight * 0.42f, 180f, 340f);

        GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

        // Left column: station list (avoid nested BeginArea inside BeginPanel).
        GUILayout.BeginVertical(GUILayout.Width(leftWidth), GUILayout.ExpandHeight(true));
        GUILayout.Label("Stations", view.MutedLabel);
        GUILayout.BeginVertical(view.WellBox, GUILayout.Width(leftWidth), GUILayout.ExpandHeight(true));
        if (prefabEntries.Length == 0)
        {
            GUILayout.FlexibleSpace();
            GUILayout.Label("The prefab library is empty.", view.MutedCentered);
            GUILayout.FlexibleSpace();
        }
        else
        {
            prefabScroll = GUILayout.BeginScrollView(prefabScroll, GUILayout.ExpandHeight(true));
            foreach (StationLibrary.PrefabEntry entry in prefabEntries)
            {
                bool active = entry == selectedEntry;
                GUIStyle style = active ? view.ActiveListButton : view.ListButton;
                view.Controls.StyledButton(new GUIContent(entry.Label), () =>
                {
                    float now = Time.realtimeSinceStartup;
                    if (entry == lastClickedEntry && now - lastClickTime <= 0.35f)
                    {
                        lastClickedEntry = null;
                        RequestLibraryOpen(entry);
                        return;
                    }
                    lastClickedEntry = entry;
                    lastClickTime = now;
                    SelectEntry(entry);
                }, style, true);
            }
            GUILayout.EndScrollView();
        }
        GUILayout.EndVertical();
        GUILayout.EndVertical();

        GUILayout.Space(12f);

        // Right column: title/stats, large photo viewer on top, formatted description below.
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (selectedEntry == null)
        {
            GUILayout.FlexibleSpace();
            GUILayout.Label("Select a station on the left to view its preview and description.", view.MutedCentered);
            GUILayout.FlexibleSpace();
        }
        else
        {
            GUILayout.Label(selectedTitle, view.PrefabTitle);
            if (selectedMetadata.Length > 0) GUILayout.Label(selectedMetadata, view.MutedLabel);
            if (selectedStats.Length > 0) GUILayout.Label(selectedStats, view.MutedLabel);
            GUILayout.Space(6f);

            // Photo gallery frame.
            Rect photoRect = GUILayoutUtility.GetRect(160f, photoHeight, GUILayout.ExpandWidth(true), GUILayout.Height(photoHeight));
            DrawFramedWell(photoRect);
            if (selectedPhotos.Count > 0)
            {
                LoadedPhoto currentPhoto = selectedPhotos[selectedPhotoIndex];
                if (Event.current.type == EventType.Repaint)
                {
                    Rect inner = new(photoRect.x + 4f, photoRect.y + 4f, photoRect.width - 8f, photoRect.height - 8f);
                    GUI.DrawTexture(inner, currentPhoto.Texture, ScaleMode.ScaleToFit, true);
                }
            }
            else if (Event.current.type == EventType.Repaint)
            {
                GUI.Label(photoRect, "No preview photos\nClick Photo in the editor or add .png/.jpg files in Prefabs/<Station Name>/Photos/.",
                    view.MutedCentered);
            }

            if (selectedPhotos.Count > 0)
            {
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                view.Controls.Button("<", () => StepPhoto(-1), selectedPhotos.Count > 1, GUILayout.Width(32f));
                string caption = $"{selectedPhotos[selectedPhotoIndex].Caption}  ({selectedPhotoIndex + 1} / {selectedPhotos.Count})";
                GUILayout.Label(caption, view.MutedCentered, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
                view.Controls.Button(">", () => StepPhoto(1), selectedPhotos.Count > 1, GUILayout.Width(32f));
                if (selectedEntry?.WritablePath != null)
                {
                    GUILayout.Space(6f);
                    view.Controls.Button("Delete", DeleteCurrentPhoto, true, GUILayout.Width(64f));
                }
                GUILayout.EndHorizontal();

                if (selectedPhotos.Count > 1)
                {
                    DrawPhotoStrip();
                }
            }

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Description", view.MutedLabel, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
            view.Controls.Button("Full description", ShowFullDescription, true, GUILayout.Width(124f));
            GUILayout.EndHorizontal();
            GUILayout.BeginVertical(view.WellBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            descriptionScroll = GUILayout.BeginScrollView(descriptionScroll, false, true, GUILayout.ExpandHeight(true));
            GUILayout.Label(selectedDescription, view.RichWrappedLabel);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
        GUILayout.EndVertical();

        GUILayout.EndHorizontal();

        GUILayout.Space(8f);
        GUILayout.BeginHorizontal();
        if (File.Exists(library.RecoveryPath))
            view.Controls.Button("Recover last unsaved draft", () => RequestOpen(library.RecoveryPath, true));
        view.Controls.Button("Install ZIP", ShowZipInstall);
        view.Controls.Button("Browse Online", ShowOnline);
        view.Controls.Button("Prefab Models", ShowPackageModels);
        GUILayout.FlexibleSpace();
        if (selectedEntry?.WritablePath != null)
            view.Controls.Button("Delete prefab", RequestDeleteSelectedPrefab);
        else if (selectedEntry?.PackageId is { } id)
            view.Controls.Button("Uninstall", () => Confirm($"Uninstall {selectedTitle}?", "Uninstall", () =>
                Run("Uninstall prefab", () =>
                {
                    string label = selectedTitle;
                    library.UninstallPackage(id);
                    log.LogInfo($"Uninstalled prefab '{label}'.");
                    OpenLibrary();
                }),
                "The installed ZIP is moved to RemovedPrefabs. Placed campaign stations keep their saved prefab snapshots."));
        else if (selectedEntry != null)
            GUILayout.Label("Read-only", view.MutedLabel, GUILayout.Width(76f));
        view.Controls.Button("Open", () =>
        {
            if (selectedEntry != null) RequestLibraryOpen(selectedEntry);
        }, selectedEntry != null, GUILayout.Width(100f));
        view.Controls.Button("Cancel", Close, true, GUILayout.Width(90f));
        GUILayout.EndHorizontal();
    }

    private void DrawFullDescription(View view)
    {
        view.Controls.Heading("Prefab description");
        if (selectedEntry == null)
        {
            GUILayout.FlexibleSpace();
            GUILayout.Label("Select a station in Open Prefab to view its description.", view.MutedCentered);
            GUILayout.FlexibleSpace();
        }
        else
        {
            GUILayout.Label(selectedTitle, view.PrefabTitle);
            if (selectedMetadata.Length > 0) GUILayout.Label(selectedMetadata, view.MutedLabel);
            if (selectedStats.Length > 0) GUILayout.Label(selectedStats, view.MutedLabel);
            GUILayout.Space(8f);
            GUILayout.BeginVertical(view.WellBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            descriptionFullScroll = GUILayout.BeginScrollView(descriptionFullScroll, false, true, GUILayout.ExpandHeight(true));
            GUILayout.Label(selectedDescription, view.RichWrappedLabel);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }

    private void ShowFullDescription()
    {
        descriptionFullScroll = Vector2.zero;
        Show(Dialog.Description);
    }

    private void DrawPhotoStrip()
    {
        const float thumbWidth = 76f;
        const float thumbHeight = 44f;
        photoStripScroll = GUILayout.BeginScrollView(photoStripScroll, false, false,
            GUILayout.Height(thumbHeight + 16f), GUILayout.ExpandWidth(true));
        GUILayout.BeginHorizontal();
        for (int i = 0; i < selectedPhotos.Count; i++)
        {
            int index = i;
            Rect rect = GUILayoutUtility.GetRect(thumbWidth, thumbHeight, GUILayout.Width(thumbWidth), GUILayout.Height(thumbHeight));
            if (Event.current.type == EventType.Repaint)
            {
                Color frame = i == selectedPhotoIndex ? Workspace.AccentColor : BorderColor;
                Workspace.FillRect(rect, frame);
                Workspace.FillRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), WellColor);
                GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f),
                    selectedPhotos[i].Texture, ScaleMode.ScaleToFit, true);
            }
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                selectedPhotoIndex = index;
            }
            GUILayout.Space(4f);
        }
        GUILayout.EndHorizontal();
        GUILayout.EndScrollView();
    }

    private static void DrawFramedWell(Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        Workspace.FillRect(rect, BorderColor);
        Workspace.FillRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), WellColor);
    }

    private void StepPhoto(int delta)
    {
        if (selectedPhotos.Count <= 1) return;
        selectedPhotoIndex = (selectedPhotoIndex + delta + selectedPhotos.Count) % selectedPhotos.Count;
    }

    private void DrawHelp(View view)
    {
        view.Controls.Heading("Building a station");
        helpScroll = GUILayout.BeginScrollView(helpScroll);
        GUILayout.Label("1. Choose Floor block in the asset library. Drag with Grid selected to paint tiles.", view.WrappedLabel);
        GUILayout.Label("2. Press B and drag between opposite tile centers. New pieces go into that room.", view.WrappedLabel);
        GUILayout.Label("3. Add walls and ceilings. Turn off Roofs in the viewport toolbar to see inside.", view.WrappedLabel);
        GUILayout.Label("4. Use Interior door at the seam between rooms. Select Link nearby rooms in its Inspector.", view.WrappedLabel);
        GUILayout.Label("5. Press P and click a floor inside a room. Select Playtest and walk up to a gate to open it.", view.WrappedLabel);
        GUILayout.Label("Turn on Guides in the viewport toolbar to show room bounds, doorway links, and the spawn arrow.", view.WrappedLabel);
        view.Controls.Heading("Placement");
        foreach (string description in WorkspaceToolbar.ModeHelp) GUILayout.Label(description, view.WrappedLabel);
        GUILayout.Label("Ceilings are raised from Floor Y to the room's top, or by 3.125 m on the stock kit.", view.WrappedLabel);
        GUILayout.Label("Place a Docking airlock at the station edge. Use Test dock approach to board in the sandbox.", view.WrappedLabel);
        view.Controls.Heading("Viewport shortcuts");
        GUILayout.Label("Hold right mouse to look. WASD flies, Q/E moves vertically, Shift boosts (3x), and Ctrl slows (0.25x).", view.WrappedLabel);
        GUILayout.Label("Middle-drag pans and mouse wheel dollies (Shift fast, Ctrl slow).", view.WrappedLabel);
        GUILayout.Label("Alt-left-drag orbits the selection or visible draft. Shift+Space maximizes the viewport or restores the panels.", view.WrappedLabel);
        GUILayout.Label("1 Select   2 Move   3 Rotate tool   4 Place   B Draw room   P Entry");
        GUILayout.Label("Ctrl-click adds or removes a piece. Drag a box to select pieces, or Ctrl-drag to add to the selection.", view.WrappedLabel);
        GUILayout.Label("Use Hide piece or Lock picking in the Inspector. Reset objects in the Inspector clears both settings.", view.WrappedLabel);
        GUILayout.Label("Numpad + / − or PgUp / PgDn raises or lowers Floor Y by one slab.", view.WrappedLabel);
        GUILayout.Label("Drag Size in the Inspector to resize an eligible piece. Release to keep the edit, or press Esc to cancel.", view.WrappedLabel);
        GUILayout.Label("R / Shift+R Turn   G Angle step   M Snap mode   F Focus selection   Delete Remove   Esc Cancel");
        GUILayout.Label("Ctrl+Z Undo   Ctrl+Y / Ctrl+Shift+Z Redo   Ctrl+D Duplicate");
        GUILayout.EndScrollView();
    }
    internal void Show(Dialog dialog)
    {
        opened();
        Current = dialog;
    }

    internal void Close()
    {
        CancelOnline();
        Current = Dialog.None;
        confirmed = null;
        confirmationDetail = "";
        ClearSelection();
        closed();
    }

    public void Dispose()
    {
        CancelOnline();
        ClearSelection();
    }

    internal void ShowSaveAs()
    {
        saveName = library.Draft.Name;
        Show(Dialog.SaveAs);
    }

    internal void ShowImportPrefab()
    {
        sharingPath = importName = "";
        Show(Dialog.Import);
    }

    internal void ShowExportPrefab()
    {
        sharingPath = library.DefaultExportPath();
        Show(Dialog.Export);
    }

    private void RequestImportPrefab() => Run("Import prefab", () =>
    {
        StationLibrary.PrefabImport import = library.PrepareImport(sharingPath, importName.Trim());
        ConfirmDiscard(() => Run("Import prefab", () =>
            activate(import.Draft, import.Destination, beforeActivate: import.Write)), "import this prefab");
    });

    private void RequestExportPrefab() => Run("Export prefab", () =>
    {
        string path = library.ExportDraft(sharingPath);
        Close();
        setStatus($"Exported {Path.GetFileName(path)}.");
    });

    internal void Confirm(string question, string button, Action action, string? detail = null)
    {
        Show(Dialog.Confirm);
        confirmation = question;
        confirmationButton = button;
        confirmationDetail = detail ?? "";
        confirmed = action;
    }

    private void ConfirmDiscard(Action change, string verb)
    {
        if (library.Dirty) Confirm($"Discard unsaved edits and {verb}?", "Discard edits", change);
        else change();
    }

    private void RequestOpen(string path, bool fromRecovery = false) => Run("Open prefab", () =>
    {
        StationDraft loaded = library.Read(path);
        ConfirmDiscard(() => Run("Open prefab", () => activate(loaded, fromRecovery ? null : path, fromRecovery: fromRecovery)),
            fromRecovery ? "recover the snapshot" : "open this prefab");
    });

    internal void RequestLibraryOpen(StationLibrary.PrefabEntry entry)
    {
        if (entry.WritablePath is { } path)
        {
            RequestOpen(path);
            return;
        }
        Run("Open prefab", () =>
        {
            StationDraft loaded = entry.Read();
            ConfirmDiscard(() => Run("Open prefab", () => activate(loaded, null, source: entry)),
                "open this prefab");
        });
    }

    private void RequestDeleteSelectedPrefab()
    {
        if (selectedEntry is not { WritablePath: not null } entry) return;
        string label = selectedTitle;
        bool blocked = false;
        Guid? prefabId = null;
        Run("Check prefab references", () =>
        {
            prefabId = library.PrefabId(entry);
            if (prefabId is { } id && prefabUsage?.Invoke(id) is { Length: > 0 } usage)
            {
                blocked = true;
                log.LogWarning($"Kept prefab '{label}' because the active campaign still uses it: {usage}");
                setStatus(usage);
            }
        });
        if (blocked) return;
        Confirm($"Delete {label} and its library files?", "Delete prefab", () =>
            Run("Delete prefab", () =>
            {
                library.DeleteLocalPrefab(entry);
                prefabScroll = Vector2.zero;
                OpenLibrary();
                log.LogInfo($"Deleted prefab '{label}' and its library files.");
                setStatus($"Deleted prefab {label}.");
            }),
            "Removes the station file, description fallback, photos, and matching recovery snapshot. Custom models stay available until archived from Prefab Models.");
    }

    private void SelectEntry(StationLibrary.PrefabEntry entry)
    {
        if (entry == selectedEntry) return;
        ClearSelection();
        selectedEntry = entry;
        selectedTitle = entry.Label;
        selectedStats = "";
        selectedMetadata = "";
        selectedDescription = "";
        descriptionScroll = Vector2.zero;
        descriptionFullScroll = Vector2.zero;
        photoStripScroll = Vector2.zero;
        LoadPhotos(entry.SourcePath);
        Run("Read prefab summary", () =>
        {
            StationDraft draft = entry.Read();
            selectedTitle = string.IsNullOrWhiteSpace(draft.Name) ? entry.Label : draft.Name;
            selectedMetadata = PrefabSummary.BuildMetadata(draft, entry.SourcePath);
            selectedStats = PrefabSummary.BuildStats(draft);
            selectedDescription = PrefabSummary.FormatDescription(PrefabSummary.ReadDescription(draft, entry.SourcePath));
        });
    }

    private void LoadPhotos(string? sourcePath)
    {
        foreach (PrefabSummary.PhotoItem item in PrefabSummary.FindPhotos(sourcePath))
        {
            Texture2D? texture = null;
            try
            {
                byte[] bytes = PrefabPhoto.Read(item.Path);
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                if (!texture.LoadImage(bytes, markNonReadable: true))
                    throw new InvalidDataException("Could not decode the preview image.");
                selectedPhotos.Add(new LoadedPhoto(item.Path, item.Caption, texture));
                texture = null;
            }
            catch (Exception error)
            {
                log.LogWarning($"Could not load prefab preview '{item.Path}': {error.Message}");
            }
            finally
            {
                if (texture != null) Object.Destroy(texture);
            }
        }
    }

    private void DeleteCurrentPhoto()
    {
        if (selectedEntry?.WritablePath == null || selectedPhotos.Count == 0) return;
        int index = Mathf.Clamp(selectedPhotoIndex, 0, selectedPhotos.Count - 1);
        LoadedPhoto photo = selectedPhotos[index];
        Run("Delete photo", () =>
        {
            if (File.Exists(photo.Path)) File.Delete(photo.Path);
            if (photo.Texture != null) Object.Destroy(photo.Texture);
            selectedPhotos.RemoveAt(index);
            selectedPhotoIndex = selectedPhotos.Count == 0 ? 0 : Mathf.Min(index, selectedPhotos.Count - 1);
            setStatus($"Deleted photo {Path.GetFileName(photo.Path)}.");
        });
    }

    private void ClearSelection()
    {
        foreach (LoadedPhoto photo in selectedPhotos)
        {
            if (photo.Texture != null) Object.Destroy(photo.Texture);
        }
        selectedPhotos.Clear();
        selectedPhotoIndex = 0;
        selectedEntry = null;
        lastClickedEntry = null;
        lastClickTime = 0f;
        selectedTitle = "";
        selectedStats = "";
        selectedMetadata = "";
        selectedDescription = "";
        descriptionScroll = Vector2.zero;
        descriptionFullScroll = Vector2.zero;
    }

    internal void RequestSave(string path, string name)
    {
        bool exists = File.Exists(path);
        void Save() => Run("Save prefab", () =>
        {
            library.Save(path, name, exists);
            onSaved?.Invoke(path);
            Close();
            setStatus($"Saved {Path.GetFileName(path)}.");
        });
        StringComparison comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (exists && !string.Equals(path, library.CurrentPath, comparison))
            Confirm($"Overwrite {Path.GetFileName(path)}?", "Overwrite prefab", Save);
        else Save();
    }

    internal void Run(string operation, Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidDataException or JsonReaderException)
        {
            setStatus($"{operation} failed. {error.Message}");
        }
        catch (Exception error)
        {
            log.LogWarning($"{operation} failed: {error}");
            setStatus($"{operation} failed. {error.Message}");
        }
    }
}
