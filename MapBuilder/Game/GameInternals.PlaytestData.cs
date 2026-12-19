using System.Collections.Generic;
using Space.Data;

namespace MapBuilder;

internal static class PlaytestPlayerDataCopy
{
    internal static PlayerData Copy(PlayerData source) => new(source.nickname)
    {
        playerID = source.playerID,
        currentRoomID = source.currentRoomID,
        currentEnvironmentID = source.currentEnvironmentID,
        lastAirlockObject = source.lastAirlockObject,
        native = source.native,
        footstepsID = source.footstepsID,
        gravity = source.gravity,
        equipmentSystemData = source.equipmentSystemData is { } equipment ? CopyEquipment(equipment) : null,
        healthSystemData = source.healthSystemData is { } health ? CopyHealth(health) : null,
        buffSystemData = source.buffSystemData is { } system ? CopyBuffs(system) : null,
        cashSystemData = source.cashSystemData is { } cash ? CopyCash(cash) : null,
        gameObjectData = source.gameObjectData is { } gameObject ? CopyGameObject(gameObject) : null
    };

    private static EquipmentSystemData CopyEquipment(EquipmentSystemData source) => new()
    {
        suitID = source.suitID,
        beltID = source.beltID,
        backpackID = source.backpackID,
        rightHandItemID = source.rightHandItemID,
        leftHandItemID = source.leftHandItemID,
        charge = source.charge
    };

    private static HealthSystemData CopyHealth(HealthSystemData source) => new()
    {
        currentHeartbeatRate = source.currentHeartbeatRate,
        calmSpeedModifier = source.calmSpeedModifier,
        insanity = source.insanity,
        injured = source.injured,
        mentalDisorder = source.mentalDisorder,
        satiety = source.satiety,
        sleep = source.sleep,
        caffeine = source.caffeine
    };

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

    private static BuffData CopyBuff(BuffData source) => new()
    {
        id = source.id,
        time = source.time,
        strength = source.strength
    };

    private static CashSystemData CopyCash(CashSystemData source) => new() { Cash = source.Cash };

    private static GameObjectData CopyGameObject(GameObjectData source) => new()
    {
        Position = source.Position,
        Rotation = source.Rotation
    };
}
