using RimWorld;
using Verse;

namespace Ordo.BioFuelFertilizer;

public class CompProperties_BiopackFertilizer : CompProperties_Refuelable
{
    public CompProperties_BiopackFertilizer()
    {
        compClass = typeof(CompBiopackFertilizer);
    }
}

// A refuelable that burns its biopacks on whatever tick its grower gets. Vanilla CompRefuelable burns fuel only in
// CompTick, which growers on rare ticks never get.
public class CompBiopackFertilizer : CompRefuelable
{
    private CompPowerTrader power;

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

    // A powered grower burns nothing while its power is off
    private void Burn(
        int ticks
    )
    {
        if (power is { PowerOn: false })
            return;

        ConsumeFuel(Props.fuelConsumptionRate * ticks / GenDate.TicksPerDay);
    }
}
