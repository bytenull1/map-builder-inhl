using System;
using System.IO;

namespace MapBuilder.Api;

/// <summary>A station to add to each campaign on its next load, identified by pack ID and station key.</summary>
public sealed class CampaignStationSpec
{
    public CampaignStationSpec(string packId, string stationKey, string prefabId, string name,
        Guid? airlock = null, float? worldX = null, float? worldZ = null, float yaw = 0f,
        float radius = StationPack.DefaultRadius, int seed = 0)
    {
        PackId = StationPack.Identifier(packId ?? throw new ArgumentNullException(nameof(packId)), nameof(packId));
        StationKey = StationPack.Identifier(stationKey ?? throw new ArgumentNullException(nameof(stationKey)), nameof(stationKey));
        PrefabId = StationPack.Identifier(prefabId ?? throw new ArgumentNullException(nameof(prefabId)), nameof(prefabId));
        if (name == null || !CampaignPlacement.ValidName(name))
            throw new InvalidDataException(CampaignPlacement.NameRule);
        if (airlock == Guid.Empty) throw new InvalidDataException("Choose a nonempty airlock GUID or automatic selection.");
        if (worldX.HasValue != worldZ.HasValue ||
            (worldX.HasValue && (!float.IsFinite(worldX.Value) || !float.IsFinite(worldZ.GetValueOrDefault()))))
            throw new InvalidDataException("Provide both finite world X and Z coordinates or use automatic placement.");
        if (!float.IsFinite(yaw) || !float.IsFinite(radius) || radius <= 0f)
            throw new InvalidDataException("Choose a finite yaw and a positive, finite radius.");

        Name = name;
        Airlock = airlock;
        WorldX = worldX;
        WorldZ = worldZ;
        Yaw = yaw;
        Radius = radius;
        Seed = seed;
    }

    public string PackId { get; }
    public string StationKey { get; }
    public string PrefabId { get; }
    public string Name { get; }
    public Guid? Airlock { get; }
    public float? WorldX { get; }
    public float? WorldZ { get; }
    public float Yaw { get; }
    public float Radius { get; }
    public int Seed { get; }
}

/// <summary>The final saved identity and pose of a newly placed station.</summary>
public sealed class CampaignStationPlacement
{
    internal CampaignStationPlacement(string name, Guid prefabStationId, uint objectId, Guid airlock,
        float worldX, float worldY, float worldZ, float yaw, string? sourcePackId, string? stationKey)
    {
        Name = name;
        PrefabStationId = prefabStationId;
        ObjectId = objectId;
        Airlock = airlock;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        Yaw = yaw;
        SourcePackId = sourcePackId;
        StationKey = stationKey;
    }

    public string Name { get; }
    public Guid PrefabStationId { get; }
    public uint ObjectId { get; }
    public Guid Airlock { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public float Yaw { get; }
    public string? SourcePackId { get; }
    public string? StationKey { get; }
}
