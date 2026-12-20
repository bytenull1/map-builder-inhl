using System;
using System.Linq;
using static MapBuilder.EditorFields;
using UnityEngine;

namespace MapBuilder;

internal sealed class DraftInspectorPanel(DraftSceneProjection projection, Action scalePreviewChanged,
    DraftInspectorPanel.Actions actions)
{
    private StationRoom? roomFieldsFor;
    private StationModule? moduleFieldsFor;
    private DoorwayLink? linkFieldsFor;
    private Guid? backRoom;
    private Guid? frontRoom;
    private string roomName = "";
    private string keypadPin = StockCatalog.DefaultPinCode;
    private readonly string[] firstVector = new string[3];
    private readonly string[] secondVector = new string[3];
    private readonly string[] scaleVector = new string[3];
    private readonly string[] beforeScale = new string[3];
    private bool uniformScale;
    private static readonly GUILayoutOption[] ScaleWidth = [GUILayout.Width(72f)];
    private readonly GUIContent scaleLabel = new();
    private float shownSlider = float.NaN;
    private float scaleSlider;
    private Vector3 scaleBasis;
    private StationModule? scaleDragModule;
    private Vector3 previewScale;
    private float scaleDragStart;
    private int scaleControl;

    internal bool Scaling => scaleDragModule != null;

    internal readonly record struct EditContext(StationDraft Draft, Guid? ActiveRoom, bool CanPlaytest,
        WorkspacePanelControls Gui, GUIStyle WrappedLabel, GUIStyle ButtonLabel, GUIStyle ActiveButton, GUIStyle Button);

    internal readonly record struct Actions(Action<string> SetStatus, Action PlaceEntry, Action RoomRemoved,
        Action<StationModule> TestDock, Func<Vector3, Guid?> RoomAt);

    internal void Reset()
    {
        CancelScale();
        shownHull = null;
        wallChoices = [];
        roomFieldsFor = null;
        moduleFieldsFor = null;
    }

    internal void FinishScale(StationDraft draft)
    {
        if (scaleDragModule is not { } module) return;
        if (!draft.Modules.TryGetValue(module.Id, out StationModule? current) || current != module)
        {
            CancelScale();
            return;
        }
        draft.SetScale(module.Id, previewScale);
        moduleFieldsFor = draft.Modules[module.Id];
        EndScaleDrag();
    }

    internal void CancelScale()
    {
        if (scaleDragModule is not { } module) return;
        projection.PreviewScale(module.Id, module.Scale);
        scaleSlider = scaleDragStart;
        Fill(scaleVector, module.Scale);
        EndScaleDrag();
    }

    private void EndScaleDrag()
    {
        if (GUIUtility.hotControl == scaleControl) GUIUtility.hotControl = 0;
        scaleDragModule = null;
        scaleControl = 0;
        scalePreviewChanged();
    }

    internal void DrawRoom(StationRoom room, EditContext context)
    {
        if (room != roomFieldsFor || moduleFieldsFor != null)
        {
            roomFieldsFor = room;
            moduleFieldsFor = null;
            roomName = room.Name;
            Fill(firstVector, room.Bounds.center);
            Fill(secondVector, room.Bounds.size);
        }
        roomName = context.Gui.TextField("RoomName", roomName);
        if (room.DetectionBoxes is { Count: 0 })
            GUILayout.Label("Stock room without a detection volume.", context.WrappedLabel);
        DrawVector(context.Gui.TextField, "Center", firstVector);
        DrawVector(context.Gui.TextField, "Size", secondVector);
        context.Gui.Button("Apply room bounds", () =>
        {
            if (string.IsNullOrWhiteSpace(roomName) || !TryVector(firstVector, out Vector3 center) ||
                !TryVector(secondVector, out Vector3 size) || size.x <= 0f || size.y <= 0f || size.z <= 0f)
            {
                actions.SetStatus("Enter a room name, a finite center, and positive dimensions.");
                return;
            }
            context.Draft.SetRoom(room.Id, roomName.Trim(), new Bounds(center, size));
            actions.SetStatus("");
        });
        context.Gui.Button("Place entry", actions.PlaceEntry);
        context.Gui.Button("Remove room", () => { context.Draft.DeleteRoom(room.Id); actions.RoomRemoved(); });
    }

    internal void DrawModule(StationModule module, EditContext context)
    {
        context.Draft.Links.TryGetValue(module.Id, out DoorwayLink? link);
        if (module != moduleFieldsFor || link != linkFieldsFor)
        {
            moduleFieldsFor = module;
            roomFieldsFor = null;
            linkFieldsFor = link;
            Fill(firstVector, module.Pose.position);
            Fill(secondVector, module.Pose.rotation.eulerAngles);
            Fill(scaleVector, module.Scale);
            scaleBasis = module.Scale;
            scaleSlider = 0f;
            backRoom = link?.BackRoomId;
            frontRoom = link?.FrontRoomId;
            keypadPin = module.PinCode ?? StockCatalog.DefaultPinCode;
        }

        GUILayout.Label(projection.ModuleName(module));
        StockAsset? asset = projection.AssetFor(module.AssetId);
        if (asset != null) GUILayout.Label(StockCatalog.FunctionLabel(asset));
        if (module.AssetId == StockCatalog.DockId)
        {
            context.Gui.Heading("Dock approach");
            context.Gui.Button("Test dock approach", () => actions.TestDock(module),
                context.CanPlaytest);
            GUILayout.Label("Connect the station floor to −Z. The hatch faces +Z.", context.WrappedLabel);
        }
        if (StockCatalog.IsLinkableDoor(module.AssetId)) DrawDoorway(module, link, context);
        else if (link != null)
        {
            GUILayout.Label($"Back: {RoomName(context.Draft, link.BackRoomId, "")}");
            GUILayout.Label($"Front: {RoomName(context.Draft, link.FrontRoomId, "")}");
            context.Gui.Button("Remove link", () => context.Draft.RemoveLink(module.Id));
        }

        DrawVector(context.Gui.TextField, "Position", firstVector);
        DrawVector(context.Gui.TextField, "Rotation", secondVector);
        bool resizable = asset != null && !asset.UsesStockScale;
        if (resizable)
        {
            StockGeometry? stock = projection.KnownGeometry(module.AssetId);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Scale", context.ButtonLabel);
            GUILayout.FlexibleSpace();
            context.Gui.StyledButton(new GUIContent(uniformScale ? "Uniform: On" : "Uniform: Off",
                "Keep X, Y, and Z scale proportional when editing one axis."),
                () => uniformScale = !uniformScale, uniformScale ? context.ActiveButton : context.Button, true);
            if (stock != null)
            {
                context.Gui.Button("Reset", () =>
                {
                    context.Draft.SetScale(module.Id, stock.Scale);
                    Fill(scaleVector, stock.Scale);
                    actions.SetStatus("");
                }, !module.Scale.Equals(stock.Scale));
            }
            GUILayout.EndHorizontal();

            beforeScale[0] = scaleVector[0];
            beforeScale[1] = scaleVector[1];
            beforeScale[2] = scaleVector[2];
            DrawAxes(context.Gui.TextField, "Scale", scaleVector);
            if (uniformScale)
            {
                int changedAxis = -1;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (scaleVector[axis] != beforeScale[axis])
                    {
                        changedAxis = changedAxis < 0 ? axis : 3;
                    }
                }
                if (changedAxis is >= 0 and < 3 && TryNumber(scaleVector[changedAxis], out float nextAxis) && nextAxis > 0f)
                {
                    Vector3 basis = module.Scale;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (axis != changedAxis)
                            scaleVector[axis] = Number((float)((double)nextAxis / basis[changedAxis] * basis[axis]));
                    }
                }
            }
            DrawScaleSlider(module);
        }
        else
        {
            Vector3 shownScale = projection.KnownGeometry(module.AssetId) is { } stockGeom ? stockGeom.Scale : module.Scale;
            string label = asset == null ? "Saved scale" : "Locked stock scale";
            GUILayout.Label(FormattableString.Invariant($"{label}  {shownScale.x:G7} / {shownScale.y:G7} / {shownScale.z:G7}"));
        }
        context.Gui.Button("Apply transform", () =>
        {
            if (!TryVector(firstVector, out Vector3 position) || !TryVector(secondVector, out Vector3 angles))
            {
                actions.SetStatus("Enter finite XYZ positions and Euler angles.");
                return;
            }
            if (resizable)
            {
                if (!TryVector(scaleVector, out Vector3 scale) || scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
                {
                    actions.SetStatus("Cannot apply transform. Enter positive, finite XYZ scale values.");
                    return;
                }
                context.Draft.SetTransform(module.Id, new Pose(position, Quaternion.Euler(angles)), scale);
            }
            else
            {
                context.Draft.SetPose(module.Id, new Pose(position, Quaternion.Euler(angles)));
            }
            actions.SetStatus("");
        });

        GUILayout.Space(5f);
        if (link == null && module.AssetId != StockCatalog.DockId)
        {
            string label = module.Shared ? "Shared" : RoomName(context.Draft, module.RoomId, "Unassigned");
            Choice(context.Gui, "Room", label, direction => ChangeAssignment(context.Draft, module, direction));
            if (context.ActiveRoom.HasValue) context.Gui.Button("Assign to active room", () => context.Draft.Assign(module.Id, context.ActiveRoom, false));
        }
        else GUILayout.Label("Room  Shared");
        if (StockCatalog.IsShipRoom(module.AssetId) && projection.KnownGeometry(module.AssetId) is { } hull)
            DrawShipWalls(module, context, hull);
        if (module.AssetId == StockCatalog.LightSwitchId && module.Wire == null) DrawSwitchTarget(module, context);
        if (module.AssetId == StockCatalog.KeypadId) DrawKeypadTarget(module, context);
        if (StockCatalog.HasPlant(module.AssetId))
            Choice(context.Gui, "Plant", module.Plant == StationPlant.None ? "Empty" : module.Plant.ToString(),
                direction => context.Draft.SetPlant(module.Id, (StationPlant)(((int)module.Plant + direction + 4) % 4)));
        if (StockCatalog.IsLocker(module.AssetId))
        {
            string contents = module.Suit switch { LockerSuit.Pilot => "Pilot suit", LockerSuit.Eva => "EVA suit", _ => "Empty" };
            Choice(context.Gui, "Hanging suit", contents,
                direction => context.Draft.SetLockerSuit(module.Id, (LockerSuit)(((int)module.Suit + direction + 3) % 3)));
        }
        if (StockCatalog.HasRobotLight(module.AssetId))
        {
            bool lightOn = module.EffectiveRobotLight;
            Choice(context.Gui, "Eye light", lightOn ? "On" : "Off",
                _ => context.Draft.SetRobotLight(module.Id, !lightOn));
        }

    }

    private StockGeometry? shownHull;
    private (ShipWallSlot Slot, string Label)[] wallChoices = [];

    private void DrawShipWalls(StationModule module, EditContext context, StockGeometry hull)
    {
        if (shownHull != hull)
        {
            wallChoices = hull.ShipWallSlots.OrderBy(slot => slot.Id, StringComparer.Ordinal)
                .GroupBy(slot => slot.Side)
                .SelectMany(group => group.Select((slot, index) =>
                    (slot, group.Count() > 1 ? $"{slot.Side} ({index + 1})" : slot.Side))).ToArray();
            shownHull = hull;
        }
        if (wallChoices.Length == 0) return;
        context.Gui.Heading("Ship walls (local sides)");
        foreach (var (slot, label) in wallChoices)
        {
            int index = Array.IndexOf(slot.Styles, module.ShipWall(slot.Id)) + 1;
            string text = index == 0 ? $"Stock · {slot.StockStyle}" : slot.Styles[index - 1].ToString();
            Choice(context.Gui, label, text, direction =>
            {
                int count = slot.Styles.Length + 1;
                int next = (index + count + direction) % count;
                context.Draft.SetShipWall(module.Id, slot.Id, next == 0 ? ShipWallStyle.Default : slot.Styles[next - 1]);
            });
        }
    }

    private void DrawScaleSlider(StationModule module)
    {
        GUILayout.BeginHorizontal();
        if (shownSlider != scaleSlider)
        {
            shownSlider = scaleSlider;
            scaleLabel.text = FormattableString.Invariant($"Size ×{Mathf.Pow(2f, scaleSlider):0.00}");
        }
        GUILayout.Label(scaleLabel, ScaleWidth);
        float next = GUILayout.HorizontalSlider(scaleSlider, -2f, 2f);
        GUILayout.EndHorizontal();
        if (next == scaleSlider || GUIUtility.hotControl == 0) return;

        Vector3 scale = scaleBasis * Mathf.Pow(2f, next);
        if (!PositiveFinite(scale.x) || !PositiveFinite(scale.y) || !PositiveFinite(scale.z)) return;
        if (!Scaling)
        {
            GUI.FocusControl(null);
            scaleDragModule = module;
            scaleDragStart = scaleSlider;
            scaleControl = GUIUtility.hotControl;
            scalePreviewChanged();
        }
        scaleSlider = next;
        previewScale = scale;
        Fill(scaleVector, scale);
        projection.PreviewScale(module.Id, scale);
    }

    private static bool PositiveFinite(float value) => value > 0f && float.IsFinite(value);

    private void DrawDoorway(StationModule module, DoorwayLink? link, EditContext context)
    {
        context.Gui.Heading("Doorway connection");
        context.Gui.Button("Link nearby rooms", () =>
        {
            Vector3 middle = module.Pose.position + module.Pose.up * 0.3f;
            if (module.AssetId == StockCatalog.BoardingHatchId &&
                projection.KnownGeometry(module.AssetId)?.GateSource is Gate hatch && hatch != null)
                middle += module.Pose.rotation * hatch.transform.localPosition;
            Guid? back = actions.RoomAt(middle - module.Pose.forward * 0.4f);
            Guid? front = actions.RoomAt(middle + module.Pose.forward * 0.4f);
            actions.SetStatus(back is { } from && front is { } to && context.Draft.SetLink(module.Id, from, to)
                ? "Door linked to both rooms." : "No distinct room on each side. Move the door or choose rooms below.");
        });
        Choice(context.Gui, "Back (−Z)", RoomName(context.Draft, backRoom, "Choose room"), direction => backRoom = StepRoom(context.Draft, backRoom, direction));
        Choice(context.Gui, "Front (+Z)", RoomName(context.Draft, frontRoom, "Choose room"), direction => frontRoom = StepRoom(context.Draft, frontRoom, direction));
        context.Gui.Button("Apply link", () =>
        {
            actions.SetStatus(backRoom is { } back && frontRoom is { } front && context.Draft.SetLink(module.Id, back, front)
                ? "" : "Choose two different rooms for this doorway.");
        });
        if (link != null) context.Gui.Button("Remove link", () => context.Draft.RemoveLink(module.Id));
    }

    private static void DrawSwitchTarget(StationModule module, EditContext context)
    {
        context.Gui.Heading("Light switch");
        string target = module.ControlsRoomId is { } room ? RoomName(context.Draft, room, "Own room") : "Own room";
        Choice(context.Gui, "Controls lights in", target, direction =>
        {
            Guid[] rooms = context.Draft.Rooms.Keys.ToArray();
            int index = module.ControlsRoomId is { } current ? Array.IndexOf(rooms, current) + 1 : 0;
            int count = rooms.Length + 1;
            int next = (index + count + direction) % count;
            context.Draft.SetControlsRoom(module.Id, next == 0 ? null : rooms[next - 1]);
        });
    }

    private void DrawKeypadTarget(StationModule module, EditContext context)
    {
        context.Gui.Heading("Wall keypad");
        StationModule[] doors = context.Draft.Modules.Values
            .Where(item => StockCatalog.IsLinkableDoor(item.AssetId)).ToArray();
        string target = module.ControlsDoorId is { } doorId && context.Draft.Modules.ContainsKey(doorId)
            ? DoorLabel(context.Draft, doorId, doors) : "None (standalone)";
        Choice(context.Gui, "Unlocks door", target, direction =>
        {
            int index = module.ControlsDoorId is { } current ? Array.FindIndex(doors, d => d.Id == current) + 1 : 0;
            int count = doors.Length + 1;
            int next = (index + count + direction) % count;
            Guid? nextDoor = next == 0 ? null : doors[next - 1].Id;
            context.Draft.SetKeypadTarget(module.Id, nextDoor, keypadPin);
        });
        if (!module.ControlsDoorId.HasValue) return;
        GUILayout.Label("PIN code");
        keypadPin = context.Gui.TextField("KeypadPin", keypadPin);
        context.Gui.Button("Apply PIN", () =>
        {
            string trimmed = keypadPin.Trim();
            if (trimmed.Length == 0 || trimmed.Length > 8 || trimmed.Any(ch => ch < '0' || ch > '9'))
            {
                actions.SetStatus("Enter 1 to 8 digits for the keypad PIN.");
                return;
            }
            context.Draft.SetKeypadTarget(module.Id, module.ControlsDoorId, trimmed);
            actions.SetStatus("");
        });
    }

    private string DoorLabel(StationDraft draft, Guid doorId, StationModule[] doors)
    {
        if (draft.Links.TryGetValue(doorId, out DoorwayLink? link))
        {
            string back = RoomName(draft, link.BackRoomId, "?");
            string front = RoomName(draft, link.FrontRoomId, "?");
            return $"{back} ↔ {front}";
        }
        int order = Array.FindIndex(doors, d => d.Id == doorId) + 1;
        return $"{projection.ModuleName(draft.Modules[doorId])} #{order}";
    }

    private static string RoomName(StationDraft draft, Guid? id, string fallback) => id is { } value && draft.Rooms.TryGetValue(value, out StationRoom? room)
        ? room.Name : fallback;

    private static readonly GUILayoutOption[] ChoiceWidth = [GUILayout.Width(23f)];

    private static void Choice(WorkspacePanelControls gui, string label, string text, Action<int> step)
    {
        GUILayout.Label(label);
        GUILayout.BeginHorizontal();
        gui.Button("<", () => step(-1), true, ChoiceWidth);
        GUILayout.Label(text);
        GUILayout.FlexibleSpace();
        gui.Button(">", () => step(1), true, ChoiceWidth);
        GUILayout.EndHorizontal();
    }

    private static Guid? StepRoom(StationDraft draft, Guid? current, int direction)
    {
        Guid[] ids = draft.Rooms.Keys.ToArray();
        if (ids.Length == 0) return null;
        int index = current is { } id ? Array.IndexOf(ids, id) : -1;
        if (index < 0) return direction > 0 ? ids[0] : ids[^1];
        return ids[(index + ids.Length + direction) % ids.Length];
    }

    private static void ChangeAssignment(StationDraft draft, StationModule module, int direction)
    {
        Guid[] rooms = draft.Rooms.Keys.ToArray();
        int index = module.Shared ? 1 : module.RoomId is { } room ? Array.IndexOf(rooms, room) + 2 : 0;
        int count = rooms.Length + 2;
        int next = (index + count + direction) % count;
        draft.Assign(module.Id, next < 2 ? null : rooms[next - 2], next == 1);
    }
}
