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
