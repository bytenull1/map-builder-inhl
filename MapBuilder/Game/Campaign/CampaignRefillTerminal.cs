using UnityEngine;

namespace MapBuilder;

internal sealed class CampaignRefillTerminal : MonoBehaviour
{
    private Refiller terminal = null!; // Bound before the station activates.
    private Docker docker = null!;
    private SpaceShip? ship;
    private int amount;
    private int capacity;
    private float nextRefresh;
    private bool refresh = true;

    internal void Bind(Refiller refiller, Docker dock)
    {
        terminal = refiller;
        docker = dock;
    }

    private void OnEnable()
    {
        refresh = true;
        nextRefresh = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.25f;
        Sync();
    }

    internal bool CanPurchase()
    {
        Sync();
        return ship != null && docker.DockedShip == ship && !ship.Autopilot.RefillLocked;
    }

    internal void Sync()
    {
        if (terminal.Display.Locked) return;
        SpaceShip? docked = docker.DockedShip;
        int currentAmount = terminal.ResourceAmount;
        int currentCapacity = terminal.ResourceCapacity;
        bool shipChanged = !ReferenceEquals(ship, docked);
        if (!refresh && !shipChanged && amount == currentAmount && capacity == currentCapacity) return;

        ship = docked;
        amount = currentAmount;
        capacity = currentCapacity;
        refresh = false;
        // A reservation belongs to the current docked ship. Re-clamp it when another terminal fills the tank.
        terminal.RefillAmount = shipChanged ? 0 : terminal.RefillAmount;
        terminal.RefreshRefillAmountInstantly();
    }
}
