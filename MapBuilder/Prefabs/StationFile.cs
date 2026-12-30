using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MapBuilder;

/// <summary>
/// Validates and persists schema 1 station records. See docs/station-prefabs.md.
/// </summary>
internal static class StationFile
{
    internal const string Extension = ".station.json";
    private const int SchemaVersion = 1;
    internal static readonly JsonNameTable PropertyNames = ModulePropertyNames();

    private static JsonNameTable ModulePropertyNames()
    {
        // Share common keys without retaining arbitrary keys from imported JSON.
        var names = new DefaultJsonNameTable();
        foreach (string name in new[] { "id", "assetId", "position", "rotation", "scale", "roomId", "shared" })
            names.Add(name);
        return names;
    }

    /// <summary>
    /// Validate a prefab into a separate draft. Preserve unknown asset IDs.
    /// </summary>
    internal static StationDraft Read(string path, IReadOnlyList<StockAsset> catalog)
    {
        using var stream = File.OpenText(path);
        return Read(stream, catalog);
    }

    internal static StationDraft Read(TextReader reader, IReadOnlyList<StockAsset> catalog) =>
        Read(ReadJson(reader), catalog);

    internal static JObject ReadJson(TextReader stream)
    {
        using var json = new JsonTextReader(stream)
        {
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 64,
            PropertyNameTable = PropertyNames
        };
        JObject file = JObject.Load(json, new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            LineInfoHandling = LineInfoHandling.Ignore
        });
        Require(!json.Read(), "Unexpected content after the JSON record.");
        return file;
    }

    internal static StationDraft Read(JObject file, IReadOnlyList<StockAsset> catalog)
    {
        int version = Integer(file, "schemaVersion");
        Require(version == SchemaVersion, $"Unsupported station schema {version}. This version of Map Builder reads schema {SchemaVersion}.");
        Guid stationId = Id(file, "stationId");
        string name = Name(file, "name");
        string? description = file["description"] is null or { Type: JTokenType.Null } ? null : Name(file, "description");
        string? author = file["author"] is null or { Type: JTokenType.Null } ? null : Name(file, "author");
        string? updatedAt = file["updatedAt"] is null or { Type: JTokenType.Null } ? null : Name(file, "updatedAt");
        string sourceBuild = Name(file, "sourceBuild");
        Require(Integer(file, "catalogRevision") > 0, "Expected a positive catalog revision.");
        var ids = new HashSet<Guid> { stationId };

        JObject grid = Object(file, "grid");
        string modeName = Name(grid, "mode");
        Require(Enum.TryParse(modeName, out PlacementMode mode) && mode.ToString() == modeName &&
            Enum.IsDefined(typeof(PlacementMode), mode), $"Unknown placement mode '{modeName}'.");
        float angle = Number(grid["angleStep"], "angleStep");
        Require(angle is 15f or 90f, "Angle step must be 15 or 90 degrees.");
        Require(Number(grid["horizontalStep"], "horizontalStep") == StockCatalog.HorizontalStep &&
            Number(grid["verticalStep"], "verticalStep") == StockCatalog.SlabHeight, "Grid steps do not match the stock kit.");
        StationGrid settings = new(mode, angle, Number(grid["elevation"], "elevation"));
        Pose entry = ReadPose(Object(file, "entryPoint"));

        var rooms = new Dictionary<Guid, StationRoom>();
        foreach (JToken item in Array(file, "rooms"))
        {
            JObject room = Object(item, "room");
            Guid id = Id(room, "id");
            if (!ids.Add(id))
                throw new InvalidDataException($"Duplicate ID {id}.");
            Bounds bounds = ReadRoomBox(Object(room, "bounds"), id);
            Bounds[]? boxes = null;
            if (room["detectionBoxes"] != null)
            {
                boxes = Array(room, "detectionBoxes").Select(box => ReadRoomBox(Object(box, "detection box"), id)).ToArray();
                if (boxes.Length > 0)
                {
                    bounds = boxes[0];
                    for (int i = 1; i < boxes.Length; i++) bounds.Encapsulate(boxes[i]);
                    ValidateRoomBox(bounds, id);
                }
            }
            rooms.Add(id, new StationRoom(id, Name(room, "name"), bounds, boxes,
                room["originalAmbience"] == null ? null : Name(room, "originalAmbience")));
        }

        JArray records = Array(file, "modules");
        var modules = new Dictionary<Guid, StationModule>(records.Count);
#if !MAP_BUILDER_NATIVE
        ids.EnsureCapacity(ids.Count + records.Count);
#endif
        foreach (JToken item in records)
        {
            JObject module = Object(item, "module");
            Guid id = Id(module, "id");
            if (!ids.Add(id))
                throw new InvalidDataException($"Duplicate ID {id}.");
            string assetId = Name(module, "assetId");
            // Example migration for a renamed asset before validating module references:
            // if (assetId == "shipyard.doorframe") assetId = StockCatalog.DoorFrameId;
            Vector3 scale = Vector(module, "scale");
            if (!Positive(scale))
                throw new InvalidDataException($"Module {id} needs a positive scale.");
            Guid? roomId = module["roomId"]?.Type == JTokenType.Null ? null : Id(module, "roomId");
            if (roomId is { } owner && !rooms.ContainsKey(owner))
                throw new InvalidDataException($"Module {id} refers to an unknown room.");
            if (module["shared"] is not { Type: JTokenType.Boolean } sharedToken)
                throw new InvalidDataException($"Module {id} needs a shared flag.");
            bool shared = (bool)sharedToken;
            if (shared && roomId.HasValue)
                throw new InvalidDataException($"Shared module {id} cannot belong to a room.");
            Guid? controlsRoomId = module["controlsRoomId"] is null or { Type: JTokenType.Null } ? null : Id(module, "controlsRoomId");
            if (controlsRoomId is { } controlledRoom && !rooms.ContainsKey(controlledRoom))
                throw new InvalidDataException($"Module {id} controls an unknown room.");
            Guid? controlsDoorId = module["controlsDoorId"] is null or { Type: JTokenType.Null } ? null : Id(module, "controlsDoorId");
            string? pinCode = module["pinCode"] is null or { Type: JTokenType.Null } ? null : Name(module, "pinCode");
            StationPlant plant = ReadChoice(module, "plant", StationPlant.Pink);
            LockerSuit suit = ReadChoice(module, "lockerSuit", LockerSuit.None);
            ModuleWire? wire = null;
            if (module["wiring"] != null)
            {
                JObject wiring = Object(module, "wiring");
                Require(wiring["action"] != null, $"Module {id} wiring needs an action.");
                wire = new ModuleWire(ReadChoice(wiring, "action", WiringAction.ToggleLight), Id(wiring, "targetId"));
            }
            if (module["plant"] != null && !StockCatalog.HasPlant(assetId))
                throw new InvalidDataException($"Module {id} needs a plant spot.");
            if (module["lockerSuit"] != null && !StockCatalog.IsLocker(assetId))
                throw new InvalidDataException($"Module {id} needs a suit locker.");
            bool? robotLight = null;
            if (module["robotLight"] is { Type: not JTokenType.Null } lightToken)
            {
                Require(lightToken.Type == JTokenType.Boolean, $"Module {id} robotLight must be a boolean.");
                Require(StockCatalog.HasRobotLight(assetId), $"Module {id} needs a robot with an eye light.");
                bool lightValue = (bool)lightToken;
                robotLight = lightValue == StockCatalog.DefaultRobotLight(assetId) ? null : lightValue;
            }
            modules.Add(id, new StationModule(id, assetId, ReadPose(module), scale, roomId, shared, controlsRoomId,
                controlsDoorId, pinCode, plant, suit, ReadShipWalls(module, assetId), wire, robotLight));
        }

        foreach (StationModule module in modules.Values)
        {
            if (module.Wire is { } wire)
                Require(modules.TryGetValue(wire.TargetId, out StationModule? endpoint) &&
                    StationWiring.IsCompatible(module, wire.Action, endpoint),
                    $"Module {module.Id} has incompatible wiring to module {wire.TargetId}.");
            if (module.ControlsDoorId is not { } targetDoor) continue;
            Require(modules.TryGetValue(targetDoor, out StationModule? target) && StockCatalog.IsLinkableDoor(target.AssetId),
                $"Module {module.Id} controls an unknown or non-doorway module {targetDoor}.");
        }

        var links = new Dictionary<Guid, DoorwayLink>();
        foreach (JToken item in Array(file, "doorwayLinks"))
        {
            JObject link = Object(item, "doorway link");
            Guid doorway = Id(link, "doorwayId");
            Guid back = Id(link, "backRoomId");
            Guid front = Id(link, "frontRoomId");
            Require(back != front && rooms.ContainsKey(back) && rooms.ContainsKey(front), $"Doorway {doorway} needs two different rooms.");
            if (!modules.TryGetValue(doorway, out StationModule? frame) || !frame.Shared)
                throw new InvalidDataException($"Doorway {doorway} needs a shared module.");
            StockAsset? asset = StockCatalog.Find(catalog, frame.AssetId);
            Require(asset == null || StockCatalog.IsLinkableDoor(asset.Id), $"Module {doorway} is not a linkable doorway.");
            Require(!links.ContainsKey(doorway), $"Duplicate link for doorway {doorway}.");
            links.Add(doorway, new DoorwayLink(doorway, back, front));
        }

        return new StationDraft(stationId, name, sourceBuild, settings, entry, rooms, modules, links)
        {
            Description = description,
            Author = author,
            UpdatedAt = updatedAt
        };
    }

    private static T ReadChoice<T>(JObject record, string field, T fallback) where T : struct, Enum
    {
        JToken? token = record[field];
        if (token == null) return fallback;
        if (token.Type == JTokenType.String && Enum.TryParse((string?)token, ignoreCase: true, out T value)
            && string.Equals(value.ToString(), (string?)token, StringComparison.OrdinalIgnoreCase)
            && Enum.IsDefined(typeof(T), value)) return value;
        throw new InvalidDataException($"Invalid {field} option.");
    }

    /// <summary>
    /// Validate the serialized draft before committing it to the destination file.
    /// </summary>
    internal static void Write(string path, StationDraft draft, string name, bool replace, IReadOnlyList<StockAsset> catalog)
    {
        JObject file = Record(draft, name);
        Read(file, catalog);
        WriteJson(path, file, replace);
    }

    internal static void WriteJson(string path, JObject file, bool replace, Formatting formatting = Formatting.None)
    {
        WriteAtomic(path, replace, stream =>
        {
            using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true);
            using var json = new JsonTextWriter(writer) { Formatting = formatting };
            file.WriteTo(json);
            writer.Write('\n');
        });
    }

    internal static JObject Record(StationDraft draft, string name)
    {
        JObject grid = new()
        {
            ["mode"] = draft.Grid.Mode.ToString(),
            ["angleStep"] = draft.Grid.AngleStep,
            ["elevation"] = draft.Grid.Elevation,
            ["horizontalStep"] = StockCatalog.HorizontalStep,
            ["verticalStep"] = StockCatalog.SlabHeight
        };
        var file = new JObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["stationId"] = draft.Id.ToString(),
            ["name"] = name,
            ["sourceBuild"] = draft.SourceBuild,
            ["catalogRevision"] = StockCatalog.Revision,
            ["grid"] = grid,
            ["entryPoint"] = WritePose(draft.EntryPoint),
            ["rooms"] = new JArray(draft.Rooms.Values.Select(room =>
            {
                JObject record = new() { ["id"] = room.Id.ToString(), ["name"] = room.Name, ["bounds"] = WriteRoomBox(room.Bounds) };
                if (room.DetectionBoxes is { } boxes) record["detectionBoxes"] = new JArray(boxes.Select(WriteRoomBox));
                if (room.OriginalAmbience is { } ambience) record["originalAmbience"] = ambience;
                return record;
            })),
            ["modules"] = new JArray(draft.Modules.Values.Select(module =>
            {
                JObject record = WritePose(module.Pose);
                record.AddFirst(new JProperty("assetId", module.AssetId));
                record.AddFirst(new JProperty("id", module.Id.ToString()));
                record["scale"] = Components(module.Scale);
                record["roomId"] = module.RoomId is { } room ? new JValue(room.ToString()) : JValue.CreateNull();
                record["shared"] = module.Shared;
                if (module.ControlsRoomId is { } controls) record["controlsRoomId"] = controls.ToString();
                if (module.ControlsDoorId is { } controlsDoor) record["controlsDoorId"] = controlsDoor.ToString();
                if (module.Wire is { } wire)
                    record["wiring"] = new JObject
                    {
                        ["action"] = wire.Action.ToString(),
                        ["targetId"] = wire.TargetId.ToString()
                    };
                if (!string.IsNullOrWhiteSpace(module.PinCode)) record["pinCode"] = module.PinCode;
                if (module.Plant != StationPlant.Pink && StockCatalog.HasPlant(module.AssetId))
                    record["plant"] = module.Plant.ToString().ToLowerInvariant();
                if (module.Suit != LockerSuit.None && StockCatalog.IsLocker(module.AssetId))
                    record["lockerSuit"] = module.Suit.ToString().ToLowerInvariant();
                if (module.RobotLight is { } robotLight && StockCatalog.HasRobotLight(module.AssetId) &&
                    robotLight != StockCatalog.DefaultRobotLight(module.AssetId))
                    record["robotLight"] = robotLight;
                if (module.ShipWalls is { Count: > 0 } walls)
                {
                    var choices = new JObject();
                    foreach (var choice in walls.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        choices[choice.Key] = choice.Value.ToString().ToLowerInvariant();
                    record["shipWalls"] = choices;
                }
                return record;
            })),
            ["doorwayLinks"] = new JArray(draft.Links.Values.Select(link => new JObject
            {
                ["doorwayId"] = link.DoorwayId.ToString(),
                ["backRoomId"] = link.BackRoomId.ToString(),
                ["frontRoomId"] = link.FrontRoomId.ToString()
            }))
        };
        if (draft.Description is { } description) file["description"] = description;
        if (draft.Author is { } author) file["author"] = author;
        if (draft.UpdatedAt is { } updatedAt) file["updatedAt"] = updatedAt;
        return file;
    }

    /// <summary>
    /// Write and flush a temporary file in the destination directory before moving or replacing it.
    /// When <paramref name="replace"/> is false, an existing destination causes the move to fail.
    /// </summary>
    internal static void WriteAtomic(string path, bool replace, Action<FileStream> write)
    {
        string directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("Expected a file path.", nameof(path));
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                write(stream);
#if MAP_BUILDER_NATIVE
                stream.Flush();
#else
                stream.Flush(flushToDisk: true);
#endif
            }
