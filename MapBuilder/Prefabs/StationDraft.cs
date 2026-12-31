using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal enum StationPlant { None, Pink, Lime, Green }
internal enum LockerSuit { None, Pilot, Eva }
internal enum ShipWallStyle { Default, Open, Doorway, Solid, Window, Exterior }

/// <summary>
/// A stock module instance with a stable ID, a station-local pose, and explicit room ownership.
/// </summary>
internal sealed record StationModule(Guid Id, string AssetId, Pose Pose, Vector3 Scale, Guid? RoomId, bool Shared,
    Guid? ControlsRoomId = null, Guid? ControlsDoorId = null, string? PinCode = null,
    StationPlant Plant = StationPlant.Pink, LockerSuit Suit = LockerSuit.None,
    IReadOnlyDictionary<string, ShipWallStyle>? ShipWalls = null, ModuleWire? Wire = null,
    bool? RobotLight = null)
{
    internal bool EffectiveRobotLight => RobotLight ?? StockCatalog.DefaultRobotLight(AssetId);

    internal ShipWallStyle ShipWall(string slot) =>
        ShipWalls != null && ShipWalls.TryGetValue(slot, out ShipWallStyle style) ? style : ShipWallStyle.Default;

    internal Pose TransformedPose(Vector3 pivot, Vector3 translation, Quaternion rotation) =>
        rotation.Equals(Quaternion.identity)
            ? new Pose(Pose.position + translation, Pose.rotation)
            : new Pose(pivot + rotation * (Pose.position - pivot) + translation, rotation * Pose.rotation);
}

/// <summary>
/// A named room with station-local detection bounds.
/// </summary>
internal sealed record StationRoom(Guid Id, string Name, Bounds Bounds, IReadOnlyList<Bounds>? DetectionBoxes = null, string? OriginalAmbience = null)
{
    internal bool Contains(Vector3 position)
    {
        if (DetectionBoxes == null) return Contains(Bounds, position);
        foreach (Bounds box in DetectionBoxes)
        {
            if (Contains(box, position)) return true;
        }
        return false;

        static bool Contains(Bounds bounds, Vector3 point)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            return point.x >= min.x && point.x <= max.x && point.y >= min.y && point.y <= max.y &&
                point.z >= min.z && point.z <= max.z;
        }
    }
}

/// <summary>
/// Connects two rooms through a shared frame. Back and front are the frame's local −Z and +Z sides.
/// </summary>
internal sealed record DoorwayLink(Guid DoorwayId, Guid BackRoomId, Guid FrontRoomId);
internal enum PlacementMode { Free, Grid, Surface, Connector }
internal readonly record struct StationGrid(PlacementMode Mode, float AngleStep, float Elevation)
{
    internal static StationGrid Default => new(PlacementMode.Grid, 90f, 0f);
}

/// <summary>
/// Editable station records and undo history shared by the editor, prefab files, and playtest.
/// The draft owns no scene objects. See docs/station-prefabs.md.
/// </summary>
internal sealed class StationDraft
{
    private readonly Dictionary<Guid, StationModule> modules;
    private readonly Dictionary<Guid, StationRoom> rooms;
    private readonly Dictionary<Guid, DoorwayLink> links;
    private sealed record Command(Action Apply, Action Revert, int Before, int After);
    private readonly Stack<Command> undo = [];
    private readonly Stack<Command> redo = [];

    internal Guid Id { get; }
    internal string Name { get; set; }
    internal string? Description { get; init; }
    internal string? Author { get; init; }
    internal string? UpdatedAt { get; set; }
    internal string SourceBuild { get; }
    internal StationGrid Grid { get; set; }
    internal Pose EntryPoint { get; private set; }
    internal IReadOnlyDictionary<Guid, StationModule> Modules => modules;
    internal IReadOnlyDictionary<Guid, StationRoom> Rooms => rooms;
    internal IReadOnlyDictionary<Guid, DoorwayLink> Links => links;
    /// <summary>
    /// Monotonic revision for refreshing the scene projection after an edit, undo, or redo.
    /// </summary>
    internal int Version { get; private set; }
    /// <summary>
    /// State used to detect unsaved changes. Undo or redo to the saved history entry restores its
    /// identity, and grid settings are compared separately.
    /// </summary>
    internal (int History, StationGrid Grid) State => (history, Grid);
    internal bool CanUndo => undo.Count > 0;
    internal bool CanRedo => redo.Count > 0;
    private int history;

    internal StationDraft(string sourceBuild)
        : this(Guid.NewGuid(), "Untitled station", sourceBuild, StationGrid.Default, Pose.identity, [], [], []) { }

