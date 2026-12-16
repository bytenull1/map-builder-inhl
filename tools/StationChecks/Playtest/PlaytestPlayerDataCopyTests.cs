using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MapBuilder;
using Newtonsoft.Json;
using Space.Data;
using UnityEngine;
using Xunit;

namespace MapBuilder;

public sealed class PlaytestPlayerDataCopyTests
{
    [Fact]
    public void CopiesDefaults()
    {
        var source = new PlayerData("Pilot");

        PlayerData actual = PlaytestPlayerDataCopy.Copy(source);

        Assert.Equal(JsonConvert.SerializeObject(JsonRoundTrip(source)), JsonConvert.SerializeObject(actual));
        Assert.Equal(6000, Field<int>(actual.HealthSystemData, "sleep"));
        Assert.Equal(6000, actual.HealthSystemData.Sleep);
        Assert.Equal(2000, actual.HealthSystemData.Satiety);
        Assert.Equal(100, actual.EquipmentSystemData.Charge);
        Assert.Empty(actual.BuffSystemData.Buffs);
        Assert.Equal(0, actual.CashSystemData.Cash);
        Assert.Equal(Vector3.zero, actual.GameObjectData.Position);
        Assert.Equal(Quaternion.identity, actual.GameObjectData.Rotation);
    }

    [Fact]
    public void PreservesRawValues()
    {
        PlayerData source = Populated();

        PlayerData expected = JsonRoundTrip(source);
        PlayerData actual = PlaytestPlayerDataCopy.Copy(source);

        Assert.Equal(JsonConvert.SerializeObject(expected), JsonConvert.SerializeObject(actual));
        Assert.Equal(6000, Field<int>(actual.HealthSystemData, "sleep"));
        Assert.Equal(6000, actual.HealthSystemData.Sleep);
        Assert.Equal(-25, actual.HealthSystemData.Satiety);
        Assert.Equal(7000, actual.HealthSystemData.Caffeine);
        Assert.Equal(12345, actual.EquipmentSystemData.Charge);
        Assert.Equal(145, actual.HealthSystemData.currentHeartbeatRate);
        Assert.Equal(-3, actual.HealthSystemData.calmSpeedModifier);
        Assert.Equal(27, actual.HealthSystemData.insanity);
        Assert.True(actual.HealthSystemData.injured);
        Assert.True(actual.HealthSystemData.mentalDisorder);
        Assert.Equal(9876543210UL, actual.playerID);
        Assert.Equal("Copilot", actual.nickname);
        Assert.Equal(42u, actual.currentRoomID);
        Assert.Equal(7u, actual.currentEnvironmentID);
        Assert.Equal("Airlock-3", actual.lastAirlockObject);
        Assert.False(actual.native);
        Assert.Equal((byte)9, actual.footstepsID);
        Assert.Equal(3.25f, actual.gravity);
        Assert.Equal(101u, actual.EquipmentSystemData.suitID);
        Assert.Equal(102u, actual.EquipmentSystemData.beltID);
        Assert.Equal(103u, actual.EquipmentSystemData.backpackID);
        Assert.Equal(104u, actual.EquipmentSystemData.rightHandItemID);
        Assert.Equal(105u, actual.EquipmentSystemData.leftHandItemID);
        Assert.Equal(-4321, actual.CashSystemData.Cash);
        Assert.Equal(new byte[] { 7, 7, 2 }, actual.BuffSystemData.Buffs.Select(buff => buff.id).ToArray());
        Assert.Equal(new[] { 900u, 300u, uint.MaxValue },
            actual.BuffSystemData.Buffs.Select(buff => buff.time).ToArray());
        Assert.Equal(new byte[] { 0, 200, 3 },
            actual.BuffSystemData.Buffs.Select(buff => Field<byte>(buff, "strength")).ToArray());
        Assert.Equal(12.5f, actual.GameObjectData.Position.x);
        Assert.Equal(-3.25f, actual.GameObjectData.Position.y);
        Assert.Equal(7.75f, actual.GameObjectData.Position.z);
        Assert.Equal(0.1f, actual.GameObjectData.Rotation.x);
        Assert.Equal(-0.2f, actual.GameObjectData.Rotation.y);
        Assert.Equal(0.3f, actual.GameObjectData.Rotation.z);
        Assert.Equal(0.9f, actual.GameObjectData.Rotation.w);
    }

