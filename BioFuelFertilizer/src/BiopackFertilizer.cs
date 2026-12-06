using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BioFuelFertilizer;

// Gives every plant grower a biopack fuel comp, and fueled growers a fertility multiplier. The comp is added here,
// after defs finish loading, rather than by an XML patch: it reaches every Building_PlantGrower subclass from any mod,
// and it comes after Dubs Bad Hygiene's own grower setup, so that can't remove it.
[StaticConstructorOnStartup]
public static class BiopackFertilizer
{
    private const string BiopackDefName = "VRecyclingE_ReclaimedBiopack";

    private static readonly List<(ThingDef grower, CompProperties_BiopackFertilizer props)> Fueled = [];

    static BiopackFertilizer()
    {
        var biopack = DefDatabase<ThingDef>.GetNamedSilentFail(BiopackDefName);
        if (biopack == null)
        {
            Log.Error($"[BioFuelFertilizer] Couldn't find {BiopackDefName}, so growers take no biopacks.");
            return;
        }

        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (def.thingClass == null || !typeof(Building_PlantGrower).IsAssignableFrom(def.thingClass))
                continue;

            // Dubs Bad Hygiene's hydroponics setting gives powered growers a water tank; a thing has room for one
            if (def.HasAssignableCompFrom(typeof(CompRefuelable)))
            {
                Log.Message($"[BioFuelFertilizer] {def.defName} already takes fuel, so it takes no biopacks.");
                continue;
            }

            AddComp(def, biopack);
        }

        ApplySettings();

        var harmony = new Harmony(typeof(BiopackFertilizer).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(FertilityGrid), nameof(FertilityGrid.CalculateFertilityAt)),
            "FertilityGrid.CalculateFertilityAt",
            "fueled growers give no fertility bonus",
            postfix: new HarmonyMethod(typeof(BiopackFertilizer), nameof(Postfix_CalculateFertilityAt))
        );
    }

    // Capacity and use scale with the grower's area, so they're set again whenever the settings change
    public static void ApplySettings()
    {
        var settings = BioFuelFertilizerMod.Settings;
        foreach (var (grower, props) in Fueled)
        {
            props.fuelCapacity = settings.FuelCapacityPerCell * grower.size.Area;
            props.fuelConsumptionRate = settings.FuelConsumptionRatePerCell * grower.size.Area;
        }
    }

    private static void AddComp(
        ThingDef def,
        ThingDef biopack
    )
    {
        var props = new CompProperties_BiopackFertilizer
        {
            fuelFilter = new ThingFilter(),
            fuelLabel = biopack.LabelCap,
            fuelGizmoLabel = biopack.LabelCap,
            showAllowAutoRefuelToggle = true,
            // Running dry is normal for an optional fertilizer, so no out-of-fuel icon on every empty basin
            drawOutOfFuelOverlay = false,
        };
        props.fuelFilter.SetAllow(biopack, true);

        def.comps.Add(props);

        // Plant pots never tick, and the comp burns its fuel on the grower's ticks
        if (def.tickerType == TickerType.Never)
            def.tickerType = TickerType.Rare;

        Fueled.Add((def, props));
    }

    private static void Postfix_CalculateFertilityAt(
        IntVec3 loc,
        ref float __result,
        Map ___map
    )
    {
        if (loc.GetEdifice(___map) is Building_PlantGrower grower
            && grower.GetComp<CompBiopackFertilizer>() is { HasFuel: true })
        {
            __result *= BioFuelFertilizerMod.Settings.FertilityMultiplier;
        }
    }
}
