using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ordo.IngredientStaging;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class IngredientStagingTools
{
    [Tool("ordo/stage_ingredientstaging", Description = "Clear the map and leave workbenches holding staged stacks, for looking at how staged items are drawn: 1, 2 and 5 stacks on 3-cell benches, a rotated bench, and a weapon in a smelter. Reports each bench's cells and stacks. With openBill, also opens the details of a tribalwear bill (flagged) or a simple meal bill (which can't be staged), for looking at the Pre-stage ingredients checkbox. Look while paused: once the game runs, benches with no flagged bill drop their stacks, as they hold nothing their bills can use. Don't save afterwards.")]
    public static object StageIngredientStaging(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        [ToolParameter(Description = "Open a bill's details: tribalwear (flagged) or meal (not stageable). Omit for none.")] string openBill = null
    )
    {
        if (Find.CurrentMap == null)
        {
            return new { success = false, message = "No map is loaded" };
        }

        var map = Find.CurrentMap;
        StageSites.ClearOfVisitors(map);
        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
        {
            return new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
        }

        var stage = new ScenarioContext(bridge, map, sites[0], cancellationToken);
        var benches = new (Building Bench, string[] Stacks)[]
        {
            (stage.Build(ThingDef.Named("HandTailoringBench"), -6, 4), new[] { "Cloth" }),
            (stage.Build(ThingDef.Named("FueledSmithy"), 0, 4), new[] { "Steel", "WoodLog" }),
            (stage.Build(ThingDef.Named("HandTailoringBench"), 6, 4), new[] { "Cloth", "Leather_Plain", "WoolSheep", "Synthread", "DevilstrandCloth" }),
            (stage.Build(ThingDef.Named("TableStonecutter"), -6, -3), new[] { "ChunkGranite" }),
            (stage.Build(ThingDef.Named("FueledSmithy"), 0, -3, Rot4.East), new[] { "Steel", "ComponentIndustrial" }),
            (stage.Build(ThingDef.Named("ElectricSmelter"), 6, -3), new[] { "Gun_Revolver", "Gun_Autopistol" })
        };

        // Flagged bills on the tailoring benches and the stonecutter, made before their stacks go in so the stacks are held
        // for them: flagging a bill on a bench that already holds stacks for nothing would eject them
        Bill_Production AddBill(
            Building_WorkTable table,
            RecipeDef recipe,
            bool flagged
        )
        {
            var bill = (Bill_Production)recipe.MakeNewBill();
            table.BillStack.AddBill(bill);
            BillStaging.SetFlagged(bill, flagged);
            return bill;
        }

        RecipeDef Making(
            Thing bench,
            string product
        ) => bench.def.AllRecipes.First(recipe => recipe.ProducedThingDef?.defName == product);

        var tailor = (Building_WorkTable)benches[2].Bench;
        AddBill((Building_WorkTable)benches[0].Bench, Making(benches[0].Bench, "Apparel_TribalA"), true);
        AddBill((Building_WorkTable)benches[3].Bench, Making(benches[3].Bench, "BlocksGranite"), true);
        var tailorBill = AddBill(tailor, Making(tailor, "Apparel_TribalA"), true);

        // A second flagged bill waiting its turn and a plain bill on the 5-stack tailoring bench, for the bills tab's icons:
        // full on the bill staged for, faded on the waiting one, none on the plain one
        AddBill(tailor, tailorBill.recipe, true);
        AddBill(tailor, tailorBill.recipe, false);

        foreach (var (bench, stacks) in benches)
        {
            var comp = CompIngredientStaging.For(bench);
            foreach (var defName in stacks)
            {
                var def = ThingDef.Named(defName);
                var thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
                thing.stackCount = System.Math.Min(def.stackLimit, 40);
                comp.Staged.TryAdd(thing);
            }

            comp.Notify_ContentsChanged();
        }

        // With Neat Storage's workbench shelf loaded, a shelf holding its own stacks over the 1-stack and 5-stack tailoring
        // benches, to see that the two sets of stacks don't cover each other
        var shelf = DefDatabase<ThingDef>.GetNamedSilentFail("sbz_WorkbenchShelf");
        if (shelf != null)
        {
            foreach (var x in new[] { -6, 6 })
            {
                stage.Build(shelf, x, 4);
                stage.Place(ThingDefOf.Steel, x - 1, 4, stackCount: 30);
                stage.Place(ThingDefOf.MedicineIndustrial, x, 4, stackCount: 5);
                stage.Place(ThingDefOf.ComponentIndustrial, x + 1, 4, stackCount: 8);
            }
        }

        if (openBill is "tribalwear" or "meal")
        {
            var table = tailor;
            var bill = tailorBill;
            if (openBill == "meal")
            {
                table = (Building_WorkTable)stage.Build(ThingDef.Named("FueledStove"), 0, 10);
                bill = AddBill(table, DefDatabase<RecipeDef>.GetNamed("CookMealSimple"), false);
            }

            Find.WindowStack.Add(new Dialog_BillConfig(bill, table.Position));
        }

        Stage.Select(benches[2].Bench);
        Find.CameraDriver.JumpToCurrentMapLoc(sites[0]);

        return new
        {
            success = true,
            benches = benches.Select(entry => new
            {
                bench = entry.Bench.def.defName,
                rotation = entry.Bench.Rotation.ToStringHuman(),
                cells = entry.Bench.OccupiedRect().Cells.Count(),
                stacks = CompIngredientStaging.For(entry.Bench).Staged.Select(thing => thing.LabelCap.ToString())
            })
        };
    }

    [Tool("ordo/staging_state", Description = "Every staging workbench on every map: its position, the bill it stages for, which of its bills are flagged Pre-stage ingredients (and whether each could be), and the stacks it holds. Read-only.")]
    public static object StagingState()
    {
        return new
        {
            success = true,
            benches = Find.Maps.SelectMany(map => StagingTracker.For(map)?.Benches ?? new List<CompIngredientStaging>())
                .Select(comp =>
                {
                    var bills = (comp.parent as IBillGiver)?.BillStack.Bills ?? new List<Bill>();
                    return new
                    {
                        bench = comp.parent.ThingID,
                        map = comp.parent.Map?.ToString(),
                        position = comp.parent.Position.ToString(),
                        stagedFor = comp.StagedFor?.LabelCap.ToString(),
                        stagedForIndex = comp.StagedFor == null ? -1 : bills.IndexOf(comp.StagedFor),
                        bills = bills.Select((bill, index) => new
                        {
                            index,
                            label = bill.LabelCap.ToString(),
                            flagged = BillStaging.IsFlagged(bill),
                            canStage = BillStaging.CanStage(bill, out var reason),
                            reason,
                            suspended = bill.suspended,
                            shouldDoNow = bill.ShouldDoNow()
                        }).ToList(),
                        stacks = comp.Staged.Select(thing => new { thing = thing.ThingID, label = thing.LabelCap.ToString(), count = thing.stackCount }).ToList()
                    };
                }).ToList()
        };
    }
}
