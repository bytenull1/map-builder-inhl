using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;


internal sealed class AssetBrowserPanel(IReadOnlyList<StockAsset> catalog, AssetThumbnails thumbnails,
    Func<string, bool> isUnavailable, AssetLibraryHistory history)
{
    private static readonly (string Label, StockCategory[] Categories)[] AssetGroups =
    [
        ("Structure", [StockCategory.Floor, StockCategory.Wall, StockCategory.Ceiling, StockCategory.Trim]),
        ("Ships", [StockCategory.Ships]),
        ("Openings", [StockCategory.Window, StockCategory.Doorway, StockCategory.Dock]),
        ("Rooms", [StockCategory.Room]),
        ("Furniture", [StockCategory.Furniture]),
        ("Storage", [StockCategory.Storage]),
        ("Lighting", [StockCategory.Lighting]),
        ("Props", [StockCategory.Prop])
    ];

    private const float CardEdge = 92f;
    private const float CardFunctionHeight = 13f;
    private const int AllFilter = -1;
    private static readonly int CustomFilter = AssetGroups.Length;
    private static readonly int PersonalFilter = CustomFilter + 1;
    private static readonly int PackagedFilter = PersonalFilter + 1;
    private static readonly int FavoritesFilter = PackagedFilter + 1;
    private static readonly int RecentFilter = FavoritesFilter + 1;
    private int catalogFilter = AllFilter;
    private int[] matchingAssets = [];
    private GUIContent[]? cardTooltips;
    private bool catalogMatchesDirty = true;

    private string search = "";
    private Vector2 catalogScroll;

    internal float CardSize => CardEdge + CardFunctionHeight;
    internal int[] MatchingAssets => matchingAssets;

    internal readonly record struct Controls(Action<string> Heading, DrawPanelTextField TextField,
        Action<GUIContent, Action, GUIStyle, bool> StyledButton, Action<int> Select, Action? Import);

    internal readonly record struct Styles(GUIStyle Footer, GUIStyle ButtonLabel, GUIStyle Button,
        GUIStyle ActiveButton, GUIStyle Label, GUIStyle Function, GUIStyle Card, GUIStyle ActiveCard);

    internal void Draw(float width, float height, int selectedIndex, Controls gui, Styles styles)
    {
        StockAsset selected = catalog[selectedIndex];
        bool showPreview = width >= 710f;
        float previewWidth = showPreview ? Mathf.Clamp(width * 0.20f, 165f, 240f) : 0f;
        float gridWidth = Mathf.Max(80f, width - previewWidth - (showPreview ? 28f : 16f));
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.Width(gridWidth));
        GUILayout.BeginHorizontal();
        gui.Heading("Asset library");
        string query = gui.TextField("Catalog", search, GUILayout.MinWidth(48f), GUILayout.MaxWidth(275f), GUILayout.ExpandWidth(true));
        if (query != search)
        {
            search = query;
            ResetCatalogMatches();
        }
        if (search.Length == 0 && GUI.GetNameOfFocusedControl() != "MapBuilder.Catalog" && Event.current.type == EventType.Repaint)
        {
            Rect rect = GUILayoutUtility.GetLastRect();
            rect.x += 5f;
            GUI.Label(rect, "Search assets", styles.Footer);
        }
        GUILayout.FlexibleSpace();
        bool favorite = history.IsFavorite(selected.Id);
        gui.StyledButton(new GUIContent(favorite ? "★" : "☆",
            favorite ? $"Remove {selected.Name} from Favorites" : $"Add {selected.Name} to Favorites"),
            () =>
            {
                history.ToggleFavorite(selected.Id);
                if (catalogFilter == FavoritesFilter) ResetCatalogMatches();
            }, favorite ? styles.ActiveButton : styles.Button, true);
        if (gui.Import is { } import)
            gui.StyledButton(new GUIContent(gridWidth < 480f ? "Import" : "Import Blockbench", "Import a Blockbench model"),
                import, styles.Button, true);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        float available = gridWidth;
        for (int index = AllFilter; index <= RecentFilter; index++)
        {
            int group = index;
            string title = index < 0 ? "All" : index == CustomFilter ? "Custom" :
                index == PersonalFilter ? "My Models" : index == PackagedFilter ? "Prefab Models" :
                index == FavoritesFilter ? "Favorites" : index == RecentFilter ? "Recent" : AssetGroups[index].Label;
            var content = new GUIContent(title);
            GUIStyle style = catalogFilter == index ? styles.ActiveButton : styles.Button;
            float buttonWidth = style.CalcSize(content).x + style.margin.horizontal;
            if (buttonWidth > available && available < gridWidth)
            {
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                available = gridWidth;
            }
            available -= buttonWidth;
            gui.StyledButton(content, () =>
            {
                catalogFilter = group;
                ResetCatalogMatches();
            }, style, true);
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        DrawAssetGrid(gridWidth, height, selectedIndex, gui, styles);
        GUILayout.EndVertical();

        if (showPreview)
        {
            GUILayout.Space(8f);
            GUILayout.BeginVertical(GUILayout.Width(previewWidth));
            Rect previewRect = GUILayoutUtility.GetRect(previewWidth, Mathf.Max(1f, height - 45f), GUILayout.Width(previewWidth));
            if (Event.current.type == EventType.Repaint)
            {
                Workspace.FillRect(previewRect, Workspace.BarColor);
                DrawAssetPreview(previewRect, selected, styles.Label);
            }
            GUILayout.Label(Describe(selected), styles.Label, GUILayout.Width(previewWidth), GUILayout.Height(31f));
            GUILayout.EndVertical();
        }
        GUILayout.EndHorizontal();
    }

    private void ResetCatalogMatches()
    {
        catalogMatchesDirty = true;
        catalogScroll = Vector2.zero;
    }

    internal void RefreshImports()
    {
        cardTooltips = null;
        ResetCatalogMatches();
    }

    internal void ShowCustomAssets()
    {
        catalogFilter = CustomFilter;
        search = "";
        ResetCatalogMatches();
    }

    internal void RecordRecent(string id)
    {
        if (history.RecordRecent(id) && catalogFilter == RecentFilter) ResetCatalogMatches();
    }

    private void RebuildCatalogMatches()
    {
        var matches = new List<int>(catalog.Count);
        string rawQuery = search.Trim();
        string query = rawQuery.Replace('_', ' ');
        bool Matches(StockAsset asset) => !asset.HiddenInBrowser && !asset.ArchivedPackageModel &&
            (asset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             asset.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             asset.Source.Contains(rawQuery, StringComparison.OrdinalIgnoreCase));
        if (catalogFilter == RecentFilter)
        {
            foreach (string id in history.Recent)
            {
                for (int index = 0; index < catalog.Count; index++)
                {
                    StockAsset asset = catalog[index];
                    if (asset.Id != id) continue;
                    if (Matches(asset)) matches.Add(index);
                    break;
                }
            }
        }
        else
        {
            for (int group = 0; group < AssetGroups.Length; group++)
            {
                if (catalogFilter >= 0 && catalogFilter < AssetGroups.Length && catalogFilter != group) continue;
                foreach (StockCategory category in AssetGroups[group].Categories)
                {
                    var section = new List<int>();
                    for (int index = 0; index < catalog.Count; index++)
                    {
                        StockAsset asset = catalog[index];
                        if (asset.Category != category || !VisibleInFilter(asset)) continue;
                        if (Matches(asset)) section.Add(index);
                    }
                    matches.AddRange(category == StockCategory.Prop
                        ? section.OrderBy(index => catalog[index].PropSection) : section);
                }
            }
        }
        matchingAssets = matches.ToArray();
        catalogMatchesDirty = false;
    }

    private bool VisibleInFilter(StockAsset asset)
    {
        if (catalogFilter == FavoritesFilter) return history.IsFavorite(asset.Id);
        if (catalogFilter == CustomFilter) return asset.ImportedSource != null;
        if (catalogFilter == PersonalFilter) return asset.ImportedSource != null && !asset.FromPrefabPackage;
        if (catalogFilter == PackagedFilter) return asset.FromPrefabPackage;
        return true;
    }

    private void DrawAssetGrid(float width, float height, int selectedIndex, Controls gui, Styles styles)
    {
        if (catalogMatchesDirty && Event.current.type == EventType.Layout)
            RebuildCatalogMatches();

        const float gutter = 6f;
        float usable = width - 18f;
        int columns = Mathf.Max(1, Mathf.FloorToInt((usable + gutter) / (CardEdge + gutter)));
        float size = Mathf.Min(CardEdge, usable);
        float rowHeight = size + 18f + CardFunctionHeight;
        catalogScroll = GUILayout.BeginScrollView(catalogScroll);
        if (matchingAssets.Length == 0)
        {
            string empty = search.Length > 0 ? "No matching assets." : catalogFilter == FavoritesFilter
                ? "Select an asset and click ☆ to add it." : catalogFilter == RecentFilter
                ? "Select an asset to add it to Recent." : "No matching assets.";
            GUILayout.Label(empty, styles.Footer);
        }
        (StockCategory, PropSection)? groupCategory = null;
        Rect row = default;
        int column = 0;
        foreach (int index in matchingAssets)
        {
            StockAsset asset = catalog[index];
            var category = (asset.Category, asset.PropSection);
            if (catalogFilter != RecentFilter && category != groupCategory)
            {
                groupCategory = category;
                gui.Heading(CategoryName(asset));
                column = 0;
            }
            if (column == 0) row = GUILayoutUtility.GetRect(usable, rowHeight + gutter);
            if (Event.current.type != EventType.Layout &&
                (row.yMax < catalogScroll.y - rowHeight || row.y > catalogScroll.y + height))
            {
                column = (column + 1) % columns;
                continue;
            }
            DrawAssetCard(new Rect(row.x + column * (size + gutter), row.y, size, rowHeight), asset, index,
                selectedIndex, gui, styles);
            column = (column + 1) % columns;
        }
        GUILayout.EndScrollView();
    }

    private static string CategoryName(StockAsset asset) => asset.Category switch
    {
        StockCategory.Floor => "Floors and stairs",
        StockCategory.Wall => "Walls",
        StockCategory.Ceiling => "Ceilings",
        StockCategory.Trim => "Trim and railings",
        StockCategory.Window => "Windows",
        StockCategory.Doorway => "Doors and passages",
        StockCategory.Dock => "Docking",
        StockCategory.Room => "Elevators and rooms",
        StockCategory.Prop => asset.PropSection switch
        {
            PropSection.Equipment => "Equipment",
            PropSection.Plants => "Plants",
            PropSection.Robots => "Robots",
            PropSection.PostersAndDecals => "Posters and decals",
            PropSection.LooseItems => "Loose items",
            PropSection.Decorations => "Decorations",
            PropSection.ExteriorScenery => "Exterior scenery",
            _ => "Props"
        },
        _ => asset.Category.ToString()
    };

    private static string Describe(StockAsset asset)
    {
        string origin = asset.FromPrefabPackage ? " · Prefab ZIP" : asset.ImportedSource != null ? " · My Models" : "";
        return $"{asset.Name} · {StockCatalog.FunctionLabel(asset)}{origin}";
    }

    private void DrawAssetCard(Rect rect, StockAsset asset, int index, int selectedIndex, Controls gui, Styles styles)
    {
        if (cardTooltips == null || cardTooltips.Length != catalog.Count)
        {
            cardTooltips = new GUIContent[catalog.Count];
            for (int i = 0; i < catalog.Count; i++) cardTooltips[i] = new GUIContent("", Describe(catalog[i]));
        }
        bool selected = selectedIndex == index;
        if (GUI.Button(rect, cardTooltips[index], selected ? styles.ActiveCard : styles.Card))
        {
            GUI.FocusControl(null);
            gui.Select(index);
        }
        if (Event.current.type != EventType.Repaint) return;
        float footerHeight = CardFunctionHeight;
        Rect previewRect = new(rect.x + 3f, rect.y + 3f, rect.width - 6f, rect.height - 36f - footerHeight);
        DrawAssetPreview(previewRect, asset, styles.Label);
        if (selected) Workspace.FillRect(new Rect(rect.x, rect.y, rect.width, 2f), Workspace.AccentColor);
        if (history.IsFavorite(asset.Id))
            GUI.Label(new Rect(rect.xMax - 20f, rect.y + 2f, 18f, 16f), "★", styles.Footer);
        GUI.Label(new Rect(rect.x + 3f, rect.yMax - 33f - footerHeight, rect.width - 6f, 32f),
            asset.Name, styles.Label);
        GUI.Label(new Rect(rect.x + 3f, rect.yMax - 15f, rect.width - 6f, 14f),
            StockCatalog.FunctionLabel(asset), styles.Function);
    }

    private void DrawAssetPreview(Rect rect, StockAsset asset, GUIStyle label)
    {
        RenderTexture? texture = thumbnails.GetThumbnail(asset.Id);
        if (texture != null)
        {
            Workspace.FillRect(rect, AssetThumbnails.PreviewColor);
            GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, false);
        }
        else GUI.Label(rect, isUnavailable(asset.Id) ? "Unavailable" : "Rendering…", label);
    }
}
