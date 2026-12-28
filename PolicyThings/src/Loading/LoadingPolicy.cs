using RimWorld;
using Verse;

namespace Ordo.PolicyThings;

// What a shuttle is kept loaded with
public class LoadingPolicy : Policy
{
    public const float DefaultFreeMass = 100f;
    public const float MaxFreeMass = 500f;

    public ThingFilter filter = new();

    // Only items in a stockpile or on a shelf. Off, anything in the home area goes too, as in the game's own load window:
    // gear a colonist has just taken off, for one.
    public bool storedOnly = true;

    // Mass kept clear of cargo, in kg, for the pilot and passengers
    public float freeMass = DefaultFreeMass;

    // A deleted policy, which a shuttle may still point at until it next looks
    public bool deleted;

    public LoadingPolicy()
    {
    }

    public LoadingPolicy(
        int id,
        string label
    ) : base(id, label)
    {
    }

    public override string LoadKey => "Ordo_LoadingPolicy";

    public override void CopyFrom(
        Policy other
    )
    {
        if (other is not LoadingPolicy policy)
            return;
        filter.CopyAllowancesFrom(policy.filter);
        storedOnly = policy.storedOnly;
        freeMass = policy.freeMass;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref filter, "filter");
        Scribe_Values.Look(ref storedOnly, "storedOnly", true);
        Scribe_Values.Look(ref freeMass, "freeMass", DefaultFreeMass);
        filter ??= new ThingFilter();
    }
}
