using System;
using System.Collections.Generic;
using UnityEngine;
using BepInEx.Logging;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class AssetThumbnails(IReadOnlyList<StockAsset> catalog, ManualLogSource log,
    Func<string, GameObject> createChild, Func<StockAsset, StockGeometry?> resolveGeometry,
    Func<string, StockGeometry, Vector3, GameObject> createVisual) : IDisposable
{
    internal static readonly Color PreviewColor = new Color32(54, 54, 54, 255);
    private readonly Dictionary<string, RenderTexture> thumbnails = [];
    private readonly HashSet<string> attemptedThumbnails = [];
    private RenderTexture? preview;
    private string? previewId;
    private string? attemptedPreview;
    private Camera? thumbnailCamera;
    private Light? thumbnailLight;
    private int nextThumbnail;
    private int[]? matches;
    private int nextMatch;

    internal void Update(StockAsset selected, int[] matchingAssets)
    {
        RenderTexture? card = GetThumbnail(selected.Id);
        bool needsCard = attemptedThumbnails.Add(selected.Id);
        if (needsCard || (card != null && attemptedPreview != selected.Id))
        {
            attemptedPreview = selected.Id;
            previewId = null;
            RenderThumbnail(selected, selectedPreview: true);
            return;
        }
        // The browser replaces the index array whenever the filter or catalog changes.
        if (matches != matchingAssets)
        {
            matches = matchingAssets;
            nextMatch = 0;
        }
        while (nextMatch < matchingAssets.Length)
        {
            StockAsset visible = catalog[matchingAssets[nextMatch++]];
            if (!attemptedThumbnails.Add(visible.Id)) continue;
            RenderThumbnail(visible);
            return;
        }
        while (nextThumbnail < catalog.Count)
        {
            StockAsset asset = catalog[nextThumbnail++];
            if (!attemptedThumbnails.Add(asset.Id)) continue;
            RenderThumbnail(asset);
            break;
        }
    }

    internal RenderTexture? GetThumbnail(string id)
    {
        if (!thumbnails.TryGetValue(id, out RenderTexture? texture)) return null;
        if (texture != null && texture.IsCreated()) return texture;
        thumbnails.Remove(id);
        attemptedThumbnails.Remove(id);
        nextMatch = nextThumbnail = 0;
        DisposeThumbnail(texture);
        return null;
    }

    internal RenderTexture? GetPreview(string id)
    {
        if (id == previewId && preview != null)
        {
            if (preview.IsCreated()) return preview;
            attemptedPreview = null;
            previewId = null;
        }
        return GetThumbnail(id);
    }

    private void RenderThumbnail(StockAsset asset, bool selectedPreview = false)
    {
        StockGeometry? stock = resolveGeometry(asset);
        if (stock == null) return;

        GameObject? model = null;
        RenderTexture? texture = null;
        RenderTexture? temporary = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            if (thumbnailCamera == null)
            {
                thumbnailCamera = createChild("Asset thumbnail camera").AddComponent<Camera>();
                thumbnailCamera.enabled = false;
                thumbnailCamera.orthographic = true;
                thumbnailCamera.clearFlags = CameraClearFlags.SolidColor;
                thumbnailCamera.cullingMask = 1 << Workspace.Layer;
                thumbnailCamera.useOcclusionCulling = false;
                thumbnailLight = createChild("Asset thumbnail light").AddComponent<Light>();
                thumbnailLight.type = LightType.Directional;
                thumbnailLight.intensity = 1.25f;
                thumbnailLight.shadows = LightShadows.None;
                thumbnailLight.cullingMask = 1 << Workspace.Layer;
                thumbnailLight.enabled = false;
            }

            model = createVisual(asset.Name + " thumbnail", stock, stock.Scale);
            model.transform.localRotation = Quaternion.Euler(0f, asset.PlacementYaw, asset.PreviewRoll);
            // Keep the thumbnail outside the viewport camera's far plane and all physics queries.
            model.transform.localPosition = Vector3.down * 1000f;
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            thumbnailCamera.backgroundColor = renderers[0] is LineRenderer ? new Color32(146, 152, 160, 255) : PreviewColor;
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Vector3 center = bounds.center;
            Vector3 direction = PreviewViewDirection(asset);
            float radius = bounds.extents.magnitude;
            thumbnailCamera.transform.position = center + direction.normalized * (radius + 3f);
            thumbnailCamera.transform.LookAt(center);
            thumbnailCamera.farClipPlane = Mathf.Max(30f, 2f * radius + 4f);
            float extent = 0.13f;
            foreach (Renderer renderer in renderers)
            {
                // Project each local box instead of framing the combined world-space diagonal.
                Bounds local = renderer.localBounds;
                Matrix4x4 toCamera = thumbnailCamera.worldToCameraMatrix * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = toCamera.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z));
                    extent = Mathf.Max(extent, Mathf.Abs(point.x), Mathf.Abs(point.y));
                }
            }
            thumbnailCamera.orthographicSize = extent * 1.12f;
            if (thumbnailLight != null)
            {
                thumbnailLight.transform.rotation = Quaternion.LookRotation(
                    (center - (center + (direction + new Vector3(-0.35f, 0.45f, 0.25f)).normalized * 5f)).normalized);
                thumbnailLight.enabled = true;
            }
            if (selectedPreview)
            {
                if (preview == null)
                {
                    preview = new RenderTexture(512, 512, 16)
                    {
                        name = "Map Builder selected asset",
                        useMipMap = true,
                        filterMode = FilterMode.Trilinear
                    };
                }
                thumbnailCamera.targetTexture = preview;
            }
            else
            {
                temporary = RenderTexture.GetTemporary(256, 256, 16);
                temporary.filterMode = FilterMode.Bilinear;
                thumbnailCamera.targetTexture = temporary;
            }
            thumbnailCamera.Render();
            RenderTexture source = thumbnailCamera.targetTexture;
            if (!source.IsCreated()) throw new InvalidOperationException("The thumbnail render target was not created.");
            if (selectedPreview) previewId = asset.Id;
            if (thumbnails.ContainsKey(asset.Id)) return;

            // Downsample once and keep only a small, depth-free texture for each card.
            texture = new RenderTexture(128, 128, 0)
            {
                name = $"Map Builder {asset.Name}",
                useMipMap = true,
                filterMode = FilterMode.Trilinear
            };
            Graphics.Blit(source, texture);
            thumbnails.Add(asset.Id, texture);
            texture = null;
        }
        catch (Exception error)
        {
            log.LogWarning($"[assets] Could not render {asset.Name} thumbnail: {error.Message}");
        }
        finally
        {
            RenderTexture.active = previous;
            if (thumbnailLight != null) thumbnailLight.enabled = false;
            if (thumbnailCamera != null) thumbnailCamera.targetTexture = null;
            if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
            if (model != null)
            {
                model.SetActive(false);
                Object.Destroy(model);
            }
            DisposeThumbnail(texture);
        }
    }

    private static Vector3 PreviewViewDirection(StockAsset asset)
    {
        if (asset.PreviewDirection is { Length: 3 } custom)
        {
            var customDir = new Vector3(custom[0], custom[1], custom[2]);
            if (customDir.sqrMagnitude > 0.0001f) return customDir;
        }
        return asset.Category switch
        {
            StockCategory.Ceiling => new Vector3(0.9f, -0.8f, 1.2f),
            StockCategory.Floor => new Vector3(0.9f, 0.95f, 1.2f),
            StockCategory.Dock => new Vector3(0.9f, 0.7f, 1.5f),
            _ => new Vector3(0.9f, 0.7f, 1.2f)
        };
    }

    public void Dispose()
    {
        foreach (RenderTexture texture in thumbnails.Values) DisposeThumbnail(texture);
        DisposeThumbnail(preview);
        preview = null;
        previewId = null;
        attemptedPreview = null;
        thumbnails.Clear();
        attemptedThumbnails.Clear();
    }

    private static void DisposeThumbnail(RenderTexture? texture)
    {
        if (texture == null) return;
        texture.Release();
        Object.Destroy(texture);
    }
}