    internal StationDraft(Guid id, string name, string sourceBuild, StationGrid grid, Pose entryPoint,
        Dictionary<Guid, StationRoom> rooms, Dictionary<Guid, StationModule> modules, Dictionary<Guid, DoorwayLink> links)
    {
        Id = id;
        Name = name;
        SourceBuild = sourceBuild;
        Grid = grid;
        EntryPoint = entryPoint;
        this.rooms = rooms;
        this.modules = modules;
        this.links = links;
    }

    internal StationDraft Clone() => new(Id, Name, SourceBuild, Grid, EntryPoint,
        new Dictionary<Guid, StationRoom>(rooms),
        new Dictionary<Guid, StationModule>(modules),
        new Dictionary<Guid, DoorwayLink>(links))
    {
        Description = Description,
        Author = Author,
        UpdatedAt = UpdatedAt
    };

    private void Edit(Action apply, Action revert)
    {
        apply();
        undo.Push(new Command(apply, revert, history, ++Version));
        history = Version;
        redo.Clear();
    }

    internal void Undo()
    {
        if (undo.Count == 0) return;
        Command command = undo.Pop();
        command.Revert();
        redo.Push(command);
        history = command.Before;
        Version++;
    }

    internal void Redo()
    {
        if (redo.Count == 0) return;
        Command command = redo.Pop();
        command.Apply();
        undo.Push(command);
        history = command.After;
        Version++;
    }

    internal void SetEntryPoint(Pose pose)
    {
        Pose before = EntryPoint;
        if (!before.Equals(pose)) Edit(() => EntryPoint = pose, () => EntryPoint = before);
    }

    internal StationRoom? UniqueRoomAt(Vector3 position)
    {
        StationRoom? match = null;
        foreach (StationRoom room in rooms.Values)
        {
            if (!room.Contains(position)) continue;
            if (match != null) return null;
            match = room;
        }
        return match;
    }

    internal StationModule Place(string assetId, Pose pose, Vector3 scale, Guid? roomId, bool shared = false)
    {
        var module = new StationModule(Guid.NewGuid(), assetId, pose, scale, shared ? null : roomId, shared);
        Add(module);
        return module;
    }

    internal void PlaceStroke(StationModule[] stroke)
    {
        if (stroke.Length == 0) return;
        Edit(() =>
        {
            foreach (StationModule module in stroke) modules.Add(module.Id, module);
        }, () =>
        {
            foreach (StationModule module in stroke) modules.Remove(module.Id);
        });
    }

    internal StationModule Duplicate(StationModule source) => DuplicateModules([source])[0];

    internal StationModule[] DuplicateModules(IReadOnlyList<StationModule> selection)
    {
        var ids = selection.ToDictionary(module => module.Id, _ => Guid.NewGuid());
        StationModule[] copies = selection.Select(module => module with
        {
            Id = ids[module.Id],
            ControlsDoorId = module.ControlsDoorId is { } target && target != module.Id && ids.TryGetValue(target, out Guid copy)
                ? copy : module.ControlsDoorId,
            Wire = module.Wire is { } wire && ids.TryGetValue(wire.TargetId, out Guid wiredCopy)
                ? wire with { TargetId = wiredCopy } : module.Wire
        }).ToArray();
        PlaceStroke(copies);
        return copies;
    }

    private void Add(StationModule module) =>
        Edit(() => modules.Add(module.Id, module), () => modules.Remove(module.Id));

    internal void SetPose(Guid id, Pose pose)
    {
        StationModule module = modules[id];
        SetModule(module, module with { Pose = pose });
    }

    internal void SetPoses(IReadOnlyDictionary<Guid, Pose> poses)
    {
        StationModule[] before = poses.Keys.Select(id => modules[id])
            .Where(module => !module.Pose.Equals(poses[module.Id])).ToArray();
        if (before.Length == 0) return;
        StationModule[] after = before.Select(module => module with { Pose = poses[module.Id] }).ToArray();
        Edit(() => Apply(after), () => Apply(before));

        void Apply(StationModule[] values)
        {
            foreach (StationModule module in values) modules[module.Id] = module;
        }
    }

    internal void SetScale(Guid id, Vector3 scale)
    {
        StationModule module = modules[id];
        SetModule(module, module with { Scale = scale });
    }

    internal void SetTransform(Guid id, Pose pose, Vector3 scale)
    {
        StationModule module = modules[id];
        SetModule(module, module with { Pose = pose, Scale = scale });
    }

