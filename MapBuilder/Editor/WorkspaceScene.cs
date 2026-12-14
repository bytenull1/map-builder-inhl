using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class WorkspaceScene : IDisposable
{
    internal static readonly Vector3 Origin = new(0, 20000, 0);
    // The stock URP opaque pass includes this otherwise unused layer.
    internal const int Layer = 18;
    private static int nextScene;

    private Scene scene;
    private GameObject? root;
    private GameObject? fillLights;

    internal bool HasRoot => root != null;
    internal PhysicsScene Physics => scene.GetPhysicsScene();
    internal bool UsesFillLights => fillLights != null && fillLights.activeSelf;

    internal void Open()
    {
        CheckLayer();
        scene = SceneManager.CreateScene($"Map Builder Workspace {++nextScene}",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
    }

    internal Camera CreateCamera()
    {
        root = new GameObject("Map Builder Workspace") { layer = Layer };
        root.transform.position = Origin;
        SceneManager.MoveGameObjectToScene(root, scene);

        return CreateChild("Map Builder Camera").AddComponent<Camera>();
    }

    internal void ConfigureLighting(Camera camera)
    {
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.cullingMask = 1 << Layer;
        camera.useOcclusionCulling = false;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 500f;
        camera.depth = 100f;
        camera.transform.localPosition = new Vector3(6, 4, -7);
        camera.transform.LookAt(Origin + Vector3.up);

        Light light = CreateChild("Workspace Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.7f;
        light.cullingMask = 1 << Layer;
        light.transform.localRotation = Quaternion.Euler(48f, -35f, 0);
        light.shadows = LightShadows.None;
        fillLights = CreateChild("Workspace fill lights");
        AddFillLight(new Vector3(-0.8f, 0.4f, 0.6f));
        AddFillLight(new Vector3(0.8f, 0.5f, 0.2f));
        AddFillLight(new Vector3(0.2f, 0.5f, -0.9f));
    }

    private void AddFillLight(Vector3 forward)
    {
        Light light = CreateChild("Fill").AddComponent<Light>();
        light.transform.SetParent(fillLights!.transform, false); // Created before adding the fill lights.
        light.transform.rotation = Quaternion.LookRotation(forward);
        light.type = LightType.Directional;
        light.intensity = 0.85f;
        light.shadows = LightShadows.None;
        light.cullingMask = 1 << Layer;
    }

    private static void CheckLayer()
    {
        if (!string.IsNullOrEmpty(LayerMask.LayerToName(Layer)))
            throw new InvalidOperationException($"Rendering layer {Layer} is already named.");
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (renderer.gameObject.layer == Layer)
                throw new InvalidOperationException($"Rendering layer {Layer} is already used by {renderer.name}.");
        }
    }

    internal GameObject CreateChild(string name)
    {
        GameObject child = new(name) { layer = Layer };
        child.transform.SetParent(root != null ? root.transform : null, false);
        return child;
    }

    internal void SetActive(bool active)
    {
        if (root != null) root.SetActive(active);
    }

    internal void ToggleFillLights()
    {
        if (fillLights != null) fillLights.SetActive(!fillLights.activeSelf);
    }

    public void Dispose()
    {
        if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
    }
}
