using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BioFuelFertilizer;

public class CompProperties_BiopackFertilizer : CompProperties_Refuelable
{
    public CompProperties_BiopackFertilizer()
    {
        compClass = typeof(CompBiopackFertilizer);
    }
}

// The stain a fueled grower shows under its plants: vomit's soft pools, tinted the green of nutrient sludge and half
// see-through. Loaded here, as graphics must be loaded on the main thread at startup.
[StaticConstructorOnStartup]
public static class BiopackStain
{
    public static readonly Graphic_Random Graphic = (Graphic_Random)GraphicDatabase.Get<Graphic_Random>(
        "Things/Filth/PoolSoft", ShaderDatabase.Transparent, Vector2.one, new Color(0.36f, 0.5f, 0.16f, 0.5f));
}

// A refuelable that burns its biopacks on whatever tick its grower gets. Vanilla CompRefuelable burns fuel only in
// CompTick, which growers on rare ticks never get. While it has fuel, a stain of biopack sludge is printed under the plant
// on each cell.
public class CompBiopackFertilizer : CompRefuelable
{
    // A grower's own image is printed sloping up by 0.01 from its bottom edge to its top (Printer_Plane's default
    // topVerticesAltitudeBias), so the stain goes just above that to show over all of it. Plants draw over it: they're at a
    // higher layer (pots) or slope up by 0.1 from the grower's altitude (basins), so only the base of a stem is under it.
    private const float StainAltitude = 0.0105f;

    private CompPowerTrader power;
    private bool printedFueled;

    public override void PostSpawnSetup(
        bool respawningAfterLoad
    )
    {
        base.PostSpawnSetup(respawningAfterLoad);
        power = parent.GetComp<CompPowerTrader>();
    }

    public override void CompTick()
    {
        Burn(1);
    }

    public override void CompTickRare()
    {
        Burn(GenTicks.TickRareInterval);
    }

    public override void CompTickLong()
    {
        Burn(GenTicks.TickLongInterval);
    }

    // Refuelling and running out
    public override void ReceiveCompSignal(
        string signal
    )
    {
        base.ReceiveCompSignal(signal);
        RefreshStain();
    }

    public override void PostPrintOnto(
        SectionLayer layer
    )
    {
        base.PostPrintOnto(layer);
        printedFueled = HasFuel;
        if (!printedFueled)
            return;

        // The pool fills about 60% of its texture. A pot holds its soil in a small bowl; a basin's channel fills its cell.
        var size = parent.def.size == IntVec2.One ? 0.7f : 1.4f;
        var stain = BiopackStain.Graphic;
        foreach (var cell in parent.OccupiedRect())
        {
            // Seeded by the cell, so each cell keeps its pool and turn whenever the grower is reprinted
            Rand.PushState(cell.GetHashCode());
            var material = stain.SubGraphicAtIndex(Rand.Range(0, stain.SubGraphicsCount)).MatSingle;
            var center = cell.ToVector3Shifted();
            center.y = parent.def.Altitude + StainAltitude;
            Printer_Plane.PrintPlane(layer, center, new Vector2(size, size), material, Rand.Range(0f, 360f), Rand.Bool, topVerticesAltitudeBias: 0f);
            Rand.PopState();
        }
    }

    // A powered grower burns nothing while its power is off
    private void Burn(
        int ticks
    )
    {
        if (power is not { PowerOn: false })
            ConsumeFuel(Props.fuelConsumptionRate * ticks / GenDate.TicksPerDay);
        RefreshStain();
    }

    // Reprint the grower when its fuel comes or goes, which also covers a vacuum, since HasFuel checks for one
    private void RefreshStain()
    {
        if (parent.Spawned && HasFuel != printedFueled)
            parent.DirtyMapMesh(parent.Map);
    }
}