    /// <summary>
    /// Change ownership of an unlinked module. Shared modules have no room ID.
    /// </summary>
    internal void Assign(Guid id, Guid? roomId, bool shared)
    {
        if (links.ContainsKey(id) || (roomId is { } room && !rooms.ContainsKey(room))) return;
        StationModule module = modules[id];
        SetModule(module, module with { RoomId = shared ? null : roomId, Shared = shared });
    }

    /// <summary>
    /// Point a light switch at another room. Null or the switch's own room means its own lights.
    /// See docs/stock-assets.md for the lighting rule.
    /// </summary>
    internal void SetControlsRoom(Guid id, Guid? roomId)
    {
        StationModule module = modules[id];
        if (module.AssetId != StockCatalog.LightSwitchId || (roomId is { } room && !rooms.ContainsKey(room))) return;
        if (roomId == module.RoomId) roomId = null;
        SetModule(module, module with { ControlsRoomId = roomId });
    }

    internal bool SetWire(Guid id, ModuleWire? wire)
    {
        if (!modules.TryGetValue(id, out StationModule? source)) return false;
        if (wire is { } link && (!modules.TryGetValue(link.TargetId, out StationModule? target) ||
            !StationWiring.IsCompatible(source, link.Action, target))) return false;
        SetModule(source, source with { Wire = wire });
        return true;
    }

    /// <summary>
    /// Point a wall keypad at a linkable door and set its unlock PIN code.
    /// See docs/stock-assets.md for the keypad rule.
    /// </summary>
    internal void SetKeypadTarget(Guid id, Guid? doorId, string? pinCode)
    {
        StationModule module = modules[id];
        if (module.AssetId != StockCatalog.KeypadId) return;
        if (doorId is { } door && (!modules.TryGetValue(door, out StationModule? target) || !StockCatalog.IsLinkableDoor(target.AssetId)))
            return;
        string? normalizedPin = pinCode == null || string.IsNullOrWhiteSpace(pinCode) ? null : pinCode.Trim();
        if (doorId.HasValue && normalizedPin == null) normalizedPin = StockCatalog.DefaultPinCode;
        SetModule(module, module with { ControlsDoorId = doorId, PinCode = doorId.HasValue ? normalizedPin : null });
    }

    internal void SetPlant(Guid id, StationPlant plant)
    {
        StationModule module = modules[id];
        if (StockCatalog.HasPlant(module.AssetId) && Enum.IsDefined(typeof(StationPlant), plant))
            SetModule(module, module with { Plant = plant });
    }

    internal void SetLockerSuit(Guid id, LockerSuit suit)
    {
        StationModule module = modules[id];
        if (StockCatalog.IsLocker(module.AssetId) && Enum.IsDefined(typeof(LockerSuit), suit))
            SetModule(module, module with { Suit = suit });
    }

    internal void SetRobotLight(Guid id, bool enabled)
    {
        StationModule module = modules[id];
        if (!StockCatalog.HasRobotLight(module.AssetId)) return;
        bool? stored = enabled == StockCatalog.DefaultRobotLight(module.AssetId) ? null : enabled;
        SetModule(module, module with { RobotLight = stored });
    }

    internal void SetShipWall(Guid id, string slot, ShipWallStyle style)
    {
        StationModule module = modules[id];
        if (!StockCatalog.IsShipRoom(module.AssetId) || string.IsNullOrWhiteSpace(slot) ||
            !Enum.IsDefined(typeof(ShipWallStyle), style) || module.ShipWall(slot) == style) return;
        var walls = module.ShipWalls == null
            ? new Dictionary<string, ShipWallStyle>(StringComparer.Ordinal)
            : module.ShipWalls.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (style == ShipWallStyle.Default) walls.Remove(slot);
        else walls[slot] = style;
        SetModule(module, module with { ShipWalls = walls.Count == 0 ? null : new ReadOnlyDictionary<string, ShipWallStyle>(walls) });
    }

    private void SetModule(StationModule before, StationModule after)
    {
        if (before == after) return;
        Edit(() => modules[after.Id] = after, () => modules[before.Id] = before);
    }

    internal void DeleteModule(Guid id) => DeleteModules([id]);

