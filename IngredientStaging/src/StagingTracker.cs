using System;
using System.Collections.Generic;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// The map's staging benches. Most workbenches never tick, so their staged ingredients would never rot; this ticks the
/// contents of every bench that holds any, as a container building ticks its own. A map has a few dozen benches at most,
/// so checking each one every tick costs less than keeping a list of the stocked ones right.
/// </summary>
public class StagingTracker : MapComponent
{
    private readonly List<CompIngredientStaging> benches = new();

    public StagingTracker(
        Map map
    ) : base(map)
    {
    }

    public IReadOnlyList<CompIngredientStaging> Benches => benches;

    // The last map asked about, since counting and hauler scans ask for the same map many times in a row and
    // Map.GetComponent scans every map component
    private static Map lastMap;
    private static StagingTracker lastTracker;

    public static StagingTracker For(
        Map map
    )
    {
        if (map != lastMap)
        {
            lastMap = map;
            lastTracker = map?.GetComponent<StagingTracker>();
        }

        return lastTracker;
    }

    /// <summary>
    /// Adds every staged stack on the map to counts, by def, where counts already has the def and counted accepts the
    /// stack: what vanilla's resource readout and I Clearly Have Enough's count both need, as each counts only spawned things.
    /// </summary>
    public static void AddStagedTo(
        Map map,
        Dictionary<ThingDef, int> counts,
        Predicate<Thing> counted = null
    )
    {
        var benches = For(map)?.benches;
        if (benches == null)
        {
            return;
        }

        foreach (var bench in benches)
        {
            foreach (var thing in bench.Staged)
            {
                if ((counted == null || counted(thing)) && counts.TryGetValue(thing.def, out var count))
                {
                    counts[thing.def] = count + thing.stackCount;
                }
            }
        }
    }

    public void Register(
        CompIngredientStaging comp
    )
    {
        if (!benches.Contains(comp))
        {
            benches.Add(comp);
        }
    }

    public void Deregister(
        CompIngredientStaging comp
    )
    {
        benches.Remove(comp);
    }

    // How often to check whether a bench's staged stacks changed since it was printed
    private const int ReprintCheckInterval = 15;

    // How often each bench picks its staged bill again
    private const int RefreshInterval = 60;

    public override void MapComponentTick()
    {
        var checkPrint = Find.TickManager.TicksGame % ReprintCheckInterval == 0;
        // Backwards, in case a rotting item's tick despawns a bench
        for (var i = benches.Count - 1; i >= 0; i--)
        {
            if (i >= benches.Count)
            {
                continue;
            }

            var comp = benches[i];
            if (comp.Staged.Count > 0)
            {
                comp.Staged.DoTick();
            }

            // Bills change in many ways that don't tell the bench (suspended, reordered, a "Do until" count met, deleted),
            // so each bench looks at its bills again once a second, staggered across benches
            if (comp.parent.IsHashIntervalTick(RefreshInterval))
            {
                comp.RefreshStagedBill();
            }

            // A crafter using the stacks up, or one rotting away, changes them without telling the comp
            if (checkPrint)
            {
                comp.Notify_ContentsChanged();
            }
        }
    }
}
