using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.DrugPolicyUi;

// A ready-made group. Members are defNames, resolved without errors, so one def can list drugs from mods that aren't loaded.
public class DrugGroupDef : Def
{
    // Members, in the order pawns take them
    public List<string> drugs = new();

    // Every other policy drug with one of these chemicals joins after the listed drugs, in the drug policy's own order
    public List<string> chemicals = new();

    // Drugs the chemicals would add that stay out
    public List<string> exclude = new();

    // Position among the groups; the lowest claims a drug listed in two
    public int order;

    // The members as the def gives them, before the player's changes
    public IEnumerable<ThingDef> DefaultMembers()
    {
        var seen = new HashSet<ThingDef>();
        foreach (var name in drugs)
        {
            var drug = DefDatabase<ThingDef>.GetNamedSilentFail(name);
            if (drug != null && DrugGroups.IsPolicyDrug(drug) && seen.Add(drug))
                yield return drug;
        }

        if (chemicals.Count == 0)
            yield break;
        foreach (var drug in DrugGroups.AllPolicyDrugs)
        {
            var chemical = drug.GetCompProperties<CompProperties_Drug>()?.chemical;
            if (chemical != null && chemicals.Contains(chemical.defName) && !exclude.Contains(drug.defName) && seen.Add(drug))
                yield return drug;
        }
    }

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors())
            yield return error;
        if (drugs.Count == 0 && chemicals.Count == 0)
            yield return "lists no drugs and no chemicals";
        foreach (var name in drugs.GroupBy(name => name).Where(names => names.Count() > 1).Select(names => names.Key))
            yield return $"lists {name} twice";
    }
}
