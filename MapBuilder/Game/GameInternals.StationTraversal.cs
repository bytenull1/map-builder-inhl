using System.Reflection;
using UnityEngine;
using UnityEngine.Events;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StationTraversalBindings
{
    internal static void PrepareEvaAirlock(Airlock airlock, Room insideRoom, Environment insideEnv,
        Room outsideRoom, Environment outsideEnv, bool openOutside)
    {
        RequiredField(typeof(Airlock), "insideRoom").SetValue(airlock, insideRoom);
        RequiredField(typeof(Airlock), "insideEnvironment").SetValue(airlock, insideEnv);
        RequiredField(typeof(Airlock), "outsideRoom").SetValue(airlock, outsideRoom);
        RequiredField(typeof(Airlock), "outsideEnvironment").SetValue(airlock, outsideEnv);
        if (airlock.InnerDoor != null) airlock.InnerDoor.Data.enabled = openOutside;
        if (airlock.OuterDoor != null) airlock.OuterDoor.Data.enabled = !openOutside;
        if (RequiredField(typeof(Airlock), "hatch").GetValue(airlock) is Gate hatch && hatch != null)
            hatch.Data.enabled = true;
    }

    internal static void PrepareElevatorRooms(Elevator elevator, Room lowerRoom, Room upperRoom)
    {
        RequiredField(typeof(Elevator), "pointRooms").SetValue(elevator, new[] { lowerRoom, upperRoom });
        if (RequiredField(typeof(Elevator), "gates").GetValue(elevator) is Gate[] gates)
        {
            foreach (Gate gate in gates)
            {
                if (gate != null) gate.Data.enabled = false;
            }
        }
    }

    internal static bool DoorUsesSelfAnchor(Door door) =>
        RequiredField(typeof(Door), "doorAnchor").GetValue(door) is Transform anchor && anchor == door.transform;

    internal static void InvertDoorSwing(Door door)
    {
        FieldInfo field = RequiredField(typeof(Door), "openedAngle");
        if (field.GetValue(door) is float angle) field.SetValue(door, -angle);
    }

    internal static void PrepareDoorIndicator(Detector indicator, Gate gate)
    {
        // The stock indicator's enabled event can address the stock gate. Bind state in one direction.
        RequiredField(typeof(Detector), "onEnabled").SetValue(indicator, new UnityEvent());
        indicator.SetEnabled(false);
        gate.OnOpened.AddListener(() => indicator.SetEnabled(true));
        gate.OnClosed.AddListener(() => indicator.SetEnabled(false));
        gate.OnLocked.AddListener(() => indicator.SetEnabled(false));
    }
}
