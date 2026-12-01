using System.Collections.Generic;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>Each map's benches with upgrade slots, so work givers and alerts don't scan every building.</summary>
public class UpgradeTracker : MapComponent
{
    private readonly List<CompUpgradeSlots> benches = new();

    public UpgradeTracker(
        Map map
    ) : base(map)
    {
    }

    public IReadOnlyList<CompUpgradeSlots> Benches => benches;

    public override void MapComponentTick()
    {
        if ((Find.TickManager.TicksGame + map.uniqueID) % UpgradeBreakdown.CheckInterval == 0)
        {
            UpgradeBreakdown.Tick(this);
            ReturnStaleDeliveries();
        }
    }

    // Materials delivered toward a modification the player no longer wants come back. This can't wait for a work giver:
    // a slot that now wants nothing, and holds nothing, is satisfied, so no work giver looks at it.
    private void ReturnStaleDeliveries()
    {
        foreach (var comp in benches)
        {
            foreach (var slot in comp.Slots)
            {
                if (slot.kind == UpgradeKind.Modification && slot.delivered.Count > 0 && slot.deliveredFor != slot.wanted)
                {
                    ModificationWork.RefundDeliveries(comp, slot);
                }
            }
        }
    }

    public static UpgradeTracker For(
        Map map
    ) => map?.GetComponent<UpgradeTracker>();

    public void Register(
        CompUpgradeSlots comp
    )
    {
        if (!benches.Contains(comp))
        {
            benches.Add(comp);
        }
    }

    public void Deregister(
        CompUpgradeSlots comp
    )
    {
        benches.Remove(comp);
    }
}
