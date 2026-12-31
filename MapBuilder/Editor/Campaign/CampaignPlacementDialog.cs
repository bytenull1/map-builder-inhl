using System;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed class CampaignPlacementDialog(GameManager game)
{
    internal readonly record struct Styles(GUIStyle ButtonLabel, GUIStyle Button, GUIStyle WrappedLabel, GUIStyle WorldLabel);

    private static readonly Color MapOccupied = new(0.9f, 0.41f, 0.31f, 0.78f);
    private static readonly Color MapReserved = new(0.81f, 0.57f, 0.28f, 0.60f);
    private static readonly Color MapCustom = new(0.72f, 0.59f, 0.96f);
    private Vector2 mapCenter;
    private Vector2? mapSelection;
    private float mapSpan;
    private Bounds mapFootprint;
    private CampaignPlacement.MapArea[] mapAreas = [];

    private string destinationName = "";
    private string campaignYaw = "0";
    private bool campaignGlobal;
    private StationModule dock = null!; // The dialog initializes the selected dock before drawing.
    private float yawHoldNext;

    internal Guid AirlockId => dock.Id;
    internal bool Global => campaignGlobal;
    internal string DestinationName => destinationName.Trim();
    internal Vector2? SelectedPosition => mapSelection;
    internal bool TryYaw(out float yaw) => EditorFields.TryNumber(campaignYaw, out yaw);
    internal void Close() => mapAreas = [];

    private Vector2 ShipMapPoint => CampaignFlightMap.ShipPosition(game);

    internal void Initialize(StationModule dock, StationDraft draft, Func<string, StockGeometry?> resolveGeometry)
    {
        this.dock = dock;
        destinationName = new string(draft.Name.Replace(' ', '-').Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').Take(48).ToArray());
        mapSelection = null;
        mapAreas = CampaignFlightMap.ReadMap(game);
        mapFootprint = StationGeometryBounds.Footprint(draft, resolveGeometry);
        CenterCampaignMap(overview: true);
        campaignYaw = "0";
        campaignGlobal = false;
    }

    private void CenterCampaignMap(bool overview)
    {
        mapCenter = overview ? Vector2.zero : mapSelection ?? ShipMapPoint;
        mapSpan = 500f;
        if (!overview) return;
        mapSpan = Mathf.Max(1200f, ShipMapPoint.magnitude * 1.15f);
        foreach (var area in mapAreas)
            mapSpan = Mathf.Max(mapSpan, (Mathf.Max(area.Center.magnitude, Mathf.Abs(area.SpawnOrigin.z)) + area.Radius) * 1.1f);
    }

    internal void Draw(float height, Styles styles, DrawPanelTextField textField,
        Action<string, Action, bool> button, Action place, Action clearStatus)
    {
        bool validYaw = TryYaw(out float yaw);
        float normalizedYaw = validYaw ? Mathf.Repeat(yaw + 180f, 360f) - 180f : 0f;
        void SetYaw(float degrees)
        {
            float wrapped = Mathf.Repeat(degrees + 180f, 360f) - 180f;
            if (Mathf.Approximately(wrapped, -180f)) wrapped = 180f;
            yaw = Mathf.Round(wrapped);
            validYaw = true;
            campaignYaw = yaw.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            GUI.FocusControl(null);
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Destination name", styles.ButtonLabel);
        destinationName = textField("CampaignName", destinationName, GUILayout.MinWidth(70f));
        button("Overview", () => CenterCampaignMap(overview: true), true);
        button("Zoom in", () => CenterCampaignMap(overview: false), true);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Yaw (°)", styles.ButtonLabel, GUILayout.Width(52f));
        if (GUILayout.RepeatButton("◀", styles.Button, GUILayout.Width(28f)) && Time.unscaledTime >= yawHoldNext)
        {
            SetYaw(normalizedYaw - 5f);
            yawHoldNext = Time.unscaledTime + 0.05f;
        }
        float sliderYaw = GUILayout.HorizontalSlider(normalizedYaw, -180f, 180f, GUILayout.MinWidth(90f));
        if (Mathf.Abs(sliderYaw - normalizedYaw) > 0.25f) SetYaw(sliderYaw);
        if (GUILayout.RepeatButton("▶", styles.Button, GUILayout.Width(28f)) && Time.unscaledTime >= yawHoldNext)
        {
            SetYaw(normalizedYaw + 5f);
            yawHoldNext = Time.unscaledTime + 0.05f;
        }
        campaignYaw = textField("CampaignYaw", campaignYaw, GUILayout.Width(54f));
        validYaw = TryYaw(out yaw);
        GUILayout.EndHorizontal();

        GUILayout.Label("Click to place · Shift+drag or middle-drag to rotate · Scroll to zoom · Right-drag to pan", styles.WrappedLabel);
        Rect rect = GUILayoutUtility.GetRect(1f, Mathf.Max(90f, height - 318f), GUILayout.ExpandWidth(true));
        float radius = CampaignFlightMap.Radius(dock, mapFootprint);
        float scale = Mathf.Min(rect.width, rect.height) / (2f * mapSpan);
        Vector2 ToScreen(Vector2 point) => rect.size * 0.5f + Vector2.Scale(point - mapCenter, new Vector2(scale, -scale));
        Vector2 ToMap(Vector2 point) => mapCenter + Vector2.Scale(point - rect.center, new Vector2(1f, -1f)) / scale;

        Event current = Event.current;
        Vector2 mouse = current.mousePosition;
        if (rect.Contains(mouse) && scale > 0f)
        {
            if (current.type == EventType.MouseDown && current.button == 0 && !current.shift)
            {
                mapSelection = ToMap(mouse);
                clearStatus();
                GUI.FocusControl(null);
                current.Use();
            }
            else if (mapSelection is { } sel &&
                ((current.type is EventType.MouseDown or EventType.MouseDrag && current.button == 2) ||
                 (current.type is EventType.MouseDown or EventType.MouseDrag && current.button == 0 && current.shift)))
            {
                Vector2 aim = ToMap(mouse) - sel;
                if (aim.sqrMagnitude > 0.001f)
                {
                    // Aim the dock's outward +Z direction toward the cursor on the map (Map X = -world X, Map Y = -world Z).
                    Vector3 desiredWorld = new(-aim.x, 0f, -aim.y);
                    float desiredAngle = Mathf.Atan2(desiredWorld.x, desiredWorld.z) * Mathf.Rad2Deg;
                    float dockAngle = Mathf.Atan2(dock.Pose.forward.x, dock.Pose.forward.z) * Mathf.Rad2Deg;
                    SetYaw(desiredAngle - dockAngle);
                }
                current.Use();
            }
            else if (current.type == EventType.ScrollWheel)
            {
                Vector2 pivot = ToMap(mouse);
                float oldSpan = mapSpan;
                mapSpan = Mathf.Clamp(mapSpan * Mathf.Pow(1.15f, current.delta.y), 25f, 1000000f);
                mapCenter = pivot + (mapCenter - pivot) * (mapSpan / oldSpan);
                current.Use();
            }
            else if (current.type == EventType.MouseDrag && current.button == 1)
            {
                mapCenter -= Vector2.Scale(current.delta, new Vector2(1f, -1f)) / scale;
                current.Use();
            }
        }

        string? problem = mapSelection is not { } selected ? "Click the map to select a location." :
            !validYaw ? "Enter a finite station yaw in degrees." :
            CampaignFlightMap.PlacementProblem(game, destinationName.Trim(), selected, radius, mapAreas);
        if (current.type == EventType.Repaint)
        {
            Rect mapBounds = new(Vector2.zero, rect.size);
            GUI.BeginGroup(rect);
            Workspace.FillRect(mapBounds, new Color(0.05f, 0.07f, 0.09f));
            foreach (var area in mapAreas)
            {
                if (area.RandomAngle > 0f)
                {
                    float span = Mathf.Min(Mathf.PI, Mathf.PI * area.RandomAngle);
                    for (int ring = -1; ring <= 1; ring++)
                    {
                        float offset = ring * area.Radius;
                        float orbit = Mathf.Max(0f, Mathf.Abs(area.SpawnOrigin.z) + offset);
                        Vector2 last = ToScreen(CampaignFlightMap.SpawnPoint(orbit, -span));
                        for (int index = 1; index <= 144; index++)
                        {
                            Vector2 point = ToScreen(CampaignFlightMap.SpawnPoint(orbit, Mathf.Lerp(-span, span, index / 144f)));
                            MapLine(last, point, MapReserved, 1.5f, mapBounds);
                            last = point;
                        }
                    }
                }
                Vector2 center = ToScreen(area.Center);
                Circle(center, Mathf.Max(3f, area.Radius * scale), MapOccupied, mapBounds);
                Mark(center, area.Name, area.Custom ? MapCustom : Color.white, styles.WorldLabel);
            }
            Mark(ToScreen(ShipMapPoint), "Ship", Workspace.AccentColor, styles.WorldLabel, labelOffset: -15f);
            if (mapSelection is { } position) DrawSelection(position, mapBounds);
            GUI.EndGroup();
        }

        GUILayout.Label("Blue ship · White stock · Purple custom · Red occupied · Amber stock spawn area", styles.WrappedLabel);
        GUILayout.Label(mapSelection is { } coordinates ? $"X {coordinates.x:F1}   Y {coordinates.y:F1}   ·   View ±{mapSpan:F0}" :
            $"View ±{mapSpan:F0}", styles.WrappedLabel);
        Color previous = GUI.contentColor;
        if (problem != null && mapSelection.HasValue) GUI.contentColor = ViewportGuides.MissingColor;
        GUILayout.Label(problem ?? "Location available. Save the campaign to keep the station.", styles.WrappedLabel);
        GUI.contentColor = previous;
        campaignGlobal = GUILayout.Toggle(campaignGlobal, "Also place in all new campaigns");
        button("Place station", place, problem == null);

        void DrawSelection(Vector2 position, Rect bounds)
        {
            Color color = problem == null ? Workspace.AccentColor : MapOccupied;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector2 At(Vector3 local) => ToScreen(position + CampaignFlightMap.MapPoint(rotation * local));
            Vector3 min = mapFootprint.min;
            Vector3 max = mapFootprint.max;
            Vector2 a = At(new Vector3(min.x, 0f, min.z));
            Vector2 b = At(new Vector3(max.x, 0f, min.z));
            Vector2 c = At(new Vector3(max.x, 0f, max.z));
            Vector2 d = At(new Vector3(min.x, 0f, max.z));
            MapLine(a, b, color, 2f, bounds);
            MapLine(b, c, color, 2f, bounds);
            MapLine(c, d, color, 2f, bounds);
            MapLine(d, a, color, 2f, bounds);
            Vector2 origin = ToScreen(position);
            Circle(origin, radius * scale, color, bounds);
            Vector2 collar = At(dock.Pose.position + dock.Pose.forward * StockCatalog.DockOutsideOffset);
            Vector2 direction = (At(dock.Pose.position + dock.Pose.forward * 10f) - collar).normalized;
            Vector2 approach = collar + direction * Mathf.Max(20f, 20f * scale);
            MapLine(collar, approach, color, 2f, bounds);
            Vector2 side = new(-direction.y, direction.x);
            MapLine(collar, collar + direction * 7f + side * 4f, color, 2f, bounds);
            MapLine(collar, collar + direction * 7f - side * 4f, color, 2f, bounds);
            Mark(approach, "Dock approach", color, styles.WorldLabel);
        }
    }

    private static void Circle(Vector2 center, float radius, Color color, Rect bounds)
    {
        Vector2 last = center + new Vector2(radius, 0f);
        for (int index = 1; index <= 64; index++)
        {
            float angle = index * (2f * Mathf.PI / 64f);
            Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            MapLine(last, point, color, 1.5f, bounds);
            last = point;
        }
    }

    private static void MapLine(Vector2 start, Vector2 end, Color color, float width, Rect bounds)
    {
        // Rotated IMGUI strips can paint outside a GUI group. Clip the segment before drawing it.
        Vector2 delta = end - start;
        float first = 0f;
        float last = 1f;
        float padding = width;
        if (ClipAxis(start.x, delta.x, bounds.xMin + padding, bounds.xMax - padding) &&
            ClipAxis(start.y, delta.y, bounds.yMin + padding, bounds.yMax - padding))
            ViewportGuides.Line(start + delta * first, start + delta * last, color, width);

        bool ClipAxis(float origin, float travel, float low, float high)
        {
            if (Mathf.Abs(travel) < 0.0001f) return origin >= low && origin <= high;
            float a = (low - origin) / travel;
            float b = (high - origin) / travel;
            first = Mathf.Max(first, Mathf.Min(a, b));
            last = Mathf.Min(last, Mathf.Max(a, b));
            return first <= last;
        }
    }

    private static void Mark(Vector2 point, string label, Color color, GUIStyle style, float labelOffset = 0f)
    {
        Workspace.FillRect(new Rect(point.x - 3f, point.y - 3f, 6f, 6f), color);
        Color old = GUI.contentColor;
        GUI.contentColor = color;
        GUI.Label(new Rect(point.x + 5f, point.y - 11f + labelOffset, 180f, 22f), label, style);
        GUI.contentColor = old;
    }
}
