using UnityEngine.Events;

namespace MapBuilder;

internal static class StationTraversalBindings
{
    internal static void PrepareEvaAirlock(Airlock airlock, Room insideRoom, Environment insideEnv,
        Room outsideRoom, Environment outsideEnv, bool openOutside)
    {
        airlock.insideRoom = insideRoom;
        airlock.insideEnvironment = insideEnv;
        airlock.outsideRoom = outsideRoom;
        airlock.outsideEnvironment = outsideEnv;
        if (airlock.InnerDoor != null) airlock.InnerDoor.Data.enabled = openOutside;
        if (airlock.OuterDoor != null) airlock.OuterDoor.Data.enabled = !openOutside;
        if (airlock.hatch != null)
            airlock.hatch.Data.enabled = true;
    }

    internal static void PrepareElevatorRooms(Elevator elevator, Room lowerRoom, Room upperRoom)
    {
        elevator.pointRooms = [lowerRoom, upperRoom];
        if (elevator.gates != null)
        {
            foreach (Gate gate in elevator.gates)
            {
                if (gate != null) gate.Data.enabled = false;
            }
        }
    }

    internal static bool DoorUsesSelfAnchor(Door door) => door.doorAnchor == door.transform;

    internal static void InvertDoorSwing(Door door) => door.openedAngle = -door.openedAngle;

    internal static void PrepareDoorIndicator(Detector indicator, Gate gate)
    {
        // The stock indicator's enabled event can address the stock gate. Bind state in one direction.
        indicator.onEnabled = new UnityEvent();
        indicator.SetEnabled(false);
        gate.OnOpened.AddListener(() => indicator.SetEnabled(true));
        gate.OnClosed.AddListener(() => indicator.SetEnabled(false));
        gate.OnLocked.AddListener(() => indicator.SetEnabled(false));
    }
}
