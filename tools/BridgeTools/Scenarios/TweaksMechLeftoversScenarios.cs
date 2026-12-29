using System;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Things in a mech's inventory that Pick Up And Haul doesn't list as hauled (MechLeftovers, setting MechsUnloadLeftovers).
// They're put straight in the inventory, which is how the stuck ones look in a save: held, and on no mod's list.
public static partial class TweaksScenarios
{
    private const string PickUpAndHaulId = "MemeGoddess.PickUpAndHaul";

    private const string ApexMechanoidsMod = "mortis.apexmechanoids";

    private static Thing PutInInventory(
        ScenarioContext context,
        Pawn mech,
        ThingDef def,
        int count
    )
    {
        var thing = ThingMaker.MakeThing(def);
        thing.stackCount = count;
        context.Check($"{def.label} x{count} is in {mech.LabelShort}'s inventory", mech.inventory.innerContainer.TryAdd(thing, false));
        return thing;
    }

    private static Pawn LeftoversMech(
        ScenarioContext context,
        string kind = "Mech_Lifter"
    )
    {
        var mechanitor = context.Worker(-8, 0);
        mechanitor.health.AddHediff(HediffDefOf.MechlinkImplant, mechanitor.health.hediffSet.GetBrain());
        mechanitor.drafter.Drafted = true;
        return context.ControlledMech(kind, mechanitor, 4, -4);
    }

    private static int StoredCount(
        Map map,
        IntVec3 cell,
        ThingDef def
    ) => cell.GetThingList(map).Where(thing => thing.def == def).Sum(thing => thing.stackCount);

    // Idle: with storage it's put there, without it's dropped. Off, it stays, which is the bug itself
    private static async Task MechLeftoversIdle(
        ScenarioContext context,
        bool on,
        bool storage
    )
    {
        await WithSetting("MechsUnloadLeftovers", on ? "true" : "false", async () =>
        {
            var mech = LeftoversMech(context);
            var cell = context.Cell(-4, -4);
            var zone = storage ? NoStorageZone(context.Map, cell, StorageSettingsPreset.DefaultStockpile) : null;
            try
            {
                var steel = PutInInventory(context, mech, ThingDefOf.Steel, 37);
                if (!on)
                {
                    await context.Step(3000);
                    context.Check($"it still holds the steel: job {mech.CurJobDef}", mech.inventory.innerContainer.Contains(steel));
                    return;
                }

                if (storage)
                {
                    await context.Until("the steel is in the stockpile", () => StoredCount(context.Map, cell, ThingDefOf.Steel) == 37, 3000);
                }
                else
                {
                    await context.Until("the steel is dropped", () => steel.Spawned && steel.stackCount == 37, 3000);
                }

                context.Check("its inventory is empty", mech.inventory.innerContainer.Count == 0);
            }
            finally
            {
                zone?.Delete();
            }
        });
    }

    // A dormant mech, as the reported one was, gets up, puts it away and shuts down again
    private static async Task MechLeftoversDormant(
        ScenarioContext context
    )
    {
        var mech = LeftoversMech(context);
        var cell = context.Cell(-4, -4);
        var zone = NoStorageZone(context.Map, cell, StorageSettingsPreset.DefaultStockpile);
        try
        {
            mech.GetMechControlGroup().SetWorkMode(MechWorkModeDefOf.SelfShutdown);
            if (!await context.Until("the mech shuts itself down", () => mech.CurJobDef == JobDefOf.SelfShutdown, 3000))
            {
                return;
            }

            PutInInventory(context, mech, ThingDefOf.Steel, 37);
            mech.jobs.EndCurrentJob(Verse.AI.JobCondition.InterruptForced);
            await context.Until("the steel is in the stockpile", () => StoredCount(context.Map, cell, ThingDefOf.Steel) == 37, 3000);
            await context.Until("it shuts down again", () => mech.CurJobDef == JobDefOf.SelfShutdown, 3000);
        }
        finally
        {
            zone.Delete();
        }
    }

    // What the player set as not for sale was put there on purpose; the rest still goes
    private static async Task MechLeftoversNotForSale(
        ScenarioContext context
    )
    {
        var mech = LeftoversMech(context);
        var kept = ThingMaker.MakeThing(ThingDefOf.MedicineHerbal);
        mech.inventory.TryAddItemNotForSale(kept);
        var steel = PutInInventory(context, mech, ThingDefOf.Steel, 37);
        await context.Until("the steel is dropped", () => !mech.inventory.innerContainer.Contains(steel), 3000);
        await context.Step(3000);
        context.Check("the medicine not for sale is still held", mech.inventory.innerContainer.Contains(kept));
    }

    // A Frostivus keeps food in its inventory to keep it cold
    private static async Task MechLeftoversApex(
        ScenarioContext context
    )
    {
        var kind = DefDatabase<PawnKindDef>.AllDefs.FirstOrDefault(def => def.defName.Contains("Frostivus"));
        context.Check($"there's a Frostivus kind: {kind?.defName}", kind != null);
        if (kind == null)
        {
            return;
        }

        var mech = LeftoversMech(context, kind.defName);
        var meal = PutInInventory(context, mech, ThingDefOf.MealSimple, 5);
        await context.Step(3000);
        context.Check($"it still holds the meals: job {mech.CurJobDef}", mech.inventory.innerContainer.Contains(meal));
    }

    // A level is a pocket map, not a player home by itself
    private static async Task LevelsMechLeftovers(
        ScenarioContext context
    )
    {
        var mech = LeftoversMech(context);
        using var level = new UpperLevel(context);
        level.MoveHere(mech.GetOverseer(), context.Cell(3, 3));
        level.MoveHere(mech, context.Cell(4, 11));
        var cell = context.Cell(10, 10);
        NoStorageZone(level.Map, cell, StorageSettingsPreset.DefaultStockpile);
        PutInInventory(context, mech, ThingDefOf.Steel, 37);
        await context.Until("the steel is in the stockpile upstairs", () => StoredCount(level.Map, cell, ThingDefOf.Steel) == 37, 4000);
        context.Check("its inventory is empty", mech.inventory.innerContainer.Count == 0);
    }
}