    internal void DeleteModules(IEnumerable<Guid> ids)
    {
        var removed = new HashSet<Guid>(ids);
        if (removed.Count == 0) return;
        StationModule[] selection = removed.Select(id => modules[id]).ToArray();
        DoorwayLink[] removedLinks = removed.Where(links.ContainsKey).Select(id => links[id]).ToArray();
        StationModule[] dependents = modules.Values.Where(item => !removed.Contains(item.Id) &&
            (item.ControlsDoorId is { } target && removed.Contains(target) ||
                item.Wire is { } wire && removed.Contains(wire.TargetId))).ToArray();
        Edit(() =>
        {
            foreach (Guid id in removed)
            {
                links.Remove(id);
                modules.Remove(id);
            }
            foreach (StationModule dependent in dependents)
            {
                bool lostKeypadTarget = dependent.ControlsDoorId is { } target && removed.Contains(target);
                modules[dependent.Id] = dependent with
                {
                    ControlsDoorId = lostKeypadTarget ? null : dependent.ControlsDoorId,
                    PinCode = lostKeypadTarget ? null : dependent.PinCode,
                    Wire = dependent.Wire is { } wire && removed.Contains(wire.TargetId) ? null : dependent.Wire
                };
            }
        }, () =>
        {
            foreach (StationModule module in selection) modules.Add(module.Id, module);
            foreach (DoorwayLink link in removedLinks) links.Add(link.DoorwayId, link);
            foreach (StationModule dependent in dependents) modules[dependent.Id] = dependent;
        });
    }

    internal StationRoom AddRoom(string name, Bounds bounds, bool claimUnassigned = false)
    {
        StationRoom room = new(Guid.NewGuid(), name, bounds);
        StationModule[] members = claimUnassigned ? modules.Values.Where(module =>
            module.RoomId == null && !module.Shared && room.Contains(module.Pose.position)).ToArray() : [];
        Edit(() =>
        {
            rooms.Add(room.Id, room);
            foreach (StationModule module in members) modules[module.Id] = module with { RoomId = room.Id };
        }, () =>
        {
            foreach (StationModule module in members) modules[module.Id] = module;
            rooms.Remove(room.Id);
        });
        return room;
    }

    internal void SetRoom(Guid id, string name, Bounds bounds)
    {
        StationRoom before = rooms[id];
        StationRoom after = before with { Name = name, Bounds = bounds };
        if (before == after) return;
        if (before.DetectionBoxes is { Count: > 0 } boxes && !before.Bounds.Equals(bounds))
        {
            Vector3 from = before.Bounds.size;
            Vector3 to = bounds.size;
            Vector3 scale = new(to.x / from.x, to.y / from.y, to.z / from.z);
            after = after with
            {
                DetectionBoxes = boxes.Select(box => new Bounds(
                    bounds.center + Vector3.Scale(box.center - before.Bounds.center, scale),
                    Vector3.Scale(box.size, scale))).ToArray()
            };
        }
        Edit(() => rooms[id] = after, () => rooms[id] = before);
    }

    /// <summary>
    /// Remove the room and its doorway links, and leave its modules unassigned. Undo restores all three.
    /// </summary>
    internal void DeleteRoom(Guid id)
    {
        StationRoom room = rooms[id];
        StationModule[] members = modules.Values.Where(module => module.RoomId == id || module.ControlsRoomId == id).ToArray();
        DoorwayLink[] attached = links.Values.Where(link => link.BackRoomId == id || link.FrontRoomId == id).ToArray();
        Edit(() =>
        {
            foreach (DoorwayLink link in attached) links.Remove(link.DoorwayId);
            foreach (StationModule member in members)
            {
                modules[member.Id] = member with
                {
                    RoomId = member.RoomId == id ? null : member.RoomId,
                    ControlsRoomId = member.ControlsRoomId == id ? null : member.ControlsRoomId
                };
            }
            rooms.Remove(id);
        }, () =>
        {
            rooms.Add(id, room);
            foreach (StationModule member in members) modules[member.Id] = member;
            foreach (DoorwayLink link in attached) links.Add(link.DoorwayId, link);
        });
    }

    /// <summary>
    /// Link a stock door frame to two distinct rooms and make it shared in the same undoable edit.
    /// </summary>
    internal bool SetLink(Guid id, Guid back, Guid front)
    {
        if (back == front || !rooms.ContainsKey(back) || !rooms.ContainsKey(front) ||
            !modules.TryGetValue(id, out StationModule? module) || !StockCatalog.IsLinkableDoor(module.AssetId))
            return false;

        links.TryGetValue(id, out DoorwayLink? before);
        DoorwayLink after = new(id, back, front);
        if (before == after) return true;
        Edit(() =>
        {
            modules[id] = module with { RoomId = null, Shared = true };
            links[id] = after;
        }, () =>
        {
            modules[id] = module;
            if (before == null) links.Remove(id);
            else links[id] = before;
        });
        return true;
    }

    /// <summary>
    /// Remove the doorway link while keeping the frame shared.
    /// </summary>
    internal void RemoveLink(Guid id)
    {
        if (!links.TryGetValue(id, out DoorwayLink? link)) return;
        Edit(() => links.Remove(id), () => links.Add(id, link));
    }
}
