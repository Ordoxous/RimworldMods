using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// SkipFoggedIngredients, rebuilt from the report: a cremation bill, with the nearest corpse somewhere undiscovered. The work
// giver is asked for its job, so no time passes.
public static partial class TweaksScenarios
{
    private static async Task FoggedIngredientsScenario(
        ScenarioContext context
    )
    {
        var crematorium = (Building_WorkTable)context.Build(ThingDef.Named("ElectricCrematorium"), 0, 0, powered: true);
        var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("CremateCorpse").MakeNewBill();
        bill.repeatMode = BillRepeatModeDefOf.Forever;
        crematorium.BillStack.AddBill(bill);
        var giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("DoBillsCremate").Worker;
        var worker = context.Worker(0, -6, giver.def.workType);
        // Held still, so they don't start the job themselves
        worker.drafter.Drafted = true;

        var near = DeadHare(context, 6, 0);
        var far = DeadHare(context, 12, 0);
        // Only human corpses by default
        bill.ingredientFilter.SetAllow(near.def, true);

        Thing Chosen()
        {
            // A search that found nothing isn't repeated for a while
            bill.nextTickToSearchForIngredients = 0;
            var job = giver.JobOnThing(worker, crematorium);
            return job == null || job.targetQueueB.NullOrEmpty() ? null : job.targetQueueB[0].Thing;
        }

        var nearCell = near.Position;
        var farCell = far.Position;
        try
        {
            await WithSetting("SkipFoggedIngredients", "true", async () =>
            {
                context.Check($"with nothing fogged, the nearest corpse is cremated ({Chosen()})", Chosen() == near);
                context.Map.fogGrid.Refog(CellRect.SingleCell(nearCell));
                context.Check("the near corpse is fogged", nearCell.Fogged(context.Map) && !farCell.Fogged(context.Map));
                context.Check($"fogged, it's passed over for the far one ({Chosen()})", Chosen() == far);
                context.Map.fogGrid.Refog(CellRect.SingleCell(farCell));
                context.Check($"with both fogged, there's no job ({Chosen()})", Chosen() == null);

                await WithSetting("SkipFoggedIngredients", "false", () =>
                {
                    context.Check($"with the setting off, the near one is taken through the fog ({Chosen()})", Chosen() == near);
                    return Task.CompletedTask;
                });

                context.Map.fogGrid.Unfog(nearCell);
                context.Check($"discovered, it's cremated ({Chosen()})", Chosen() == near);
            });
        }
        finally
        {
            context.Map.fogGrid.Unfog(nearCell);
            context.Map.fogGrid.Unfog(farCell);
            near.Destroy();
            far.Destroy();
        }
    }

    private static Corpse DeadHare(
        ScenarioContext context,
        int x,
        int z
    )
    {
        var hare = (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDef.Named("Hare")), context.Cell(x, z), context.Map);
        hare.Kill(null);
        hare.Corpse.SetForbidden(false, false);
        return hare.Corpse;
    }
}
