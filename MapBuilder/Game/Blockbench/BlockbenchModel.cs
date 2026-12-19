using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapBuilder;

/// <summary>Reads the static geometry and UVs of a Blockbench project.</summary>
internal sealed class BlockbenchModel
{
    private const float UnitsPerMetre = 100f;
    private readonly JObject project;
    private readonly JArray textures;
    private readonly Vector2 projectUvSize;
    private readonly Func<JObject, bool>? include;
    private readonly bool omitHiddenFaces;
    private readonly List<Vector3> vertices = [];
    private readonly List<Vector3> normals = [];
    private readonly List<Vector2> uvs = [];
    private readonly Dictionary<int, List<int>> triangles = [];

    private BlockbenchModel(JObject project, Func<JObject, bool>? include, bool omitHiddenFaces)
    {
        this.project = project;
        this.include = include;
        this.omitHiddenFaces = omitHiddenFaces;
        textures = project["textures"] as JArray ?? [];
        projectUvSize = new Vector2(Number(project["resolution"]?["width"], 16f), Number(project["resolution"]?["height"], 16f));
    }

    internal static (Mesh Mesh, string?[] Images, Vector3 Pivot) Read(JObject project, string name,
        Func<JObject, bool>? include = null, Vector3? pivot = null, bool omitHiddenFaces = false)
    {
        var model = new BlockbenchModel(project, include, omitHiddenFaces);
        model.ReadElements();
        if (model.triangles.Count == 0) throw new InvalidDataException("The model has no visible cube or mesh faces.");
        return model.Build(name, pivot);
    }

    private void ReadElements()
    {
        if (project["meta"]?["format_version"]?.Type != JTokenType.String || project["elements"] is not JArray elements)
            throw new InvalidDataException("Expected a Blockbench project with an elements array.");
        Dictionary<string, JObject> groups = ByUuid(project["groups"] as JArray ?? []);
        Dictionary<string, JObject> byUuid = ByUuid(elements);
        var visited = new HashSet<JObject>();
        Walk(project["outliner"] as JArray ?? [], Matrix4x4.identity, Vector3.zero, visible: true);
        foreach (JObject element in elements.OfType<JObject>())
            if (visited.Add(element)) ReadElement(element, Matrix4x4.identity, Vector3.zero, visible: true);

        void Walk(JArray children, Matrix4x4 parent, Vector3 parentOrigin, bool visible)
        {
            foreach (JToken child in children)
            {
                if (child is JObject node && node["children"] is JArray nested)
                {
                    JObject group = groups.TryGetValue((string?)node["uuid"] ?? "", out var saved) ? saved : node;
                    Vector3 origin = Vec(group["origin"]);
                    Walk(nested, parent * Local(group, origin - parentOrigin), origin, visible && IsVisible(group));
                }
                else if ((child.Type == JTokenType.String ? (string?)child : (string?)child["uuid"]) is { } uuid &&
                    byUuid.TryGetValue(uuid, out var element) && visited.Add(element))
                    ReadElement(element, parent, parentOrigin, visible);
            }
        }
    }

    private static Dictionary<string, JObject> ByUuid(JArray nodes)
    {
        var result = new Dictionary<string, JObject>(StringComparer.Ordinal);
        foreach (JObject node in nodes.OfType<JObject>())
        {
            if ((string?)node["uuid"] is { } id && !result.TryAdd(id, node))
                throw new InvalidDataException($"Duplicate Blockbench node ID '{id}'.");
        }
        return result;
    }

    private static bool IsVisible(JObject node) => (bool?)node["visibility"] != false && (bool?)node["export"] != false;

    private void ReadElement(JObject element, Matrix4x4 parent, Vector3 parentOrigin, bool visible)
    {
        if (!visible || !IsVisible(element) || include?.Invoke(element) == false) return;
        Vector3 origin = Vec(element["origin"]);
        Matrix4x4 matrix = parent * Local(element, origin - parentOrigin);
        switch ((string?)element["type"] ?? "cube")
        {
            case "cube": AddCube(element, matrix, origin); break;
            case "mesh": AddMesh(element, matrix); break;
        }
    }

    private static Matrix4x4 Local(JObject node, Vector3 position)
    {
        Vector3 angles = Vec(node["rotation"]);
        Quaternion rotation = Quaternion.AngleAxis(angles.z, Vector3.forward) *
            Quaternion.AngleAxis(angles.y, Vector3.up) * Quaternion.AngleAxis(angles.x, Vector3.right);
        return Matrix4x4.TRS(position, rotation, Vector3.one);
    }

    private static readonly string[] CubeFaces = ["north", "south", "east", "west", "up", "down"];

