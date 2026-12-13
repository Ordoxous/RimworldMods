using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// MergeReachableTargets: a part stack of steel on a small shelf, linked into one storage group with three more holding 50 steel
// each. In the group's order: one walled in on all sides (the nearest, and out of reach), one far away and one near. Vanilla
// takes the first, the walled-in one, as in the report; the tweak takes the near one, and once the reachable two are gone,
// gives no job. No time passes, so the hauler only stands there while the work giver is asked.
public static partial class TweaksScenarios
{
    private static async Task MergeReachableTargetsScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var shelfDef = DefDatabase<ThingDef>.GetNamed("ShelfSmall");
        context.Check($"the small shelf is 1x1: {shelfDef.size}", shelfDef.size == IntVec2.One);
        var giver = DefDatabase<WorkGiverDef>.AllDefs.Select(def => def.Worker).OfType<WorkGiver_Merge>().FirstOrDefault();
        context.Check("a work giver merges stacks", giver != null);
        if (giver == null || shelfDef.size != IntVec2.One)
            return;

        var ring = CellRect.CenteredOn(context.Cell(-3, 0), 1);
        var roofs = ring.Cells.ToDictionary(cell => cell, cell => cell.GetRoof(map));
        foreach (var cell in GenAdj.CellsAdjacent8Way(new TargetInfo(context.Cell(-3, 0), map)))
        {
            var offset = cell - context.Cell(0, 0);
            context.Build(ThingDefOf.Wall, offset.x, offset.z);
        }

        var source = context.Build(shelfDef, 0, 0);
        var walled = context.Build(shelfDef, -3, 0);
        var far = context.Build(shelfDef, 9, 0);
        var near = context.Build(shelfDef, 3, 0);
        var group = map.storageGroups.NewGroup();
        foreach (var shelf in new[] { source, walled, far, near })
        {
            ((IStorageGroupMember)shelf).SetStorageGroup(group);
        }

        group.GetStoreSettings().filter.SetAllow(ThingDefOf.Steel, true);
        var part = context.Place(ThingDefOf.Steel, 0, 0, stackCount: 10);
        var targets = new Dictionary<string, Thing>
        {
            ["walled-in"] = context.Place(ThingDefOf.Steel, -3, 0, stackCount: 50),
            ["far"] = context.Place(ThingDefOf.Steel, 9, 0, stackCount: 50),
            ["near"] = context.Place(ThingDefOf.Steel, 3, 0, stackCount: 50)
        };
        var hauler = context.Worker(0, -5, WorkTypeDefOf.Hauling);

        string Target(Job job) => job == null ? "no job" : targets.FirstOrDefault(pair => pair.Value.Position == job.targetB.Cell).Key ?? job.targetB.Cell.ToString();

        try
        {
            context.Check("the hauler can't reach the walled-in shelf", !hauler.CanReach(walled.Position, PathEndMode.OnCell, Danger.Deadly));
            await WithSetting("MergeReachableTargets", on ? "true" : "false", () =>
            {
                var job = giver.JobOnThing(hauler, part);
                if (!on)
                {
                    context.Check($"vanilla merges into the first in the group, the walled-in stack (got: {Target(job)})", Target(job) == "walled-in");
                    return Task.CompletedTask;
                }

                context.Check($"the merge goes to the nearest stack the hauler can reach (got: {Target(job)})", Target(job) == "near");
                context.Check($"for as much as fits: {job?.count}", job?.count == 10);

                targets["near"].Destroy();
                targets["far"].Destroy();
                job = giver.JobOnThing(hauler, part);
                context.Check($"with only the walled-in stack left, there's no merge job (got: {Target(job)})", job == null);
                return Task.CompletedTask;
            });
        }
        finally
        {
            foreach (var (cell, roof) in roofs)
            {
                map.roofGrid.SetRoof(cell, roof);
            }
        }
    }
}
