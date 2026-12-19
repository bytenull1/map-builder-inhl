using System;
using Space;
using UnityEngine;

namespace MapBuilder;

/// <summary>
/// Builds a script-free copy of the stock player's animated body for the editor spawn marker.
/// See docs/playtest.md for how the spawn position maps to the player's feet.
/// </summary>
internal static class PlayerModelBindings
{
    internal readonly record struct PlayerModel(GameObject Root, float FeetOffset, float Height);

    /// <summary>
    /// Clone the stock player's body under <paramref name="parent"/>. The clone is built under an inactive holder so
    /// no stock script runs Awake, and every script, collider, and sound source is removed before it is shown.
    /// </summary>
    internal static PlayerModel Create(GameManager game, Transform parent, int layer)
    {
        Player prefab = game.playerPrefab;
        PlayerController controller = prefab.GetComponent<PlayerController>();
        Animator animator = controller.animator;
        CharacterController capsule = controller.controller;

        var holder = new GameObject("Spawn marker holder");
        holder.SetActive(false);
        var root = new GameObject("Spawn marker") { layer = layer };
        try
        {
            GameObject body = UnityEngine.Object.Instantiate(animator.gameObject, holder.transform, false);
            Transform source = animator.transform;
            body.transform.SetLocalPositionAndRotation(
                prefab.transform.InverseTransformPoint(source.position),
                Quaternion.Inverse(prefab.transform.rotation) * source.rotation);
            body.transform.localScale = source.lossyScale;
            Strip(body);
            foreach (Transform child in body.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
            ConfigureAnimators(body);
            root.transform.SetParent(parent, false);
            body.transform.SetParent(root.transform, false);
            return new PlayerModel(root, capsule.height * 0.5f - capsule.center.y, capsule.height);
        }
        catch
        {
            UnityEngine.Object.Destroy(root);
            throw;
        }
        finally
        {
            UnityEngine.Object.Destroy(holder);
        }
    }

    private static void ConfigureAnimators(GameObject body)
    {
        foreach (Animator clone in body.GetComponentsInChildren<Animator>(true))
        {
            clone.applyRootMotion = false;
            clone.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
    }

    private static void Strip(GameObject body)
    {
        // Keep Unity components such as animation rigging and drop stock game scripts.
        foreach (MonoBehaviour script in body.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (script == null) continue;
            string? space = script.GetType().Namespace;
            if (space != null && space.StartsWith("Unity", StringComparison.Ordinal)) continue;
            UnityEngine.Object.DestroyImmediate(script);
        }
        foreach (Component component in body.GetComponentsInChildren<Component>(true))
        {
            if (component == null) continue;
            string typeName = component.GetType().Name;
            if (component is Collider or Rigidbody or Light || typeName == "AudioSource")
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
            else if ((component is Camera || typeName == "AudioListener") && component is Behaviour behaviour)
            {
                behaviour.enabled = false;
            }
        }
    }
}