    private void AddCube(JObject cube, Matrix4x4 matrix, Vector3 origin)
    {
        Vector3 from = Vec(cube["from"]), to = Vec(cube["to"]);
        Vector3 inflate = Vector3.one * Number(cube["inflate"]);
        Vector3 a = from - origin - inflate, b = to - origin + inflate;
        Vector3 size = to - from;
        bool boxUv = (bool?)cube["box_uv"] ?? (bool?)project["meta"]?["box_uv"] ?? false;
        bool mirrored = (bool?)cube["mirror_uv"] == true;
        Vector2 uvOffset = Vec2(cube["uv_offset"]);
        JObject? faces = cube["faces"] as JObject;
        foreach (string faceName in CubeFaces)
        {
            JToken? face = faces?[faceName];
            if ((faces != null && face == null) || face?["texture"]?.Type == JTokenType.Null) continue;
            int texture = TextureIndex(face?["texture"]);
            Vector3[] points = faceName switch
            {
                "north" => [new(b.x, b.y, a.z), new(a.x, b.y, a.z), new(a.x, a.y, a.z), new(b.x, a.y, a.z)],
                "south" => [new(a.x, b.y, b.z), new(b.x, b.y, b.z), new(b.x, a.y, b.z), new(a.x, a.y, b.z)],
                "east" => [new(b.x, b.y, b.z), new(b.x, b.y, a.z), new(b.x, a.y, a.z), new(b.x, a.y, b.z)],
                "west" => [new(a.x, b.y, a.z), new(a.x, b.y, b.z), new(a.x, a.y, b.z), new(a.x, a.y, a.z)],
                "up" => [new(a.x, b.y, a.z), new(b.x, b.y, a.z), new(b.x, b.y, b.z), new(a.x, b.y, b.z)],
                _ => [new(a.x, a.y, b.z), new(b.x, a.y, b.z), new(b.x, a.y, a.z), new(a.x, a.y, a.z)]
            };
            Vector4 rect = boxUv ? BoxUv(faceName, size, uvOffset, mirrored) :
                new(Number(face?["uv"]?[0]), Number(face?["uv"]?[1]), Number(face?["uv"]?[2]), Number(face?["uv"]?[3]));
            Vector2[] uv = [new(rect.x, rect.y), new(rect.z, rect.y), new(rect.z, rect.w), new(rect.x, rect.w)];
            int turns = ((int)Number(face?["rotation"]) / 90 % 4 + 4) % 4;
            Vector3[] corners = Array.ConvertAll(points, point => InMetres(matrix.MultiplyPoint3x4(point)));
            // Cube corners run clockwise before the Z reflection. The top and bottom use their own UV orientation.
            AddFace(corners, [uv[(-turns + 4) % 4], uv[(1 - turns + 4) % 4],
                uv[(2 - turns + 4) % 4], uv[(3 - turns + 4) % 4]], texture, reverse: false, IsHidden(face));
        }
    }

    private static Vector4 BoxUv(string face, Vector3 size, Vector2 offset, bool mirror)
    {
        float x = size.x, y = size.y, z = size.z;
        if (mirror) face = face switch { "east" => "west", "west" => "east", _ => face };
        Vector4 uv = face switch
        {
            "east" => new(0f, z, z, z + y),
            "west" => new(z + x, z, 2f * z + x, z + y),
            "up" => new(z + x, z, z, 0f),
            "down" => new(z + 2f * x, 0f, z + x, z),
            "south" => new(2f * z + x, z, 2f * z + 2f * x, z + y),
            _ => new(z, z, z + x, z + y)
        };
        if (mirror) (uv.x, uv.z) = (uv.z, uv.x);
        return uv + new Vector4(offset.x, offset.y, offset.x, offset.y);
    }

