using System.IO;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private string blockbenchPath = "";
    private string blockbenchName = "";
    private bool blockbenchGrabbable;

    private void DrawCatalog() =>
        assetBrowser.Draw(panelLayout.MainWidth, panelLayout.CatalogHeight, assetIndex,
            new(gui.Heading, gui.TextField, (content, edit, style, enabled) => gui.StyledButton(content, edit, style, enabled),
                index => gui.Queue(() => ShowAsset(index, recordRecent: true)), blockbenchAssets == null ? null : OpenBlockbenchImport, gui.QueueButton),
            new(styles.FooterStyle, styles.ButtonLabelStyle, styles.ButtonStyle, styles.ActiveButtonStyle, styles.AssetLabelStyle, styles.AssetFunctionStyle, styles.AssetCardStyle, styles.ActiveAssetCardStyle));

    private void OpenBlockbenchImport()
    {
        blockbenchPath = blockbenchName = "";
        blockbenchGrabbable = false;
        prefabPanel.Show(PrefabLibraryPanel.Dialog.BlockbenchImport);
    }

    private void DrawBlockbenchImport()
    {
        gui.Heading("Import Blockbench model");
        GUILayout.Label("Full path to a .bbmodel file with embedded textures", styles.WrappedLabelStyle);
        blockbenchPath = gui.TextField("BlockbenchPath", blockbenchPath);
        GUILayout.Label("Asset name (optional)");
        blockbenchName = gui.TextField("BlockbenchName", blockbenchName);
        GUILayout.BeginHorizontal();
        gui.StyledButton(new GUIContent("Static"), () => blockbenchGrabbable = false,
            blockbenchGrabbable ? styles.ButtonStyle : styles.ActiveButtonStyle, true);
        gui.StyledButton(new GUIContent("Grabbable"), () => blockbenchGrabbable = true,
            blockbenchGrabbable ? styles.ActiveButtonStyle : styles.ButtonStyle, true);
        GUILayout.EndHorizontal();
        gui.Button("Import model", () => prefabPanel.Run("Import Blockbench model", () =>
        {
            StockAsset asset = ImportBlockbench(blockbenchPath, blockbenchName, blockbenchGrabbable);
            prefabPanel.Close();
            status = $"Imported {asset.Name}. Click in the viewport to place it.";
        }));
    }

    internal StockAsset ImportBlockbench(string path, string name, bool grabbable = false)
    {
        if (blockbenchAssets == null) throw new InvalidDataException("The custom asset library is unavailable.");
        StockAsset asset = blockbenchAssets.Import(path, name, grabbable);
        assetBrowser.ShowCustomAssets();
        ShowAsset(catalog.Count - 1, recordRecent: true);
        return asset;
    }
}