    [Fact]
    public void PreservesNullSubrecords()
    {
        var source = new PlayerData("Legacy");
        SetField(source, "nickname", null);
        SetField(source, "lastAirlockObject", null);
        SetField(source, "equipmentSystemData", null);
        SetField(source, "healthSystemData", null);
        SetField(source, "buffSystemData", null);
        SetField(source, "cashSystemData", null);
        SetField(source, "gameObjectData", null);

        PlayerData actual = PlaytestPlayerDataCopy.Copy(source);

        Assert.Equal(JsonConvert.SerializeObject(JsonRoundTrip(source)), JsonConvert.SerializeObject(actual));
        Assert.Null(actual.nickname);
        Assert.Null(actual.lastAirlockObject);
        Assert.Null(actual.EquipmentSystemData);
        Assert.Null(actual.HealthSystemData);
        Assert.Null(actual.BuffSystemData);
        Assert.Null(actual.CashSystemData);
        Assert.Null(actual.GameObjectData);
    }

    [Fact]
    public void PreservesLegacyBuffs()
    {
        var source = new PlayerData("Legacy");
        SetField(source.BuffSystemData, "buffs", null);

        PlayerData actual = PlaytestPlayerDataCopy.Copy(source);

        Assert.Equal(JsonConvert.SerializeObject(JsonRoundTrip(source)), JsonConvert.SerializeObject(actual));
        Assert.Null(Field<List<BuffData>?>(actual.BuffSystemData, "buffs"));

        var withNullEntry = new PlayerData("Legacy");
        SetField(withNullEntry.BuffSystemData, "buffs", new List<BuffData> { null!, new() { id = 3, time = 4 } });
        PlayerData copiedEntry = PlaytestPlayerDataCopy.Copy(withNullEntry);
        Assert.Equal(JsonConvert.SerializeObject(JsonRoundTrip(withNullEntry)),
            JsonConvert.SerializeObject(copiedEntry));
        Assert.Null(copiedEntry.BuffSystemData.Buffs[0]);
        Assert.Equal((byte)3, copiedEntry.BuffSystemData.Buffs[1].id);

        PlayerData legacy = JsonConvert.DeserializeObject<PlayerData>(
            "{\"PlayerID\":9,\"Nickname\":null,\"LastAirclok\":null}")!;
        PlayerData copiedLegacy = PlaytestPlayerDataCopy.Copy(legacy);
        Assert.Equal(JsonConvert.SerializeObject(JsonRoundTrip(legacy)), JsonConvert.SerializeObject(copiedLegacy));
        Assert.Null(copiedLegacy.nickname);
        Assert.Null(copiedLegacy.lastAirlockObject);
        Assert.Equal(6000, Field<int>(copiedLegacy.HealthSystemData, "sleep"));
    }

