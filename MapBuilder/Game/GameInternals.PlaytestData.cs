using System.Collections.Generic;
using Space.Data;

namespace MapBuilder;

internal static class PlaytestPlayerDataCopy
{
    internal static PlayerData Copy(PlayerData source)
    {
        var copy = new PlayerData(source.nickname)
        {
            playerID = source.playerID,
            nickname = source.nickname,
            currentRoomID = source.currentRoomID,
            currentEnvironmentID = source.currentEnvironmentID,
            lastAirlockObject = source.lastAirlockObject,
            native = source.native,
            footstepsID = source.footstepsID,
            gravity = source.gravity
        };
        copy.equipmentSystemData = source.equipmentSystemData is { } equipment ? CopyEquipment(equipment) : null;
        copy.healthSystemData = source.healthSystemData is { } health ? CopyHealth(health) : null;
        copy.buffSystemData = source.buffSystemData is { } system ? CopyBuffs(system) : null;
        copy.cashSystemData = source.cashSystemData is { } cash ? CopyCash(cash) : null;
        copy.gameObjectData = source.gameObjectData is { } gameObject ? CopyGameObject(gameObject) : null;
        return copy;
    }

    private static EquipmentSystemData CopyEquipment(EquipmentSystemData source)
    {
        var copy = new EquipmentSystemData
        {
            suitID = source.suitID,
            beltID = source.beltID,
            backpackID = source.backpackID,
            rightHandItemID = source.rightHandItemID,
            leftHandItemID = source.leftHandItemID
        };
        copy.charge = source.charge;
        return copy;
    }

    private static HealthSystemData CopyHealth(HealthSystemData source)
    {
        var copy = new HealthSystemData
        {
            currentHeartbeatRate = source.currentHeartbeatRate,
            calmSpeedModifier = source.calmSpeedModifier,
            insanity = source.insanity,
            injured = source.injured,
            mentalDisorder = source.mentalDisorder
        };
        copy.satiety = source.satiety;
        copy.sleep = source.sleep;
        copy.caffeine = source.caffeine;
        return copy;
    }

    private static BuffSystemData CopyBuffs(BuffSystemData source)
    {
        var copy = new BuffSystemData();
        if (source.buffs == null)
        {
            copy.buffs = null;
            return copy;
        }
        var entries = new List<BuffData>(source.buffs.Count);
        foreach (BuffData? entry in source.buffs)
            entries.Add(entry == null ? null! : CopyBuff(entry)); // Legacy JSON can contain null entries.
        copy.buffs = entries;
        return copy;
    }

    private static BuffData CopyBuff(BuffData source)
    {
        var copy = new BuffData
        {
            id = source.id,
            time = source.time
        };
        copy.strength = source.strength;
        return copy;
    }

    private static CashSystemData CopyCash(CashSystemData source) => new() { Cash = source.Cash };

    private static GameObjectData CopyGameObject(GameObjectData source) => new()
    {
        Position = source.Position,
        Rotation = source.Rotation
    };
}
