using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.PolicyThings;

// The save's loading policies. Which policy a shuttle uses is kept on the shuttle (CompLoadingPolicy).
public class LoadingPolicies : GameComponent
{
    private List<LoadingPolicy> policies = new();
    private int nextId = 1;
    private bool starterMade;

    // The policy a newly built shuttle starts with, or null for none
    public LoadingPolicy forNewShuttles;

    // Goes up with every edit, so shuttles look again at once rather than at their next turn
    public int version;

    private static ThingFilter loadable;

    public LoadingPolicies(
        Game game
    )
    {
    }

    public static LoadingPolicies Instance => Current.Game?.GetComponent<LoadingPolicies>();

    public List<LoadingPolicy> All => policies;

    // Everything a transporter can take: what the policy window's filter lists
    public static ThingFilter Loadable
    {
        get
        {
            if (loadable != null)
                return loadable;
            loadable = new ThingFilter();
            foreach (var def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def.canLoadIntoCaravan && ((def.category == ThingCategory.Item && def.EverHaulable) || def.Minifiable) && !def.thingCategories.NullOrEmpty())
                    loadable.SetAllow(def, true);
            }

            return loadable;
        }
    }

    public LoadingPolicy MakeNew(
        string label = null
    )
    {
        var id = nextId++;
        var policy = new LoadingPolicy(id, label ?? "Ordo_PolicyThings_NewPolicyName".Translate(id).ToString());
        policies.Add(policy);
        return policy;
    }

    public void Delete(
        LoadingPolicy policy
    )
    {
        policies.Remove(policy);
        policy.deleted = true;
        if (forNewShuttles == policy)
            forNewShuttles = null;
        version++;
    }

    public static IEnumerable<CompLoadingPolicy> Users(
        LoadingPolicy policy
    ) => Find.Maps.SelectMany(map => map.listerThings.ThingsInGroup(ThingRequestGroup.Transporter))
        .Select(thing => thing.TryGetComp<CompLoadingPolicy>()).Where(comp => comp != null && comp.Policy == policy);

    // Every save starts with one policy, used by nothing until it's picked: apparel and weapons below excellent, leaving out
    // what no trader takes (biocoded, or worn by a corpse)
    private void MakeStarter()
    {
        starterMade = true;
        var policy = MakeNew("Ordo_PolicyThings_StarterName".Translate());
        policy.filter.SetAllow(ThingCategoryDefOf.Apparel, true);
        policy.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
        policy.filter.AllowedQualityLevels = new QualityRange(QualityCategory.Awful, QualityCategory.Good);
        foreach (var name in new[] { "AllowBiocodedWeapons", "AllowBiocodedApparel", "AllowDeadmansApparel" })
        {
            var special = DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail(name);
            if (special != null)
                policy.filter.SetAllow(special, false);
        }
    }

    public override void FinalizeInit()
    {
        if (!starterMade)
            MakeStarter();
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref policies, "policies", LookMode.Deep);
        Scribe_Values.Look(ref nextId, "nextId", 1);
        Scribe_Values.Look(ref starterMade, "starterMade");
        Scribe_References.Look(ref forNewShuttles, "forNewShuttles");
        policies ??= new List<LoadingPolicy>();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            policies.RemoveAll(policy => policy == null);
    }
}
