using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.MechUpgradesUi;

public class WorldComponent_UpgradeDatabase : WorldComponent
{

    private List<UpgradePolicy> _policies = [];

    // The default policy of each mech type that has one, which its mechs without a policy follow
    private Dictionary<ThingDef, UpgradePolicy> _typeDefaults = new();

    private List<ThingDef> _typeDefaultKeys;

    private List<UpgradePolicy> _typeDefaultValues;

    // Whether the policy library has had its chance to fill this game, so it happens once: in a new game, or the first time
    // a save is loaded with the mod
    private bool _libraryOffered;

    /// <inheritdoc />
    public WorldComponent_UpgradeDatabase(World world) : base(world)
    {
    }

    public List<UpgradePolicy> GetPolicies() => _policies;

    public override void FinalizeInit(bool fromLoad)
    {
        base.FinalizeInit(fromLoad);
        if (_libraryOffered)
            return;

        _libraryOffered = true;
        PolicyLibrary.Seed(this, newGame: !fromLoad);
    }

    public UpgradePolicy TryCreate()
    {
        var id = _policies.Select(o => o.id).MaxByWithFallback(o => o) + 1;
        var policy = new UpgradePolicy(id, $"Upgrade Policy {id}");
        _policies.Add(policy);
        return policy;
    }

    public UpgradePolicy DefaultPolicy()
    {
        var policies = GetPolicies();
        return policies.FirstOrDefault() ?? TryCreate();
    }

    public void SetDefaultPolicy(UpgradePolicy policy)
    {
        // The default policy is the first in the list
        if (_policies.Remove(policy))
            _policies.Insert(0, policy);
    }

    /// <summary>The policy a mech type's mechs without a policy follow, whatever the "use the default policy" setting. Null if none.</summary>
    public UpgradePolicy TypeDefault(ThingDef mechDef) =>
        mechDef != null && _typeDefaults.TryGetValue(mechDef, out var policy) ? policy : null;

    /// <summary>Makes a policy the default for a mech type, replacing any other, or with null clears it.</summary>
    public void SetTypeDefault(ThingDef mechDef, UpgradePolicy policy)
    {
        if (policy == null)
            _typeDefaults.Remove(mechDef);
        else
            _typeDefaults[mechDef] = policy;

        // The type's unassigned mechs may follow another policy now, so they check at once, as on assigning a policy
        foreach (var comp in CompUpgradableMechWithPolicy.PlayerMechs().Where(c => c.Mech.def == mechDef && c.CurrentUpgradePolicy == null))
            comp.CheckNow();
        UpgradeStatus.Invalidate();
    }

    /// <summary>The mech types a policy is the default for, by label.</summary>
    public List<ThingDef> TypesDefaultingTo(UpgradePolicy policy) =>
        _typeDefaults.Where(kv => kv.Value == policy).Select(kv => kv.Key).OrderBy(d => d.label).ToList();

    public AcceptanceReport TryDelete(UpgradePolicy policy)
    {
        // Only living mechs block deletion. Dead ones are cleared below, as vanilla does for apparel policies
        foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
        {
            if (pawn.IsColonyMech && pawn.TryGetComp<CompUpgradableMechWithPolicy>(out var comp))
            {
                if (comp.CurrentUpgradePolicy == policy)
                    return new AcceptanceReport("OutfitInUse".Translate((NamedArgument)(Thing)pawn));
            }
        }

        foreach (var pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
        {
            if (pawn.IsColonyMech && pawn.TryGetComp<CompUpgradableMechWithPolicy>(out var comp))
            {
                if (comp.CurrentUpgradePolicy == policy)
                    comp.CurrentUpgradePolicy = null;
            }
        }

        foreach (var mechDef in TypesDefaultingTo(policy))
            _typeDefaults.Remove(mechDef);

        _policies.Remove(policy);
        return AcceptanceReport.WasAccepted;
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref _policies, "policies", LookMode.Deep);
        Scribe_Collections.Look(ref _typeDefaults, "typeDefaults", LookMode.Def, LookMode.Reference, ref _typeDefaultKeys, ref _typeDefaultValues);
        Scribe_Values.Look(ref _libraryOffered, "libraryOffered");

        // An older save has none, and a removed mod's mech type loads as null
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            _typeDefaults ??= new Dictionary<ThingDef, UpgradePolicy>();
            _typeDefaults.RemoveAll(kv => kv.Key == null || kv.Value == null);
        }
    }
}
