using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Space;
using UnityEngine;
using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class ShipyardBindings
{
    private static readonly string[] PreviewTasks =
        ["InvestigationTaskSequence", "FuelTaskSequence", "OxygenTaskSequence", "SolarTaskSequence"];
    private static readonly ConditionalWeakTable<SkinChanger, PaintTerminal> Paint = new();
    private static readonly ConditionalWeakTable<ChipDispenserDisplay, HashSet<string>> TestPrints = new();

    internal static void Hook(Harmony harmony)
    {
        Patch(typeof(SkinChanger), nameof(SkinChanger.Select), nameof(SelectPaint), typeof(Player));
        Patch(typeof(ChipDispenser), nameof(ChipDispenser.Dispense), nameof(PrintTestChip));
        Patch(typeof(Chip), nameof(Chip.Load), nameof(LoadChip), typeof(Player));
        Patch(typeof(DecryptionTable), nameof(DecryptionTable.Load), nameof(PreviewChip), typeof(Player));
        Patch(typeof(NoteChipSequence), nameof(NoteChipSequence.RegisterChip), nameof(LoadChip), typeof(uint));
        Patch(typeof(CryoPod), nameof(CryoPod.Close), nameof(SuppressCryoSaveMenu), typeof(Player));
        harmony.Patch(RequiredMethod(typeof(ChipDispenserDisplay), nameof(ChipDispenserDisplay.UpdateSelectedSequence),
            typeof(Sequence)), postfix: new HarmonyMethod(typeof(ShipyardBindings), nameof(ShowTestChipState)));

        void Patch(Type owner, string name, string prefix, params Type[] parameters) =>
            harmony.Patch(RequiredMethod(owner, name, parameters),
                new HarmonyMethod(typeof(ShipyardBindings), prefix));
    }

    internal static void Wire(Transform root, Docker? dock, bool playtest)
    {
        CryoPod[] pods = root.GetComponentsInChildren<CryoPod>(true);
        CryoPod? available = pods.FirstOrDefault(pod => pod.name == "CrioCapsule2");
        if (available == null) available = pods.FirstOrDefault();
        byte index = 0;
        foreach (CryoPod pod in pods)
        {
            pod.Data.enabled = pod != available;
            pod.Init(++index);
            if (pod == available) pod.Open(null);
        }
        foreach (SkinChanger terminal in root.GetComponentsInChildren<SkinChanger>(true))
        {
            var owner = terminal.gameObject.AddComponent<PaintTerminal>();
            owner.Initialize(terminal, dock, playtest);
            Paint.Add(terminal, owner);
            terminal.Init(null);
        }

        foreach (ShipEditor terminal in root.GetComponentsInChildren<ShipEditor>(true))
        {
            // The editing actions assume ShipyardStation and instantiate stock room save objects.
            // Render the native schematic without installing the stock editing listeners.
            terminal.enabled = false;
            if (terminal.touchPad != null)
                terminal.touchPad.OnInteracted.AddListener(_ => OpenSchematic(terminal, dock, playtest));
            if (playtest)
                terminal.Display.OnSell.AddListener(ShowDisabledTerminal);
        }

        foreach (ChipDispenser dispenser in root.GetComponentsInChildren<ChipDispenser>(true))
        {
            if (playtest) TestPrints.Add(dispenser.display, new HashSet<string>(StringComparer.Ordinal));
            ShipyardStation? stock = StockShipyard();
            IEnumerable<string> taskNames = playtest ? PreviewTasks :
                stock != null ? stock.ChipDispenser.Data?.availableSequences ?? [] : [];
            dispenser.Data.availableSequences = taskNames
                .Where(name => GameManager.Instance.SequenceHandler.GetSequence(name) != null)
                .Distinct(StringComparer.Ordinal).ToList();
            dispenser.Data.selectedSequenceID = dispenser.Data.availableSequences.Count > 0 ? (byte)0 : byte.MaxValue;
        }
    }

    private static ShipyardStation? StockShipyard() =>
        GameManager.Instance.WorldObjects.GetComponentsInChildren<ShipyardStation>(true).FirstOrDefault();

    private static void OpenSchematic(ShipEditor terminal, Docker? dock, bool playtest)
    {
        if (playtest) ShowDisabledTerminal();
        SpaceShip? ship = playtest ? GameManager.Instance.PlayerShip : dock != null ? dock.DockedShip : null;
        if (ship == null) return;
        terminal.Display.ShipScheme.ApplyView(ship);
    }

    private static void ShowDisabledTerminal() => ActivePlaytest?.ShowDisabledTerminal();

    internal static void ShowDisabledTerminal(string message) => ActivePlaytest?.ShowDisabledTerminal(message);

    private static void ShowTestChipState(ChipDispenserDisplay __instance, Sequence? __0)
    {
        if (!TestPrints.TryGetValue(__instance, out HashSet<string> printed)) return;
        __instance.printedTaskMessage.SetActive(__0 != null && printed.Contains(__0.Name));
        __instance.startedTaskMessage.SetActive(false);
        __instance.completedTaskMessage.SetActive(false);
    }

    private static bool SelectPaint(SkinChanger __instance, bool __runOriginal)
    {
        if (!__runOriginal || !Paint.TryGetValue(__instance, out PaintTerminal owner)) return true;
        owner.Select(__instance.currentSkinID);
        return false;
    }

    private static bool PrintTestChip(ChipDispenser __instance, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest == null) return true;
        var data = __instance.Data;
        if (data.remainingChips <= 0 || data.selectedSequenceID >= data.availableSequences.Count) return false;
        Chip prefab = __instance.chipPrefab;
        Transform point = __instance.spawnPoint;
        Chip chip = Spawner.Spawn(prefab, point.position, point.rotation, __instance.transform.parent);
        string task = data.availableSequences[data.selectedSequenceID];
        chip.SetSequence(task);
        if (TestPrints.TryGetValue(__instance.display, out HashSet<string> printed)) printed.Add(task);
        data.remainingChips--;
        __instance.UpdateView();
        __instance.OnDispensed.Invoke(chip);
        return false;
    }

    private static bool LoadChip() => ActivePlaytest == null;

    private static void SuppressCryoSaveMenu(CryoPod __instance, bool __runOriginal)
    {
        if (__runOriginal && ActivePlaytest is { } test && __instance.gameObject.scene == test.Scene)
            __instance.hasOpened = false;
    }

    private static bool PreviewChip(DecryptionTable __instance, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest == null) return true;
        ShowDisabledTerminal();
        ChipPlacer placer = __instance.chipPlacer;
        if (placer.PlacedChip != null)
        {
            __instance.Refresh();
            __instance.OnLoaded.Invoke(placer.PlacedChip);
        }
        return false;
    }

    private sealed class PaintTerminal : MonoBehaviour
    {
        private SkinChanger terminal = null!; // Initialize binds the terminal before Start.
        private Docker? dock;
        // Start creates the local material and saves the original for teardown.
        private Material shared = null!;
        private Material local = null!;
        private bool playtest;

        internal void Initialize(SkinChanger source, Docker? owner, bool isPlaytest)
        {
            (terminal, dock, playtest) = (source, owner, isPlaytest);
            if (dock != null) dock.OnDocked.AddListener(Refresh);
        }

        private void Start()
        {
            shared = terminal.shipMaterial;
            local = new Material(shared);
            terminal.shipMaterial = local;
            Refresh(GameManager.Instance.PlayerShip);
        }

        internal void Select(byte skin)
        {
            if (playtest)
            {
                if (local != null) terminal.Refresh(skin);
                ShowDisabledTerminal();
                return;
            }
            if (local == null) return;
            if (ActivePlaytest != null || dock == null || dock.DockedShip == null) return;
            dock.DockedShip.Data.skinID = skin;
            shared.mainTexture = terminal.GetTexture(skin);
            terminal.Refresh(skin);
        }

        private void Refresh(SpaceShip ship)
        {
            if (local != null) terminal.Refresh(ship.Data.skinID);
        }

        private void OnDestroy()
        {
            if (dock != null) dock.OnDocked.RemoveListener(Refresh);
            if (local != null) Destroy(local);
        }
    }
}
