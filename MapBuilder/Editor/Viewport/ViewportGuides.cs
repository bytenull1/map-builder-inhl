using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;


internal sealed class ViewportGuides(Camera camera, Vector3 origin, DraftSceneProjection projection,
    ViewportTransformGesture transformGesture)
{
    private const float SpawnHeight = 1.8f;
    private Rect viewport;
    private GUIStyle? worldLabelStyle;
    private static readonly Color RoomColor = new(0.61f, 0.84f, 0.92f, 0.80f);
    private static readonly Color LinkColor = new(0.39f, 1f, 0.72f);
    private static readonly Color WiringColor = new(1f, 0.78f, 0.34f);

    internal readonly record struct SceneSelection(HashSet<Guid> Selected, Guid? ActiveRoom, Guid? IsolatedRoom,
        bool ShowGuides, bool ShowWiring, Bounds? RoomPreview, Pose? EntryPreview, bool Placing, PlacementPose? Placement,
        StockGeometry? PlacementGeometry, bool PlacementOutlined, bool ConnectorMode, Vector3? HandlePivot, Quaternion HandleAxes,
        bool Move, Pose? SpawnModel);

    private static readonly Vector3[] Axes = [Vector3.right, Vector3.up, Vector3.forward];
    internal static Vector3 AxisDirection(int index) => Axes[index];
    private static readonly Color[] AxisColors = [new(1f, 0.39f, 0.39f), new(0.43f, 1f, 0.46f), new(0.37f, 0.66f, 1f)];
    private const int CircleSegments = 32;
    internal static readonly Color MissingColor = new(1f, 0.67f, 0.29f);
    private static readonly Color DoorLinkColor = new(0.83f, 0.62f, 1f);
    private static readonly GUIContent WorldLabelContent = new();

    internal static Color PlacementColor(PlacementPose placement) => placement.Match.HasValue ? LinkColor : Workspace.AccentColor;

    internal void Draw(StationDraft draft, SceneSelection selection, Rect view, GUIStyle labelStyle,
        (StationDraft Layout, Vector3 Offset)? reference, HashSet<System.Guid> outlined)
    {
        if (Event.current.type != EventType.Repaint) return;
        viewport = view;
        worldLabelStyle = labelStyle;
        if (projection.MissingModules > 0)
        {
            foreach (Instance instance in projection.Instances)
            {
                if (instance.Colliders.Length > 0 || !instance.Object.activeSelf) continue;
                StationModule missing = instance.Module;
                Pose pose = transformGesture.DisplayPose(missing);
                Box(new Bounds(Vector3.zero, Vector3.one), pose, missing.Scale, MissingColor,
                    selection.Selected.Contains(missing.Id) ? 2f : 1f);
                WorldLabel(pose.position, "Missing asset", MissingColor);
            }
        }
        if (selection.ShowGuides)
        {
            DrawRoomsAndLinks(draft, Vector3.zero, selection.ActiveRoom, reference: false, selection.IsolatedRoom);
            if (selection.SpawnModel == null && draft.UniqueRoomAt(draft.EntryPoint.position) is { } entryRoom &&
                (!selection.IsolatedRoom.HasValue || entryRoom.Id == selection.IsolatedRoom))
                DrawEntry(draft.EntryPoint, MissingColor, "Playtest spawn");
            if (reference is { } other)
            {
                DrawRoomsAndLinks(other.Layout, other.Offset, null, reference: true, isolatedRoom: null);
                Pose referenceEntry = other.Layout.EntryPoint;
                if (other.Layout.UniqueRoomAt(referenceEntry.position) != null)
                    DrawEntry(new Pose(referenceEntry.position + other.Offset, referenceEntry.rotation), MissingColor, "Reference spawn");
            }
        }
        if (selection.SpawnModel is { } model)
        {
            DrawEntryArrow(model, atFeet: true);
            string label = selection.EntryPreview.HasValue ? "Click to set playtest spawn" : "Playtest spawn";
            WorldLabel(model.position + Vector3.up * (SpawnHeight + 0.25f), label, MissingColor);
        }

        if (selection.RoomPreview is { } roomBounds) Box(roomBounds, Pose.identity, Vector3.one, LinkColor, 2f);
        if (selection.EntryPreview is { } entry && selection.SpawnModel == null)
            DrawEntry(entry, MissingColor, "Click to set playtest spawn");

        if (selection.Placement is { } placement && selection.PlacementGeometry is { } stock)
        {
            if (!selection.PlacementOutlined)
                Box(stock.Bounds, placement.Pose, stock.Scale, PlacementColor(placement), 1.5f);
            if (placement.Match is { } match) DrawConnector(match, draft);
            else if (selection.ConnectorMode)
                WorldLabel(placement.Pose.position + Vector3.up * 0.25f, "Grid fallback", Workspace.AccentColor);
        }

        DrawWiring(draft, selection);
        if (selection.Placing) return;
        foreach (System.Guid id in selection.Selected)
        {
            if (!projection.TryGetInstance(id, out Instance? selected) || !selected.Object.activeSelf) continue;
            StationModule module = selected.Module;
            Pose pose = transformGesture.DisplayPose(module);
            if (!outlined.Contains(id) && projection.KnownGeometry(module.AssetId) is { } stockBounds)
                Box(stockBounds.Bounds, pose, module.Scale, Workspace.AccentColor, 1.5f);
            if (module.AssetId == StockCatalog.DockId) DrawDock(pose);
        }
        if (selection.HandlePivot is { } pivot) DrawHandles(pivot, selection.HandleAxes, selection.Move);
    }

    private readonly List<(Guid Source, Guid Target)> connections = [];
    private int wiringVersion = -1;

    internal void InvalidateWiring() => wiringVersion = -1;

    private void DrawWiring(StationDraft draft, SceneSelection selection)
    {
        if (!selection.ShowWiring && selection.Selected.Count == 0) return;
        if (wiringVersion != draft.Version)
        {
            connections.Clear();
            foreach (StationModule module in draft.Modules.Values)
            {
                if ((module.Wire?.TargetId ?? module.ControlsDoorId) is { } targetId)
                    connections.Add((module.Id, targetId));
            }
            wiringVersion = draft.Version;
        }
        foreach (var (sourceId, targetId) in connections)
        {
            if ((!selection.ShowWiring && !selection.Selected.Contains(sourceId) && !selection.Selected.Contains(targetId)) ||
                !projection.TryGetInstance(sourceId, out Instance? source) || !source.Object.activeSelf ||
                !projection.TryGetInstance(targetId, out Instance? target) || !target.Object.activeSelf) continue;

            Vector3 a = Endpoint(source.Module);
            Vector3 b = Endpoint(target.Module);
            WorldLine(a, b, Color.black, 5f);
            WorldLine(a, b, WiringColor, 2f);
        }

        Vector3 Endpoint(StationModule module)
        {
            Pose pose = transformGesture.DisplayPose(module);
            if (projection.KnownGeometry(module.AssetId) is not { } geometry) return pose.position;
            Box(geometry.Bounds, pose, module.Scale, WiringColor, 2f);
            Vector3 center = geometry.GateSource != null ? geometry.GateSource.transform.localPosition + Vector3.up * 0.85f :
                geometry.Bounds.center;
            return pose.position + pose.rotation * Vector3.Scale(center, module.Scale);
        }
    }

    internal void DrawWiringTargets(WiringAction action, HashSet<System.Guid> unpickable)
    {
        foreach (Instance instance in projection.WiringTargets(action, unpickable))
        {
            StationModule module = instance.Module;
            if (projection.KnownGeometry(module.AssetId) is not { } geometry) continue;
            Bounds bounds = geometry.Bounds;
            foreach (Collider collider in instance.Colliders)
            {
                if (collider is not BoxCollider aperture || aperture == null || !aperture.isTrigger) continue;
                bounds = new Bounds(aperture.center, aperture.size);
                break;
            }
            bool compatible = StationWiring.CanTarget(module.AssetId, action);
            Color color = compatible ? WiringColor : new Color(0.62f, 0.72f, 0.83f, 0.8f);
            Box(bounds, module.Pose, module.Scale, color, compatible ? 2f : 1f);
        }
    }

    private void DrawRoomsAndLinks(StationDraft draft, Vector3 offset, System.Guid? activeRoom, bool reference,
        System.Guid? isolatedRoom)
    {
        Pose roomPose = new(offset, Quaternion.identity);
        foreach (StationRoom room in draft.Rooms.Values)
        {
            if (isolatedRoom.HasValue && room.Id != isolatedRoom) continue;
            bool active = room.Id == activeRoom;
            Color color = active ? Workspace.AccentColor : RoomColor;
            float width = active ? 2f : 1f;
            if (room.DetectionBoxes is { } boxes)
            {
                foreach (Bounds box in boxes) Box(box, roomPose, Vector3.one, color, width);
            }
            else Box(room.Bounds, roomPose, Vector3.one, color, width);
            WorldLabel(room.Bounds.center + offset + Vector3.up * room.Bounds.extents.y, room.Name, color);
        }
        DrawDoorLinks(draft, offset, reference, isolatedRoom);
    }

    private void DrawDoorLinks(StationDraft draft, Vector3 offset, bool reference, System.Guid? isolatedRoom)
    {
        foreach (DoorwayLink link in draft.Links.Values)
        {
            if (!reference && projection.TryGetInstance(link.DoorwayId, out Instance? instance) &&
                !instance.Object.activeSelf) continue;
            bool showBack = !isolatedRoom.HasValue || link.BackRoomId == isolatedRoom;
            bool showFront = !isolatedRoom.HasValue || link.FrontRoomId == isolatedRoom;
            if (!showBack && !showFront) continue;
            StationModule frame = draft.Modules[link.DoorwayId];
            Pose pose = reference ? frame.Pose : transformGesture.DisplayPose(frame);
            Vector3 middle = pose.position + offset + pose.up * 0.3f;
            Vector3 front = middle + pose.forward * 0.5f;
            Vector3 back = middle - pose.forward * 0.5f;
            WorldLine(back, front, DoorLinkColor, 3f);
            if (showBack) Dashed(back, draft.Rooms[link.BackRoomId].Bounds.center + offset);
            if (showFront) Dashed(front, draft.Rooms[link.FrontRoomId].Bounds.center + offset);
        }

        void Dashed(Vector3 start, Vector3 end)
        {
            if (!Project(start, out Vector2 a) || !Project(end, out Vector2 b)) return;
            int count = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start, end) * 1.4f), 2, 16);
            for (int index = 0; index < count; index++)
                Line(Vector2.Lerp(a, b, (float)index / count),
                    Vector2.Lerp(a, b, (index + 0.55f) / count), DoorLinkColor, 1.5f);
        }
    }

    private void DrawEntry(Pose pose, Color color, string label)
    {
        DrawEntryArrow(pose);
        WorldLabel(pose.position + Vector3.up * 0.70f, label, color);
    }

    private void DrawEntryArrow(Pose pose, bool atFeet = false)
    {
        Vector3 basePoint = pose.position + Vector3.up * 0.04f;
        Vector3 horizontal = Vector3.ProjectOnPlane(pose.forward, Vector3.up).normalized;
        Vector3 start = atFeet ? basePoint : basePoint + Vector3.up * 0.5f;
        Vector3 tip = start + horizontal * (atFeet ? 0.35f : 0.65f);
        Vector3 side = Vector3.Cross(Vector3.up, horizontal) * (atFeet ? 0.09f : 0.16f);
        Vector3 headBase = tip - horizontal * (atFeet ? 0.11f : 0.2f);
        Draw(Color.black, 6f);
        Draw(MissingColor, 3f);

        void Draw(Color color, float width)
        {
            if (!atFeet) WorldLine(basePoint, start, color, width);
            WorldLine(start, tip, color, width);
            WorldLine(tip, headBase + side, color, width);
            WorldLine(tip, headBase - side, color, width);
        }
    }

    private void DrawDock(Pose pose)
    {
        Vector3 start = pose.position + pose.up * 0.2f;
        Vector3 approach = start + pose.forward * StockCatalog.DockOutsideOffset;
        WorldLine(start, approach, LinkColor, 3f);
        WorldLabel(approach, "Dock approach (+Z)", LinkColor);
        WorldLabel(start - pose.forward * StockCatalog.DockInsideOffset, "Station side (−Z)", Workspace.AccentColor);
    }

    private void DrawConnector(ConnectorMatch match, StationDraft draft)
    {
        Vector3 point = match.Position;
        Vector3 forward = match.Facing * Vector3.forward;
        Vector3 right = match.Facing * Vector3.right * 0.09f;
        Vector3 up = match.Facing * Vector3.up * 0.09f;
        WorldLine(point - right, point + right, LinkColor, 3f);
        WorldLine(point - up, point + up, LinkColor, 3f);
        WorldLine(point - forward * 0.28f, point + forward * 0.28f, LinkColor, 3f);
        WorldLine(point - forward * 0.28f, point - forward * 0.18f + up, LinkColor, 2f);
        WorldLine(point + forward * 0.28f, point + forward * 0.18f + up, LinkColor, 2f);
        WorldLabel(point + up * 2.5f, $"Connector matched · {projection.ModuleName(draft.Modules[match.TargetId])}", LinkColor);
    }

    private void Box(Bounds bounds, Pose pose, Vector3 scale, Color color, float width)
    {
        for (int start = 0; start < 8; start++)
        {
            for (int bit = 1; bit <= 4; bit *= 2)
            {
                if ((start & bit) != 0) continue;
                WorldLine(Corner(start), Corner(start | bit), color, width);
            }
        }

        Vector3 Corner(int bits)
        {
            Vector3 direction = new((bits & 1) == 0 ? -1f : 1f, (bits & 2) == 0 ? -1f : 1f, (bits & 4) == 0 ? -1f : 1f);
            Vector3 local = bounds.center + Vector3.Scale(bounds.extents, direction);
            return pose.position + pose.rotation * Vector3.Scale(local, scale);
        }
    }

    private float HandleSize(Vector3 center)
    {
        float depth = Vector3.Dot(center + origin - camera.transform.position, camera.transform.forward);
        float halfHeight = camera.orthographic ? camera.orthographicSize :
            depth * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        return Mathf.Max(0.15f, 168f * halfHeight / Mathf.Max(1, camera.pixelHeight));
    }

    private bool IsRingVisible(Vector3 axis) =>
        !camera.orthographic || Mathf.Abs(Vector3.Dot(camera.transform.forward, axis)) > 0.01f;

    private static Vector3 RingPoint(Vector3 center, Quaternion axes, float size, int axis, int step)
    {
        float angle = step * (2f * Mathf.PI / CircleSegments);
        Vector3 radial = Axes[(axis + 1) % 3] * Mathf.Cos(angle) + Axes[(axis + 2) % 3] * Mathf.Sin(angle);
        return center + size * (axes * radial);
    }

    private void DrawHandles(Vector3 center, Quaternion axes, bool move)
    {
        float size = HandleSize(center);
        for (int index = 0; index < Axes.Length; index++)
        {
            Vector3 axis = axes * Axes[index];
            if (!move && !IsRingVisible(axis)) continue;
            Color color = AxisColors[index];
            float width = transformGesture.AxisIndex == index ? 4f : 2f;
            if (move)
            {
                DrawAxisArrow(center, axis * size, color, width);
                continue;
            }
            for (int step = 0; step < CircleSegments; step++)
                WorldLine(RingPoint(center, axes, size, index, step), RingPoint(center, axes, size, index, step + 1), color, width);
        }
    }

    private void DrawAxisArrow(Vector3 center, Vector3 arm, Color color, float width)
    {
        if (!ProjectArrow(center, arm, out Vector2 origin, out Vector2 tip)) return;
        Vector2 delta = tip - origin;
        Vector2 direction = delta.normalized;
        Vector2 side = new(-direction.y, direction.x);
        Vector2 shoulder = tip - direction * Mathf.Min(13f, delta.magnitude * 0.45f);
        Line(origin, shoulder, Color.black, width + 2f);
        Line(origin, shoulder, color, width);
        for (int offset = -5; offset <= 5; offset += 2)
            Line(shoulder + side * offset, tip, color, 2f);
    }

    private bool ProjectArrow(Vector3 center, Vector3 arm, out Vector2 origin, out Vector2 tip)
    {
        bool originVisible = Project(center, out origin);
        return Project(center + arm, out tip) && originVisible && (tip - origin).sqrMagnitude >= 100f;
    }

    /// <summary>
    /// Pick the nearest projected handle within ten GUI pixels. Use the same size and ring
    /// segments as drawing, and skip the inner part of each move axis where they meet.
    /// </summary>
    internal bool TryHandle(Vector3 center, Quaternion axes, Vector2 pointer, bool move, out int axisIndex)
    {
        float nearest = 10f * 10f;
        float size = HandleSize(center);
        axisIndex = -1;
        for (int index = 0; index < Axes.Length; index++)
        {
            Vector3 axis = axes * Axes[index];
            if (!move && !IsRingVisible(axis)) continue;
            if (move)
            {
                if (!ProjectArrow(center, axis * size, out Vector2 origin, out Vector2 tip)) continue;
                float distance = SegmentDistance(Vector2.Lerp(origin, tip, 0.28f), tip, pointer);
                if (distance >= nearest) continue;
                nearest = distance;
                axisIndex = index;
                continue;
            }
            for (int step = 0; step < CircleSegments; step++)
            {
                float distance = ScreenDistance(RingPoint(center, axes, size, index, step),
                    RingPoint(center, axes, size, index, step + 1), pointer);
                if (distance >= nearest) continue;
                nearest = distance;
                axisIndex = index;
            }
        }
        return axisIndex >= 0;
    }

    private float ScreenDistance(Vector3 start, Vector3 end, Vector2 pointer)
    {
        if (!Project(start, out Vector2 a) || !Project(end, out Vector2 b)) return float.PositiveInfinity;
        return SegmentDistance(a, b, pointer);
    }

    private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 pointer)
    {
        Vector2 segment = b - a;
        if (segment.sqrMagnitude < 0.01f) return float.PositiveInfinity;
        float fraction = Mathf.Clamp01(Vector2.Dot(pointer - a, segment) / segment.sqrMagnitude);
        return (pointer - a - segment * fraction).sqrMagnitude;
    }

    private bool Project(Vector3 stationPoint, out Vector2 point)
    {
        Vector3 screen = camera.WorldToScreenPoint(stationPoint + origin);
        point = new Vector2(screen.x, Screen.height - screen.y);
        return screen.z >= camera.nearClipPlane && screen.z <= camera.farClipPlane;
    }

    private void WorldLine(Vector3 start, Vector3 end, Color color, float width)
    {
        if (Project(start, out Vector2 a) && Project(end, out Vector2 b)) Line(a, b, color, width);
    }

    private void WorldLabel(Vector3 origin, string text, Color color)
    {
        if (worldLabelStyle is not { } labelStyle || !Project(origin, out Vector2 point) || !viewport.Contains(point)) return;
        WorldLabelContent.text = text;
        float width = Mathf.Min(Mathf.Ceil(labelStyle.CalcSize(WorldLabelContent).x) + 4f, viewport.xMax - point.x - 3f);
        if (width <= 0f) return;
        Rect label = new(point.x + 3f, point.y - 8f, width, 16f);
        Workspace.FillRect(label, new Color32(19, 19, 19, 223));
        Color old = GUI.contentColor;
        GUI.contentColor = new Color(color.r, color.g, color.b);
        GUI.Label(label, WorldLabelContent, labelStyle);
        GUI.contentColor = old;
    }

    internal static void Line(Vector2 a, Vector2 b, Color color, float width)
    {
        Vector2 delta = b - a;
        if (delta.sqrMagnitude < 0.01f) return;
        Matrix4x4 matrix = GUI.matrix;
        Color old = GUI.color;
        GUI.color = color;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
        GUI.DrawTexture(new Rect(a.x, a.y - width / 2f, delta.magnitude, width), Texture2D.whiteTexture);
        GUI.matrix = matrix;
        GUI.color = old;
    }
}
