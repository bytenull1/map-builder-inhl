using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>Inactive sources from the loaded scene, captured before saved poses and room state are applied.</summary>
internal static class StockStationDefaults
{
    internal sealed record Station(Transform Content, Transform Collar, Room[] Rooms);

    private static readonly Dictionary<SpaceStation, Station> Stations = [];
    private static readonly Dictionary<Transform, Transform> Copies = [];
    private static readonly Dictionary<string, Transform> Sources = new(StringComparer.Ordinal);
    private static readonly List<Mesh> LocalMeshes = [];
    private static Scene scene;
    private static Scene gameScene;

    internal static Station? Find(SpaceStation station) => Stations.GetValueOrDefault(station);
    internal static Transform? Find(Scene owner, string path)
    {
        if (owner != gameScene || path.StartsWith("Resources:", StringComparison.Ordinal)) return null;
        if (Sources.TryGetValue(path, out Transform? exact)) return exact;
        return Sources.TryGetValue(NormalizePath(path), out Transform? normalized) ? normalized : null;
    }

    internal static string NormalizePath(string path)
    {
        string[] segments = path.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i];
            int bracket = segment.LastIndexOf('[');
            if (bracket > 0 && segment.EndsWith("]", StringComparison.Ordinal) &&
                int.TryParse(segment[(bracket + 1)..^1], out int ordinal) && ordinal >= 0)
            {
                segments[i] = $"{Uri.EscapeDataString(segment[..bracket])}[{ordinal}]";
            }
            else
            {
                segments[i] = $"{Uri.EscapeDataString(segment)}[0]";
            }
        }
        return string.Join("/", segments);
    }
    internal static bool Contains(Transform source) => scene.IsValid() && source.gameObject.scene == scene;
    internal static Transform? CopyOf(Transform source) => Copies.GetValueOrDefault(source);

    internal static void Capture(GameManager game, ManualLogSource? log)
    {
        Clear();
        gameScene = game.gameObject.scene;
        scene = SceneManager.CreateScene("Map Builder stock sources");
        var root = new GameObject("Stock station sources");
        root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, scene);
        var batches = new StockStaticBatches(LocalMeshes, log);
        foreach (Transform destination in game.WorldObjects)
        {
            if (!destination.TryGetComponent(out SpaceStation station) || station is CampaignStation ||
                station.ContentParent == null || station.Docker == null) continue;
            Transform original = station.ContentParent.transform;
            string path = StockStationSource.ScenePath(original);
            Transform copy = Object.Instantiate(original.gameObject, root.transform, false).transform;
            copy.name = original.name;
            Index(original, copy, path, batches);
            Transform? collar = CopyOf(station.Docker.transform);
            if (collar == null) continue;
            Room[] rooms = station.Rooms.Where(room => room != null && CopyOf(room.transform) != null)
                .Select(room => Copies[room.transform].GetComponent<Room>()).ToArray();
            Stations.Add(station, new Station(copy, collar, rooms));
        }
        if (LocalMeshes.Count != 0)
            log?.LogInfo($"[assets] Restored {LocalMeshes.Count} object-local meshes from stock station batches.");
    }

    private static void Index(Transform original, Transform copy, string path, StockStaticBatches batches)
    {
        Sources.Add(path, copy);
        Copies.Add(original, copy);
        batches.RestoreMesh(original, copy, path);
        // Native inventory restoration enumerates inactive equipment and chips across loaded scenes.
        // Keep the templates out of global searches while retaining local component references.
        foreach (Component component in copy.GetComponents<Component>())
        {
            if (component != null && component is not Transform) component.hideFlags |= HideFlags.DontSave;
        }
        for (int index = 0; index < original.childCount; index++)
        {
            Transform child = original.GetChild(index);
            Index(child, copy.GetChild(index), path + "/" + StockStationSource.SceneSegment(child), batches);
        }
    }

    internal static void Clear()
    {
        foreach (Transform copy in Copies.Values)
        {
            if (copy == null) continue;
            foreach (Component component in copy.GetComponents<Component>())
            {
                if (component != null && component is not Transform) component.hideFlags &= ~HideFlags.DontSave;
            }
        }
        Stations.Clear();
        Copies.Clear();
        Sources.Clear();
        foreach (Mesh mesh in LocalMeshes) Object.Destroy(mesh);
        LocalMeshes.Clear();
        if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
        scene = default;
        gameScene = default;
    }
}
