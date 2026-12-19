using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;


internal sealed class AssetBrowserPanel(IReadOnlyList<StockAsset> catalog, AssetThumbnails thumbnails,
    Func<string, bool> isUnavailable, AssetLibraryHistory history)
{
    private enum Filter
    {
        All, Structure, Ships, Openings, Rooms, Furniture, Storage, Lighting, Props, Custom, Personal, Packaged, Favorites, Recent
    }

    private static readonly (Filter Filter, string Label, StockCategory[]? Categories)[] Filters =
    [
        (Filter.All, "All", null),
        (Filter.Structure, "Structure", [StockCategory.Floor, StockCategory.Wall, StockCategory.Ceiling, StockCategory.Trim]),
        (Filter.Ships, "Ships", [StockCategory.Ships]),
        (Filter.Openings, "Openings", [StockCategory.Window, StockCategory.Doorway, StockCategory.Dock]),
        (Filter.Rooms, "Rooms", [StockCategory.Room]),
        (Filter.Furniture, "Furniture", [StockCategory.Furniture]),
        (Filter.Storage, "Storage", [StockCategory.Storage]),
        (Filter.Lighting, "Lighting", [StockCategory.Lighting]),
        (Filter.Props, "Props", [StockCategory.Prop]),
        (Filter.Custom, "Custom", null),
        (Filter.Personal, "My Models", null),
        (Filter.Packaged, "Prefab Models", null),
        (Filter.Favorites, "Favorites", null),
        (Filter.Recent, "Recent", null)
    ];

    private const float CardEdge = 92f;
    private const float CardFunctionHeight = 13f;
    private Filter catalogFilter = Filter.All;
    private int[] matchingAssets = [];
    private GUIContent[]? cardTooltips;
    private bool catalogMatchesDirty = true;

    private string search = "";
    private Vector2 catalogScroll;

    internal float CardSize => CardEdge + CardFunctionHeight;
    internal int[] MatchingAssets => matchingAssets;

    internal readonly record struct Controls(Action<string> Heading, DrawPanelTextField TextField,
        Action<GUIContent, Action, GUIStyle, bool> StyledButton, Action<int> Select, Action? Import, Action<Action> QueueButton);

    internal readonly record struct Styles(GUIStyle Footer, GUIStyle ButtonLabel, GUIStyle Button,
        GUIStyle ActiveButton, GUIStyle Label, GUIStyle Function, GUIStyle Card, GUIStyle ActiveCard);

    private (Filter Filter, GUIContent Content, Action Select)[]? filterButtons;

    private (Filter, GUIContent, Action) CreateFilterButton(Filter filter, string label) =>
        (filter, new GUIContent(label), () =>
        {
            catalogFilter = filter;
            ResetCatalogMatches();
        });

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
                if (catalogFilter == Filter.Favorites) ResetCatalogMatches();
            }, favorite ? styles.ActiveButton : styles.Button, true);
        if (gui.Import is { } import)
            gui.StyledButton(new GUIContent(gridWidth < 480f ? "Import" : "Import Blockbench", "Import a Blockbench model"),
                import, styles.Button, true);
        GUILayout.EndHorizontal();

        // Reserve one layout entry per row. Button hit testing still runs on every GUI event.
        float rowWidth = gridWidth - styles.Button.margin.horizontal;
        Rect row = GUILayoutUtility.GetRect(rowWidth, styles.Button.fixedHeight, styles.Button);
        float available = gridWidth;
        filterButtons ??= Filters.Select(item => CreateFilterButton(item.Filter, item.Label)).ToArray();
        foreach (var (filter, content, select) in filterButtons)
        {
            GUIStyle style = catalogFilter == filter ? styles.ActiveButton : styles.Button;
            float buttonWidth = style.CalcSize(content).x + style.margin.horizontal;
            if (buttonWidth > available && available < gridWidth)
            {
                row = GUILayoutUtility.GetRect(rowWidth, style.fixedHeight, style);
                available = gridWidth;
            }
            var rect = new Rect(row.x + gridWidth - available, row.y, buttonWidth - style.margin.horizontal, row.height);
            if (GUI.Button(rect, content, style)) gui.QueueButton(select);
            available -= buttonWidth;
        }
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
        catalogFilter = Filter.Custom;
        search = "";
        ResetCatalogMatches();
    }

    internal void RecordRecent(string id)
    {
        if (history.RecordRecent(id) && catalogFilter == Filter.Recent) ResetCatalogMatches();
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
        if (catalogFilter == Filter.Recent)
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
            bool filterByCategory = Array.Find(Filters, option => option.Filter == catalogFilter).Categories != null;
            foreach (var (filter, _, categories) in Filters)
            {
                if (categories == null || (filterByCategory && catalogFilter != filter)) continue;
                foreach (StockCategory category in categories)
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

    private bool VisibleInFilter(StockAsset asset) => catalogFilter switch
    {
        Filter.Favorites => history.IsFavorite(asset.Id),
        Filter.Custom => asset.ImportedSource != null,
        Filter.Personal => asset.ImportedSource != null && !asset.FromPrefabPackage,
        Filter.Packaged => asset.FromPrefabPackage,
        _ => true
    };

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
            string empty = catalogFilter switch
            {
                Filter.Favorites when search.Length == 0 => "Select an asset and click ☆ to add it.",
                Filter.Recent when search.Length == 0 => "Select an asset to add it to Recent.",
                _ => "No matching assets."
            };
            GUILayout.Label(empty, styles.Footer);
        }
        (StockCategory, PropSection)? groupCategory = null;
        Rect row = default;
        int column = 0;
        foreach (int index in matchingAssets)
        {
            StockAsset asset = catalog[index];
            var category = (asset.Category, asset.PropSection);
            if (catalogFilter != Filter.Recent && category != groupCategory)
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