    private void AddMesh(JObject element, Matrix4x4 matrix)
    {
        if (element["vertices"] is not JObject points || element["faces"] is not JObject faces)
            throw new InvalidDataException("A mesh element is missing its vertices or faces.");
        Dictionary<string, Vector3> positions = points.Properties().ToDictionary(point => point.Name,
            point => InMetres(matrix.MultiplyPoint3x4(Vec(point.Value))), StringComparer.Ordinal);
        bool smooth = (string?)element["shading"] == "smooth";
        var averages = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var pending = new List<(int Index, string Key)>();
        foreach (JObject face in faces.PropertyValues().OfType<JObject>())
        {
            if (face["vertices"] is not JArray keys || keys.Count < 3) continue;
            if (keys.Count > 4) throw new InvalidDataException("Mesh faces must be triangles or quads.");
            string[] ids = keys.Values<string>().OfType<string>().ToArray();
            if (ids.Length != keys.Count || ids.Any(key => !positions.ContainsKey(key)))
                throw new InvalidDataException("A mesh face refers to an unknown vertex.");
            if (ids.Length == 4) OrderQuad(ids, positions);
            int first = vertices.Count;
            Vector3 normal = AddFace(Array.ConvertAll(ids, id => positions[id]),
                Array.ConvertAll(ids, id => Vec2(face["uv"]?[id])), TextureIndex(face["texture"]),
                reverse: true, IsHidden(face));
            if (!smooth || vertices.Count == first) continue;
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                averages.TryGetValue(id, out Vector3 previous);
                averages[id] = previous + normal;
                pending.Add((first + i, id));
            }
        }
        foreach (var (index, key) in pending) normals[index] = Unit(averages[key], normals[index]);
    }

    private static void OrderQuad(string[] ids, Dictionary<string, Vector3> points)
    {
        Vector3 a = points[ids[0]], b = points[ids[1]], c = points[ids[2]], d = points[ids[3]];
        // A quad may store its vertices out of perimeter order.
        if (Opposite(b, c, a, d)) (ids[0], ids[1], ids[2]) = (ids[2], ids[0], ids[1]);
        else if (Opposite(a, b, c, d)) (ids[1], ids[2]) = (ids[2], ids[1]);

        static bool Opposite(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
            Vector3.Dot(Vector3.Cross(b - a, c - a), Vector3.Cross(b - a, d - a)) < 0f;
    }

    private bool IsHidden(JToken? face) =>
        omitHiddenFaces && face?["mapBuilderHidden"] is JValue { Value: true };

    private Vector3 AddFace(Vector3[] corners, Vector2[] uv, int texture, bool reverse, bool hidden)
    {
        Vector3 normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
        if (corners.Length == 4) normal += Vector3.Cross(corners[2] - corners[0], corners[3] - corners[0]);
        if (normal.sqrMagnitude <= 1e-20f) return Vector3.zero;
        if (vertices.Count + corners.Length > 1_000_000)
            throw new InvalidDataException("The imported mesh exceeds one million face vertices.");
        if (reverse) normal = -normal;
        Vector2 dimensions = UvSize(texture);
        int first = vertices.Count;
        for (int i = 0; i < corners.Length; i++)
        {
            vertices.Add(corners[i]);
            normals.Add(Unit(normal, Vector3.up));
            uvs.Add(new Vector2(uv[i].x / dimensions.x, 1f - uv[i].y / dimensions.y));
        }
        // Keep authored bounds and smooth normals when a face is omitted from rendering.
        if (hidden) return normal;
        if (!triangles.TryGetValue(texture, out var indices)) triangles.Add(texture, indices = []);
        for (int i = 1; i < corners.Length - 1; i++)
        {
            indices.Add(first);
            indices.Add(first + (reverse ? i + 1 : i));
            indices.Add(first + (reverse ? i : i + 1));
        }
        return normal;
    }

    private Vector2 UvSize(int index)
    {
        JToken? texture = index < 0 ? null : textures[index];
        Vector2 size = new(Number(texture?["uv_width"], projectUvSize.x), Number(texture?["uv_height"], projectUvSize.y));
        if (size.x <= 0f || size.y <= 0f) throw new InvalidDataException("Texture UV dimensions must be positive.");
        return size;
    }

    private int TextureIndex(JToken? value)
    {
        if (value == null || value.Type is JTokenType.Null or JTokenType.Boolean || textures.Count == 0) return -1;
        if (value.Type == JTokenType.Integer && (int)value >= 0 && (int)value < textures.Count) return (int)value;
        if (value.Type == JTokenType.String)
        {
            string key = ((string?)value ?? "").TrimStart('#');
            for (int i = 0; i < textures.Count; i++)
                if ((string?)textures[i]["uuid"] == key || (string?)textures[i]["id"] == key) return i;
            if (int.TryParse(key, out int index) && index >= 0 && index < textures.Count) return index;
        }
        throw new InvalidDataException($"A face refers to an unknown texture ({value}).");
    }

    private (Mesh, string?[], Vector3) Build(string name, Vector3? placementPivot)
    {
        Vector3 min = vertices[0], max = vertices[0];
        foreach (Vector3 point in vertices)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        Vector3 pivot = placementPivot ?? new Vector3((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f);
        for (int i = 0; i < vertices.Count; i++) vertices[i] -= pivot;
        string?[] images = triangles.Keys.Select(index => index < 0 ? null :
            (string?)textures[index]["source"] ?? throw new InvalidDataException("Embed the model's textures in Blockbench before importing.")).ToArray();

        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        try
        {
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = triangles.Count;
            int submesh = 0;
            foreach (List<int> indices in triangles.Values) mesh.SetTriangles(indices, submesh++, false);
            mesh.RecalculateBounds();
            return (mesh, images, pivot);
        }
        catch
        {
            UnityEngine.Object.Destroy(mesh);
            throw;
        }
    }

    private static float Number(JToken? token, float fallback = 0f)
    {
        if (token == null) return fallback;
        if (token.Type is JTokenType.Float or JTokenType.Integer && (float)token is var value &&
            float.IsFinite(value) && Mathf.Abs(value) <= 1_000_000f) return value;
        throw new InvalidDataException("Invalid Blockbench coordinate or texture dimension.");
    }

    private static Vector3 Vec(JToken? coordinates) =>
        new(Number(coordinates?[0]), Number(coordinates?[1]), Number(coordinates?[2]));

    private static Vector2 Vec2(JToken? coordinates) => new(Number(coordinates?[0]), Number(coordinates?[1]));

    internal static Vector3 InMetres(Vector3 point) => new Vector3(point.x, point.y, -point.z) / UnitsPerMetre;

    private static Vector3 Unit(Vector3 vector, Vector3 fallback)
    {
        float length = vector.magnitude;
        return length > 1e-10f ? vector / length : fallback;
    }
}
