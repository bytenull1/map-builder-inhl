using System.IO;
using UnityEngine;

namespace MapBuilder;

internal sealed class PlaytestMiningDrill : MonoBehaviour
{
    private Drill drill = null!; // Bind runs before the Playtest station activates.
    private MoveAnimator holder = null!;
    private Vector3 restPosition;

    internal void Bind()
    {
        Transform? buttonNode = transform.Find("ButtonBased");
        Transform? holderNode = transform.Find("DrillHolder");
        if (!TryGetComponent(out drill) || buttonNode == null || !buttonNode.TryGetComponent(out Space.Button button) ||
            holderNode == null || !holderNode.TryGetComponent(out holder))
            throw new InvalidDataException("Mining drill is missing its stock drill, button, or holder.");

        restPosition = holder.transform.localPosition;
        StationPropBindings.ClearControlEvents(button);
        button.OnInteracted.AddListener(_ => drill.StartDrill());
    }

    private void OnDisable()
    {
        // Native drill coroutines stop when their room is culled. Leave the rig ready for the next start.
        if (drill != null && drill.Working)
        {
            drill.StopDrill();
            StockDeviceBindings.ResetDrillProgress(drill);
        }
        if (holder == null) return;
        holder.StopMove();
        holder.transform.localPosition = restPosition;
    }
}
