using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private const int PhotoWidth = 1280;
    private const int PhotoHeight = 720;

    /// <summary>
    /// Capture an automatic 3/4 exterior preview photo into the station's Photos folder on save.
    /// Failures are logged and never block saving the prefab. See docs/station-prefabs.md.
    /// </summary>
    private void CaptureExteriorPhoto(string stationPath)
    {
        if (Draft.Modules.Count == 0) return;
        string outputPath = PrefabSummary.ExteriorPhotoPath(stationPath);
        try
        {
            CapturePhoto(outputPath, frameExterior: true);
        }
        catch (Exception error)
        {
            log.LogWarning($"Could not capture automatic exterior photo '{outputPath}': {error.Message}");
        }
    }

    private void CaptureCurrentViewPhoto()
    {
        if (library.CurrentPath is not { } stationPath)
        {
            status = "Save the station first before capturing a photo.";
            return;
        }
        string outputPath = PrefabSummary.NextPhotoPath(stationPath);
        try
        {
            CapturePhoto(outputPath, frameExterior: false);
            status = $"Saved photo {Path.GetFileName(outputPath)}.";
        }
        catch (Exception error)
        {
            log.LogWarning($"Could not capture photo '{outputPath}': {error.Message}");
            status = $"Photo capture failed. {error.Message}";
        }
    }

    private void CapturePhoto(string outputPath, bool frameExterior)
    {
        Transform view = Camera.transform;
        Vector3 savedPosition = view.localPosition;
        Quaternion savedRotation = view.localRotation;
        bool savedOrthographic = Camera.orthographic;
        float savedOrthographicSize = Camera.orthographicSize;
        float savedFov = Camera.fieldOfView;
        float savedAspect = Camera.aspect;
        float savedNear = Camera.nearClipPlane;
        float savedFar = Camera.farClipPlane;
        Rect savedRect = Camera.rect;
        RenderTexture? savedTarget = Camera.targetTexture;
        bool savedGridVisible = workspaceGrid.Visible;
        GameObject? previewObject = placementPreview.Visual;
        bool savedPreviewActive = previewObject != null && previewObject.activeSelf;
        bool savedCeilings = showCeilings;
        Guid? savedIsolatedRoom = isolatedRoom;
        bool visibilityChanged = false;

        RenderTexture? renderTarget = null;
        Texture2D? image = null;
        RenderTexture? previousActive = RenderTexture.active;
        try
        {
            workspaceGrid.SetVisible(false);
            spawnMarker.Show(null);
            if (previewObject != null) previewObject.SetActive(false);

            if (frameExterior)
            {
                if (!showCeilings || isolatedRoom != null)
                {
                    showCeilings = true;
                    isolatedRoom = null;
                    RefreshDraftVisibility();
                    visibilityChanged = true;
                }
                const float fov = 45f;
                const float aspect = (float)PhotoWidth / PhotoHeight;
                Vector3 direction = new Vector3(0.75f, 0.52f, -0.78f).normalized;
                Quaternion rotation = Quaternion.LookRotation(-direction, Vector3.up);
                FrameExteriorCamera(rotation, fov, aspect, out Vector3 cameraPosition, out float farClip);

                Camera.orthographic = false;
                Camera.fieldOfView = fov;
                Camera.aspect = aspect;
                Camera.nearClipPlane = 0.2f;
                Camera.farClipPlane = farClip;
                view.SetLocalPositionAndRotation(cameraPosition, rotation);
                viewportBackground.ApplySpaceForCapture(Camera);
            }
            else
            {
                Camera.aspect = (float)PhotoWidth / PhotoHeight;
            }

            Camera.rect = new Rect(0f, 0f, 1f, 1f);
            renderTarget = new RenderTexture(PhotoWidth, PhotoHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "Map Builder Photo Capture"
            };
            Camera.targetTexture = renderTarget;
            Camera.Render();

            RenderTexture.active = renderTarget;
            image = new Texture2D(PhotoWidth, PhotoHeight, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0f, 0f, PhotoWidth, PhotoHeight), 0, 0, false);
            image.Apply(false, false);

            byte[] png = image.EncodeToPNG();
            StationFile.WriteAtomic(outputPath, replace: frameExterior && File.Exists(outputPath),
                stream => stream.Write(png, 0, png.Length));
        }
        finally
        {
            RenderTexture.active = previousActive;
            Camera.targetTexture = savedTarget;
            Camera.rect = savedRect;
            Camera.orthographic = savedOrthographic;
            Camera.orthographicSize = savedOrthographicSize;
            Camera.fieldOfView = savedFov;
            Camera.aspect = savedAspect;
            Camera.nearClipPlane = savedNear;
            Camera.farClipPlane = savedFar;
            view.SetLocalPositionAndRotation(savedPosition, savedRotation);

            if (visibilityChanged)
            {
                showCeilings = savedCeilings;
                isolatedRoom = savedIsolatedRoom;
                RefreshDraftVisibility();
            }
            workspaceGrid.SetVisible(savedGridVisible);
            if (previewObject != null) previewObject.SetActive(savedPreviewActive);
            viewportBackground.Apply(Camera);

            if (image != null) Object.Destroy(image);
            if (renderTarget != null)
            {
                renderTarget.Release();
                Object.Destroy(renderTarget);
            }
        }
    }

    /// <summary>
    /// Solve the tightest perspective camera position that fits every module's bounds inside the
    /// 16:9 frustum with a small margin, avoiding empty-corner AABB padding on cross-shaped stations.
    /// </summary>
    private void FrameExteriorCamera(Quaternion rotation, float fov, float aspect, out Vector3 cameraPosition,
        out float farClip)
    {
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 forward = rotation * Vector3.forward;
        float tanV = Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
        float tanH = tanV * aspect;

        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;

        foreach (StationModule module in Draft.Modules.Values)
        {
            Bounds b = ModuleBounds(module);
            Vector3 min = b.min;
            Vector3 max = b.max;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 p = new(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z);
                float px = Vector3.Dot(p, right);
                float py = Vector3.Dot(p, up);
                float pz = Vector3.Dot(p, forward);
                if (px < minX) minX = px;
                if (px > maxX) maxX = px;
                if (py < minY) minY = py;
                if (py > maxY) maxY = py;
                if (pz < minZ) minZ = pz;
                if (pz > maxZ) maxZ = pz;
            }
        }

        if (!float.IsFinite(minX))
        {
            cameraPosition = -forward * 12f;
            farClip = 500f;
            return;
        }

        float cx = (minX + maxX) * 0.5f;
        float cy = (minY + maxY) * 0.5f;
        float cz = (minZ + maxZ) * 0.5f;
        Vector3 center = right * cx + up * cy + forward * cz;

        const float margin = 1.07f;
        float distance = 3f;
        foreach (StationModule module in Draft.Modules.Values)
        {
            Bounds b = ModuleBounds(module);
            Vector3 min = b.min;
            Vector3 max = b.max;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 p = new(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z);
                float rx = Mathf.Abs(Vector3.Dot(p, right) - cx);
                float ry = Mathf.Abs(Vector3.Dot(p, up) - cy);
                float rz = Vector3.Dot(p, forward) - cz;
                float reqX = margin * rx / tanH - rz;
                float reqY = margin * ry / tanV - rz;
                float req = Mathf.Max(reqX, reqY);
                if (req > distance) distance = req;
            }
        }

        cameraPosition = center - forward * distance;
        farClip = Mathf.Max(500f, distance + (maxZ - minZ) * 2f + 20f);
    }
}
