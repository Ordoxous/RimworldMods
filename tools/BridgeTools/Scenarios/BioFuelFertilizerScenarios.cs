using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.BioFuelFertilizer;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

public static class BioFuelFertilizerScenarios
{
    // Suites: "setup" for the comps and patch, "fertility" for the bonus, "fuel" for burning it, "ai" for delivery
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, "Ordo.BioFuelFertilizer")),
        new("setup_growers_take_biopacks", "setup", GrowersTakeBiopacks),
        new("fertility_bonus_while_fueled", "fertility", BonusWhileFueled),
        new("fuel_burns_while_powered", "fuel", BurnsWhilePowered),
        new("fuel_pot_burns_without_power", "fuel", PotBurns),
        new("fuel_settings_change_capacity", "fuel setup", SettingsChangeCapacity),
        new("ai_hauler_delivers_biopacks", "ai", HaulerDelivers)
    };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static CompBiopackFertilizer FuelOf(
        Thing grower
    ) => grower.TryGetComp<CompBiopackFertilizer>();

    private static Task GrowersTakeBiopacks(
        ScenarioContext context
    )
    {
        var biopack = Def("VRecyclingE_ReclaimedBiopack");
        foreach (var grower in DefDatabase<ThingDef>.AllDefs.Where(def => def.thingClass != null && typeof(Building_PlantGrower).IsAssignableFrom(def.thingClass)))
        {
            var props = grower.GetCompProperties<CompProperties_BiopackFertilizer>();
            context.Check($"{grower.defName} has the biopack comp", props != null);
            if (props == null)
                continue;
            context.Check($"{grower.defName} takes only biopacks", props.fuelFilter.Allows(biopack) && props.fuelFilter.AllowedDefCount == 1);
            context.Check($"{grower.defName} ticks, so it burns its fuel; tickerType {grower.tickerType}", grower.tickerType != TickerType.Never);
            context.Check($"{grower.defName} has one refuelable comp",
                grower.comps.Count(comp => comp is CompProperties_Refuelable) == 1);
        }

        var basin = Def("HydroponicsBasin").GetCompProperties<CompProperties_BiopackFertilizer>();
        context.Check($"a 1x4 basin holds 10 biopacks and uses 0.4 a day; holds {basin?.fuelCapacity}, uses {basin?.fuelConsumptionRate}",
            basin != null && Mathf.Approximately(basin.fuelCapacity, 10f) && Mathf.Approximately(basin.fuelConsumptionRate, 0.4f));

        context.Check($"the stain under fueled plants loaded its pools; {BiopackStain.Graphic.SubGraphicsCount} of them",
            BiopackStain.Graphic.SubGraphicsCount > 0 && BiopackStain.Graphic.SubGraphicAtIndex(0).MatSingle.mainTexture != BaseContent.BadTex);

        var original = AccessTools.Method(typeof(FertilityGrid), nameof(FertilityGrid.CalculateFertilityAt));
        context.Check("FertilityGrid.CalculateFertilityAt has the mod's postfix",
            Harmony.GetPatchInfo(original)?.Postfixes.Any(patch => patch.owner == "Ordo.BioFuelFertilizer") == true);
        return Task.CompletedTask;
    }

    private static Task BonusWhileFueled(
        ScenarioContext context
    )
    {
        var basin = context.Build(Def("HydroponicsBasin"), 0, 0, Rot4.North, powered: true);
        var pot = context.Build(Def("PlantPot"), 4, 0);
        var grid = context.Map.fertilityGrid;
        var multiplier = BioFuelFertilizerMod.Settings.FertilityMultiplier;

        context.Check($"an empty basin has its own fertility; {grid.FertilityAt(basin.Position)}", Mathf.Approximately(grid.FertilityAt(basin.Position), 2.8f));

        FuelOf(basin).Refuel(1f);
        FuelOf(pot).Refuel(1f);
        foreach (var cell in basin.OccupiedRect())
            context.Check($"a fueled basin's cell {cell} gets x{multiplier}; {grid.FertilityAt(cell)}", Mathf.Approximately(grid.FertilityAt(cell), 2.8f * multiplier));
        context.Check($"a fueled pot gets x{multiplier}; {grid.FertilityAt(pot.Position)}", Mathf.Approximately(grid.FertilityAt(pot.Position), multiplier));
        context.Check($"soil beside them is unchanged; {grid.FertilityAt(context.Cell(8, 0))}", Mathf.Approximately(grid.FertilityAt(context.Cell(8, 0)), context.Cell(8, 0).GetTerrain(context.Map).fertility));

        FuelOf(basin).ConsumeFuel(FuelOf(basin).Fuel);
        context.Check($"an emptied basin loses the bonus; {grid.FertilityAt(basin.Position)}", Mathf.Approximately(grid.FertilityAt(basin.Position), 2.8f));
        return Task.CompletedTask;
    }

    private static async Task BurnsWhilePowered(
        ScenarioContext context
    )
    {
        var basin = context.Build(Def("HydroponicsBasin"), 0, 0, Rot4.North, powered: true);
        var fuel = FuelOf(basin);
        fuel.Refuel(5f);

        // 0.4 a day is 1/150000 a tick
        await context.Step(GenDate.TicksPerDay / 4);
        context.Check($"a powered basin burns 0.1 in a quarter day; has {fuel.Fuel}", Mathf.Abs(fuel.Fuel - 4.9f) < 0.01f);

        Stage.Power(basin, false);
        var before = fuel.Fuel;
        await context.Step(GenDate.TicksPerDay / 4);
        context.Check($"a basin without power burns nothing; {before} then {fuel.Fuel}", Mathf.Approximately(fuel.Fuel, before));
    }

    private static async Task PotBurns(
        ScenarioContext context
    )
    {
        var pot = context.Build(Def("PlantPot"), 0, 0);
        var fuel = FuelOf(pot);
        fuel.Refuel(1f);

        await context.Step(GenDate.TicksPerDay / 4);
        context.Check($"a plant pot burns 0.025 in a quarter day; has {fuel.Fuel}", Mathf.Abs(fuel.Fuel - 0.975f) < 0.005f);
    }

    private static Task SettingsChangeCapacity(
        ScenarioContext context
    )
    {
        var settings = BioFuelFertilizerMod.Settings;
        var (capacity, rate) = (settings.FuelCapacityPerCell, settings.FuelConsumptionRatePerCell);
        try
        {
            settings.FuelCapacityPerCell = 5f;
            settings.FuelConsumptionRatePerCell = 0.5f;
            BiopackFertilizer.ApplySettings();

            var props = Def("HydroponicsBasin").GetCompProperties<CompProperties_BiopackFertilizer>();
            context.Check($"new settings reach the basin: holds {props.fuelCapacity}, uses {props.fuelConsumptionRate}",
                Mathf.Approximately(props.fuelCapacity, 20f) && Mathf.Approximately(props.fuelConsumptionRate, 2f));
        }
        finally
        {
            (settings.FuelCapacityPerCell, settings.FuelConsumptionRatePerCell) = (capacity, rate);
            BiopackFertilizer.ApplySettings();
        }
        return Task.CompletedTask;
    }

    private static async Task HaulerDelivers(
        ScenarioContext context
    )
    {
        var basin = context.Build(Def("HydroponicsBasin"), 0, 0, Rot4.North, powered: true);
        context.Place(Def("VRecyclingE_ReclaimedBiopack"), 6, 0, stackCount: 5);
        context.Place(Def("VRecyclingE_ReclaimedBiopack"), 6, 2, stackCount: 5);
        var hauler = context.Worker(8, 0, WorkTypeDefOf.Hauling);
        await context.Step(60);

        var fuel = FuelOf(basin);
        var inGroup = context.Map.listerThings.ThingsInGroup(ThingRequestGroup.Refuelable).Contains(basin);
        JobFailReason.Clear();
        var canRefuel = RefuelWorkGiverUtility.CanRefuel(hauler, basin);
        var reason = JobFailReason.Reason;
        var bestFuel = RefuelWorkGiverUtility.FindBestFuel(hauler, basin);
        var diagnosis = $"inGroup={inGroup} shouldAuto={fuel.ShouldAutoRefuelNow} allowAuto={fuel.allowAutoRefuel} canRefuel={canRefuel} "
                        + $"reason={reason} bestFuel={bestFuel} {Stage.Describe(hauler)}";

        // Biopacks stack to 5, so one trip brings 5 of the basin's 10, and the game refuels again only below 30%
        await context.Until($"a hauler brings a stack of biopacks; {diagnosis}", () => fuel.Fuel >= 5f, GenDate.TicksPerHour * 6);
        context.Check($"the fueled basin gives the bonus; {context.Map.fertilityGrid.FertilityAt(basin.Position)}",
            context.Map.fertilityGrid.FertilityAt(basin.Position) > 2.8f);
    }
}
