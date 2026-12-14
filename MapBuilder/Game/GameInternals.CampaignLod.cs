using System;
using System.Reflection;
using UnityEngine;

using static MapBuilder.CampaignGameBindings;

namespace MapBuilder;

internal static class CampaignLodBindings
{
    internal readonly record struct LodPalette(
        Material? WallsOutside,
        Material? Airlock,
        Material? Piles,
        Material? SolarPanel,
        Material? Barrels);

    internal static LodPalette ReadLodMaterials(GameManager game, SpaceStation? fallback)
    {
        Material? wallsOutside = null;
        Material? airlock = null;
        Material? piles = null;
        Material? solarPanel = null;
        Material? barrels = null;
        Material? untextured = null;
        FieldInfo lodField = CampaignField(typeof(SpaceObject), "LODParent");

        void Scan(SpaceStation? station)
        {
            if (station == null || station is CampaignStation) return;
            if (lodField.GetValue(station) is not GameObject lod || lod == null) return;
            foreach (MeshRenderer renderer in lod.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material? mat = renderer.sharedMaterial;
                if (mat == null) continue;
                if (string.Equals(mat.name, "WallsOutsideLOD", StringComparison.OrdinalIgnoreCase))
                {
                    if (wallsOutside == null) wallsOutside = mat;
                }
                else if (string.Equals(mat.name, "AirlockLOD", StringComparison.OrdinalIgnoreCase))
                {
                    if (airlock == null) airlock = mat;
                }
                else if (string.Equals(mat.name, "PilesLOD", StringComparison.OrdinalIgnoreCase))
                {
                    if (piles == null) piles = mat;
                }
                else if (string.Equals(mat.name, "SolarPanelLOD", StringComparison.OrdinalIgnoreCase))
                {
                    if (solarPanel == null) solarPanel = mat;
                }
                else if (string.Equals(mat.name, "BarrelsLOD", StringComparison.OrdinalIgnoreCase))
                {
                    if (barrels == null) barrels = mat;
                }
                else if (untextured == null && mat.mainTexture == null)
                {
                    untextured = mat;
                }
            }
        }

        if (game != null && game.WorldObjects != null)
        {
            foreach (Transform item in game.WorldObjects)
            {
                if (item.TryGetComponent(out SpaceStation station)) Scan(station);
            }
        }
        Scan(fallback);
        if (wallsOutside == null) wallsOutside = untextured;
        return new LodPalette(
            wallsOutside,
            airlock != null ? airlock : wallsOutside,
            piles != null ? piles : wallsOutside,
            solarPanel != null ? solarPanel : wallsOutside,
            barrels != null ? barrels : wallsOutside);
    }

}
