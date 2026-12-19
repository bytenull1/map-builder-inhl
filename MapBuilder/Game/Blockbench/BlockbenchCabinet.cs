using UnityEngine;

namespace MapBuilder;

internal sealed record BlockbenchCabinet(BlockbenchCabinet.Surface Shell, Mesh ShellCollider,
    BlockbenchCabinet.Leaf[] Leaves, Vector3 Handle)
{
    internal sealed record Surface(Mesh Mesh, Material[] Materials)
    {
        internal void AddTo(GameObject owner)
        {
            owner.AddComponent<MeshFilter>().sharedMesh = Mesh;
            owner.AddComponent<MeshRenderer>().sharedMaterials = Materials;
        }
    }

    internal sealed record Leaf(Surface Surface, Vector3 Hinge, float OpenYaw);

    internal void Build(GameObject instance, Vector3 scale)
    {
        instance.transform.localScale = scale;
        Shell.AddTo(instance);
        instance.AddComponent<MeshCollider>().sharedMesh = ShellCollider;
        var doors = instance.AddComponent<CabinetDoors>();
        var moving = new CabinetDoors.Leaf[Leaves.Length];
        int furnitureLayer = ImportedItemBindings.CabinetFurnitureLayer();
        for (int i = 0; i < Leaves.Length; i++)
        {
            Leaf leaf = Leaves[i];
            GameObject pivot = StationAssembly.Child(instance.transform, "Hinge", instance.layer);
            pivot.transform.localPosition = leaf.Hinge;
            GameObject panel = StationAssembly.Child(pivot.transform, "Door leaf", furnitureLayer);
            panel.transform.localPosition = -leaf.Hinge;
            leaf.Surface.AddTo(panel);
            var collider = panel.AddComponent<BoxCollider>();
            collider.center = leaf.Surface.Mesh.bounds.center;
            collider.size = leaf.Surface.Mesh.bounds.size;
            GameObject interaction = StationAssembly.Child(panel.transform, "Door interaction");
            var hitbox = interaction.AddComponent<BoxCollider>();
            hitbox.center = collider.center;
            hitbox.size = collider.size;
            ImportedItemBindings.PrepareCabinetControl(hitbox, instance.name, doors.Toggle);
            moving[i] = new CabinetDoors.Leaf(pivot.transform, collider, leaf.OpenYaw);
        }
        doors.Leaves = moving;
        GameObject handle = StationAssembly.Child(instance.transform, instance.name + " latch");
        handle.transform.localPosition = Handle;
        var latch = handle.AddComponent<BoxCollider>();
        latch.size = new Vector3(.18f, .24f, .12f);
        ImportedItemBindings.PrepareCabinetControl(latch, instance.name, doors.Toggle);
    }
}

internal sealed class CabinetDoors : MonoBehaviour
{
    internal sealed record Leaf(Transform Hinge, BoxCollider Collider, float OpenYaw);
    internal Leaf[] Leaves { get; set; } = [];
    private readonly Collider[] hits = new Collider[16];
    private bool open;
    private bool reportedObstruction;
    private float travel;

    private void Awake() => enabled = false;

    internal void Toggle()
    {
        open = !open;
        reportedObstruction = false;
        enabled = true;
    }

    private void Update()
    {
        float target = open ? 1f : 0f;
        float next = Mathf.MoveTowards(travel, target, Mathf.Min(Time.deltaTime * 1.8f, .06f));
        foreach (Leaf leaf in Leaves)
        {
            Transform hinge = leaf.Hinge;
            Quaternion rotation = Quaternion.Euler(0f, leaf.OpenYaw * next, 0f);
            Vector3 offset = leaf.Collider.center + leaf.Collider.transform.localPosition;
            Vector3 centre = transform.TransformPoint(hinge.localPosition + rotation * offset);
            Vector3 extents = Vector3.Scale(leaf.Collider.size * .5f, hinge.lossyScale);
            int count = Physics.OverlapBoxNonAlloc(centre, extents, hits, transform.rotation * rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i];
                var body = collider.attachedRigidbody;
                if (collider is not CharacterController && (body == null || body.isKinematic))
                    continue;
                if (!reportedObstruction)
                {
                    reportedObstruction = true;
                    Debug.Log($"[Map Builder] {name} door waiting for {collider.name} to clear its swing.");
                }
                return;
            }
        }
        foreach (Leaf leaf in Leaves)
            leaf.Hinge.localRotation = Quaternion.Euler(0f, leaf.OpenYaw * next, 0f);
        travel = next;
        enabled = travel != target;
    }
}
