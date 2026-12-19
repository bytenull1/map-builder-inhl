using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>Owns imported files and their shared Unity resources across game and workspace scenes.</summary>
internal sealed class BlockbenchAssets(string configDirectory, List<StockAsset> catalog, Transform owner, ManualLogSource log) : IDisposable
{
    private const string Extension = ".bbmodel";
    private const long MaxFileSize = 64L * 1024 * 1024;
    private readonly string directory = Path.Combine(configDirectory, "Assets");
    private readonly List<Object> resources = [];
    private readonly Dictionary<(string Image, bool PointFilter, bool RepeatV), Texture2D> textures = [];
    private readonly List<(Material Material, float Speed)> scrollingMaterials = [];

    internal void UpdateTextureOffsets(double time)
    {
        foreach (var (material, speed) in scrollingMaterials)
        {
            double phase = time * speed;
            material.SetTextureOffset("_BaseMap", new Vector2(0f, (float)(phase - Math.Floor(phase))));
        }
    }

    internal void Load()
    {
        Load(directory, fromPackage: false);
        LoadPackages();
    }

    internal int LoadPackages() => Load(Path.Combine(configDirectory, PrefabPackages.ModelDirectory), fromPackage: true);

    private int Load(string folder, bool fromPackage)
    {
        int failed = 0;
        foreach (string file in WorldPacks.Files(folder, Extension))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out Guid id)) continue;
            StockAsset? existing = catalog.FirstOrDefault(asset => asset.Id == $"{PrefabPackages.AssetPrefix}{id:N}");
            if (existing != null)
            {
                if (existing.FromPrefabPackage) existing.ArchivedPackageModel = false;
                continue;
            }
            try { Install(id, Read(file), "Blockbench model", fromPackage: fromPackage); }
            catch (Exception error)
            {
                failed++;
                log.LogWarning($"[assets] Could not load {Path.GetFileName(file)}: {error.Message}");
            }
        }
        return failed;
    }

    internal StockAsset Import(string source, string name, bool grabbable = false)
    {
        string path = source.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Enter a full file path ending in {Extension}.");
        JObject model = Read(path);
        if (!string.IsNullOrWhiteSpace(name)) model["name"] = name.Trim();
        model["mapBuilderGrabbable"] = grabbable;
        var id = Guid.NewGuid();
        return Install(id, model, Path.GetFileNameWithoutExtension(path), () =>
            StationFile.WriteJson(Path.Combine(directory, $"{id:N}{Extension}"), model, replace: false));
    }

    private StockAsset Install(Guid id, JObject model, string fallbackName, Action? save = null, bool fromPackage = false)
    {
        const int maxNameLength = 80;
        string name = ((string?)model["name"] ?? "").Trim();
        if (name.Length == 0) name = fallbackName;
        if (name.Length > maxNameLength) name = name[..maxNameLength];
        model["name"] = name;
        var staging = new List<Object>();
        var newTextures = new Dictionary<(string Image, bool PointFilter, bool RepeatV), Texture2D>();
        try
        {
            bool omitHiddenFaces = model["mapBuilderCullHiddenFaces"] is JValue { Value: true };
            var (mesh, images, pivot) = BlockbenchModel.Read(model, name, omitHiddenFaces: omitHiddenFaces);
            staging.Add(mesh);
            bool translucent = model["mapBuilderTranslucent"] is JValue { Value: true };
            bool pointFilter = model["mapBuilderPointFilter"] is JValue { Value: true };
            float scroll = 0f;
            if (model["mapBuilderTextureScrollY"] is JToken speed)
            {
                if (!translucent || speed.Type is not (JTokenType.Float or JTokenType.Integer) ||
                    !float.IsFinite(scroll = (float)speed) || Mathf.Abs(scroll) > 1f)
                    throw new InvalidDataException("Translucent texture scroll must be between -1 and 1 cycles per second.");
            }
            Shader shader = Shader.Find(translucent ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidDataException("The game shader for imported models is unavailable.");
            var textured = new Dictionary<string, Material>(StringComparer.Ordinal);
            Material? untextured = null;
            Material Finish(string? image)
            {
                if (image == null && untextured != null) return untextured;
                if (image != null && textured.TryGetValue(image, out Material existing)) return existing;
                var material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
                staging.Add(material);
                if (!translucent) material.SetFloat("_Smoothness", 0.15f);
                if (image != null)
                {
                    var key = (image, pointFilter, scroll != 0f);
                    if (!textures.TryGetValue(key, out Texture2D texture) &&
                        !newTextures.TryGetValue(key, out texture))
                    {
                        texture = Decode(image, name, staging);
                        if (pointFilter) texture.filterMode = FilterMode.Point;
                        if (scroll != 0f) texture.wrapModeV = TextureWrapMode.Repeat;
                        newTextures.Add(key, texture);
                    }
                    material.SetTexture("_BaseMap", texture);
                    if (translucent)
                    {
                        material.SetFloat("_Surface", 1f);
                        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                        material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        material.SetFloat("_ZWrite", 0f);
                        material.SetOverrideTag("RenderType", "Transparent");
                        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        material.SetShaderPassEnabled("ShadowCaster", false);
                        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    }
                    else
                    {
                        material.SetFloat("_AlphaClip", 1f);
                        material.EnableKeyword("_ALPHATEST_ON");
                        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    }
                    textured.Add(image, material);
                }
                else
                {
                    material.SetColor("_BaseColor", new Color(0.7f, 0.7f, 0.7f));
                    untextured = material;
                }
                return material;
            }
            bool grabbable = model["mapBuilderGrabbable"] is JValue { Value: true };
            BlockbenchCabinet? cabinet = null;
            if (model["mapBuilderCabinet"] is JObject definition)
            {
                if (grabbable) throw new InvalidDataException("Import a cabinet as Static.");
                cabinet = ReadCabinet(definition, model, name, pivot, Finish, staging, omitHiddenFaces);
            }
            var source = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            staging.Add(source);
            source.SetActive(false);
            source.transform.SetParent(owner, false);
            source.AddComponent<MeshFilter>().sharedMesh = mesh;
            source.AddComponent<MeshRenderer>().sharedMaterials = images.Select(Finish).ToArray();
            bool meshCollision = !grabbable && model["mapBuilderMeshCollision"] is JValue { Value: true };
            if (meshCollision)
            {
                Mesh collision = mesh;
                if (omitHiddenFaces)
                {
                    (collision, _, _) = BlockbenchModel.Read(model, name, pivot: pivot);
                    staging.Add(collision);
                }
                source.AddComponent<MeshCollider>().sharedMesh = collision;
            }
            var asset = new StockAsset
            {
                Id = $"{ImportedItemBindings.PrefabPrefix}{id:N}",
                Name = name,
                Source = $"{id:N}{Extension}",
                ImportedSource = source.transform,
                FromPrefabPackage = fromPackage,
                GrabbableImport = grabbable,
                BuildImportedCabinet = cabinet == null ? null : cabinet.Build,
                Category = cabinet == null ? StockCategory.Prop : StockCategory.Storage,
                Collision = meshCollision ? StockCollision.OpenMesh : StockCollision.BoundsBox,
                TileConnectors = false
            };
            save?.Invoke();
            foreach (var (key, texture) in newTextures) textures.Add(key, texture);
            if (scroll != 0f)
            {
                foreach (Material material in textured.Values) scrollingMaterials.Add((material, scroll));
            }
            resources.AddRange(staging);
            catalog.Add(asset);
            return asset;
        }
        catch
        {
            foreach (Object item in staging) Object.Destroy(item);
            throw;
        }
    }

    private static BlockbenchCabinet ReadCabinet(JObject definition, JObject model, string name, Vector3 pivot,
        Func<string?, Material> finish, List<Object> staging, bool omitHiddenFaces)
    {
        if (definition["leaves"] is not JArray leaves || leaves.Count is < 1 or > 4)
            throw new InvalidDataException("An imported cabinet needs one to four hinged leaves.");
        var prefixes = new List<string>();
        var moving = new List<BlockbenchCabinet.Leaf>();
        foreach (JToken leaf in leaves)
        {
            if (leaf is not JObject record || record["prefix"]?.Type != JTokenType.String ||
                (string?)record["prefix"] is not { Length: > 0 } prefix ||
                prefixes.Any(prior => prior.StartsWith(prefix, StringComparison.Ordinal) ||
                    prefix.StartsWith(prior, StringComparison.Ordinal)) ||
                record["openYaw"]?.Type is not (JTokenType.Float or JTokenType.Integer))
                throw new InvalidDataException("Cabinet leaves need distinct element-name prefixes and a signed opening angle.");
            float angle = (float)record["openYaw"]!; // The preceding check requires a numeric token.
            if (!(Mathf.Abs(angle) > 0f && Mathf.Abs(angle) <= 180f))
                throw new InvalidDataException("Cabinet leaves must open by up to 180 degrees.");
            prefixes.Add(prefix);
            moving.Add(new BlockbenchCabinet.Leaf(Surface(element => Matches(element, prefix)),
                Position(record["hinge"]), angle));
        }
        bool IsShell(JObject element) => !prefixes.Any(prefix => Matches(element, prefix));
        BlockbenchCabinet.Surface shell = Surface(IsShell);
        Mesh shellCollider = shell.Mesh;
        if (omitHiddenFaces)
        {
            (shellCollider, _, _) = BlockbenchModel.Read(model, name, IsShell, pivot);
            staging.Add(shellCollider);
        }
        return new BlockbenchCabinet(shell, shellCollider, moving.ToArray(), Position(definition["handle"]));

        static bool Matches(JObject element, string prefix) =>
            ((string?)element["name"])?.StartsWith(prefix, StringComparison.Ordinal) == true;

        Vector3 Position(JToken? value)
        {
            if (value is not JArray { Count: 3 } coordinates ||
                coordinates.Any(c => c.Type is not (JTokenType.Float or JTokenType.Integer)))
                throw new InvalidDataException("Cabinet hinges and handles need three Blockbench coordinates.");
            var point = new Vector3((float)coordinates[0], (float)coordinates[1], (float)coordinates[2]);
            if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z))
                throw new InvalidDataException("Cabinet positions must be finite.");
            return BlockbenchModel.InMetres(point) - pivot;
        }

        BlockbenchCabinet.Surface Surface(Func<JObject, bool> include)
        {
            var (mesh, images, _) = BlockbenchModel.Read(model, name, include, pivot, omitHiddenFaces);
            staging.Add(mesh);
            return new BlockbenchCabinet.Surface(mesh, images.Select(finish).ToArray());
        }
    }

    private static Texture2D Decode(string source, string name, List<Object> staging)
    {
        const string png = "data:image/png;base64,";
        const string jpeg = "data:image/jpeg;base64,";
        int start = source.StartsWith(png, StringComparison.OrdinalIgnoreCase) ? png.Length :
            source.StartsWith(jpeg, StringComparison.OrdinalIgnoreCase) ? jpeg.Length : 0;
        if (start == 0) throw new InvalidDataException("Embed the model's PNG or JPEG textures in Blockbench before importing.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(source[start..]); }
        catch (FormatException error) { throw new InvalidDataException("The embedded texture has invalid base64 data.", error); }
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true)
        {
            name = name,
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        staging.Add(texture);
        if (!texture.LoadImage(bytes, markNonReadable: true))
            throw new InvalidDataException("An embedded texture could not be decoded.");
        return texture;
    }

    private static JObject Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxFileSize) throw new InvalidDataException("Blockbench projects must be at most 64 MiB.");
        using var reader = new StreamReader(file);
        return StationFile.ReadJson(reader);
    }

    public void Dispose()
    {
        scrollingMaterials.Clear();
        textures.Clear();
        for (int i = resources.Count - 1; i >= 0; i--) Object.Destroy(resources[i]);
        resources.Clear();
    }
}