    [Fact]
    public void IsolatesCampaignData()
    {
        var shipCash = new CashSystemData { Cash = 654321 };
        PlayerData source = Populated();
        source.ShareCash(shipCash);
        string campaignState = JsonConvert.SerializeObject(source);
        string shipState = JsonConvert.SerializeObject(shipCash);

        PlayerData copy = PlaytestPlayerDataCopy.Copy(source);

        Assert.NotSame(source, copy);
        Assert.NotSame(source.EquipmentSystemData, copy.EquipmentSystemData);
        Assert.NotSame(source.HealthSystemData, copy.HealthSystemData);
        Assert.NotSame(source.BuffSystemData, copy.BuffSystemData);
        Assert.NotSame(source.CashSystemData, copy.CashSystemData);
        Assert.NotSame(source.GameObjectData, copy.GameObjectData);
        Assert.NotSame(shipCash, copy.CashSystemData);
        Assert.NotSame(Field<List<BuffData>>(source.BuffSystemData, "buffs"),
            Field<List<BuffData>>(copy.BuffSystemData, "buffs"));
        Assert.NotSame(source.BuffSystemData.Buffs[0], copy.BuffSystemData.Buffs[0]);
        Assert.NotSame(source.BuffSystemData.Buffs[1], copy.BuffSystemData.Buffs[1]);
        Assert.NotSame(source.BuffSystemData.Buffs[2], copy.BuffSystemData.Buffs[2]);

        copy.playerID = 1;
        copy.nickname = "Mutated";
        copy.EquipmentSystemData.suitID = 999;
        SetField(copy.EquipmentSystemData, "charge", 1);
        copy.HealthSystemData.currentHeartbeatRate = 1;
        SetField(copy.HealthSystemData, "sleep", 1);
        copy.BuffSystemData.Buffs[0].id = 99;
        copy.BuffSystemData.Buffs[0].time = 1;
        SetField(copy.BuffSystemData.Buffs[0], "strength", (byte)2);
        copy.BuffSystemData.ApplyBuff(77, ticks: 5);
        copy.CashSystemData.Cash = 1;
        copy.GameObjectData.Position = Vector3.one;
        copy.GameObjectData.Rotation = Quaternion.identity;

        Assert.Equal(campaignState, JsonConvert.SerializeObject(source));
        Assert.Equal(shipState, JsonConvert.SerializeObject(shipCash));
        Assert.Equal(654321, shipCash.Cash);
        Assert.Equal(654321, source.CashSystemData.Cash);
        Assert.Equal(3, source.BuffSystemData.BuffsCount);
        Assert.NotEqual(campaignState, JsonConvert.SerializeObject(copy));
    }

    private static PlayerData Populated()
    {
        var source = new PlayerData("Copilot")
        {
            playerID = 9876543210UL,
            currentRoomID = 42,
            currentEnvironmentID = 7,
            lastAirlockObject = "Airlock-3",
            native = false,
            footstepsID = 9,
            gravity = 3.25f
        };
        source.EquipmentSystemData.suitID = 101;
        source.EquipmentSystemData.beltID = 102;
        source.EquipmentSystemData.backpackID = 103;
        source.EquipmentSystemData.rightHandItemID = 104;
        source.EquipmentSystemData.leftHandItemID = 105;
        SetField(source.EquipmentSystemData, "charge", 12345);
        source.HealthSystemData.currentHeartbeatRate = 145;
        source.HealthSystemData.calmSpeedModifier = -3;
        source.HealthSystemData.insanity = 27;
        source.HealthSystemData.injured = true;
        source.HealthSystemData.mentalDisorder = true;
        SetField(source.HealthSystemData, "satiety", -25);
        SetField(source.HealthSystemData, "sleep", 6000);
        SetField(source.HealthSystemData, "caffeine", 7000);
        var first = new BuffData { id = 7, time = 900 };
        SetField(first, "strength", (byte)0);
        var second = new BuffData { id = 7, time = 300 };
        SetField(second, "strength", (byte)200);
        var third = new BuffData { id = 2, time = uint.MaxValue };
        SetField(third, "strength", (byte)3);
        SetField(source.BuffSystemData, "buffs", new List<BuffData> { first, second, third });
        source.CashSystemData.Cash = -4321;
        source.GameObjectData.Position = new Vector3(12.5f, -3.25f, 7.75f);
        source.GameObjectData.Rotation = new Quaternion(0.1f, -0.2f, 0.3f, 0.9f);
        return source;
    }

    private static PlayerData JsonRoundTrip(PlayerData source) =>
        JsonConvert.DeserializeObject<PlayerData>(JsonConvert.SerializeObject(source))!;

    private static T Field<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            throw new InvalidOperationException($"Missing field {target.GetType().Name}.{name}.");
        return (T)field.GetValue(target)!;
    }

    private static void SetField(object target, string name, object? value)
    {
        FieldInfo field = target.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            throw new InvalidOperationException($"Missing field {target.GetType().Name}.{name}.");
        field.SetValue(target, value);
    }
}