#if MAP_BUILDER_NATIVE
            NativePrefabFile.Commit(temporary, path, replace);
#else
            if (replace) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
#endif
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }

    private static IReadOnlyDictionary<string, ShipWallStyle>? ReadShipWalls(JObject module, string assetId)
    {
        if (module["shipWalls"] == null) return null;
        Require(StockCatalog.IsShipRoom(assetId), "Only ship rooms can store wall choices.");
        var walls = new Dictionary<string, ShipWallStyle>(StringComparer.Ordinal);
        JObject choices = Object(module, "shipWalls");
        foreach (JProperty choice in choices.Properties())
        {
            Require(!string.IsNullOrWhiteSpace(choice.Name), "A ship wall choice needs a slot.");
            ShipWallStyle style = ReadChoice(choices, choice.Name, ShipWallStyle.Default);
            if (style != ShipWallStyle.Default) walls.Add(choice.Name, style);
        }
        return walls.Count == 0 ? null : new ReadOnlyDictionary<string, ShipWallStyle>(walls);
    }

    private static JObject WritePose(Pose pose) => new()
    {
        ["position"] = Components(pose.position),
        ["rotation"] = new JArray { pose.rotation.x, pose.rotation.y, pose.rotation.z, pose.rotation.w }
    };

    private static JArray Components(Vector3 value) => new() { value.x, value.y, value.z };

    private static Pose ReadPose(JObject record)
    {
        Vector3 position = Vector(record, "position");
        JArray values = Components(record, "rotation", 4);
        Quaternion q = new(Number(values[0], "rotation"), Number(values[1], "rotation"),
            Number(values[2], "rotation"), Number(values[3], "rotation"));
        float length = Quaternion.Dot(q, q);
        Require(Mathf.Abs(length - 1f) <= 0.001f, "Rotation must be a unit quaternion.");
        return new Pose(position, q);
    }

    internal static Vector3 Vector(JObject record, string field)
    {
        JArray v = Components(record, field, 3);
        return new Vector3(Number(v[0], field), Number(v[1], field), Number(v[2], field));
    }

    private static JArray Components(JObject record, string field, int count)
    {
        JArray values = Array(record, field);
        if (values.Count != count)
            throw new InvalidDataException($"'{field}' needs {count} components.");
        return values;
    }

    private static JObject Object(JObject record, string field) => Object(record[field], field);
    private static JObject Object(JToken? token, string field) =>
        token as JObject ?? throw new InvalidDataException($"Expected '{field}' object.");

    internal static JArray Array(JObject record, string field) =>
        record[field] as JArray ?? throw new InvalidDataException($"Expected '{field}' array.");

    private static Guid Id(JObject record, string field) =>
        Guid.TryParseExact(Name(record, field), "D", out Guid id) && id != Guid.Empty
            ? id : throw new InvalidDataException($"Invalid '{field}' ID.");

    internal static string Name(JObject record, string field) =>
        record[field] is JValue { Type: JTokenType.String, Value: string value } && !string.IsNullOrWhiteSpace(value)
            ? value : throw new InvalidDataException($"Expected nonempty '{field}'.");

    internal static int Integer(JObject record, string field) =>
        record[field] is { Type: JTokenType.Integer } token && int.TryParse(token.ToString(), out int value)
            ? value : throw new InvalidDataException($"Expected integer '{field}'.");

    internal static float Number(JToken? token, string field)
    {
        if (token?.Type is JTokenType.Integer or JTokenType.Float)
        {
            float value = (float)token;
            if (Finite(value)) return value;
        }
        throw new InvalidDataException($"'{field}' needs finite numeric components.");
    }

    private static JObject WriteRoomBox(Bounds bounds) =>
        new() { ["center"] = Components(bounds.center), ["size"] = Components(bounds.size) };

    private static Bounds ReadRoomBox(JObject record, Guid id)
    {
        Bounds bounds = new(Vector(record, "center"), Vector(record, "size"));
        ValidateRoomBox(bounds, id);
        return bounds;
    }

    private static void ValidateRoomBox(Bounds bounds, Guid id) =>
        Require(Positive(bounds.extents) && Finite(bounds.min) && Finite(bounds.max),
            $"Room {id} needs finite, positive bounds.");

    private static bool Positive(Vector3 v) => v.x > 0f && v.y > 0f && v.z > 0f;
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
