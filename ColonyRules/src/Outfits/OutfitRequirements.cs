using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// Apparel an outfit's wearers must have: a royal title's (Royalty) or an Ideology role's. An outfit names one by key,
// "title:<RoyalTitleDef>" or "role:<PreceptDef>", and is checked against its requirements the way the game checks a
// pawn's worn apparel (ApparelRequirement.IsMet).
public static class OutfitRequirements
{
    private const string TitlePrefix = "title:";
    private const string RolePrefix = "role:";

    // Everything that can be checked for in this game, as (key, label)
    public static List<(string key, string label)> Options()
    {
        var options = new List<(string, string)>();
        if (ModsConfig.RoyaltyActive)
        {
            foreach (var title in DefDatabase<RoyalTitleDef>.AllDefs.Where(t => !t.requiredApparel.NullOrEmpty()).OrderBy(t => t.seniority))
            {
                options.Add((TitlePrefix + title.defName, title.LabelCap));
            }
        }

        foreach (var role in Roles())
        {
            options.Add((RolePrefix + role.def.defName, role.LabelCap));
        }

        return options;
    }

    // The player's ideoligions' roles with apparel requirements; they differ between ideoligions and games
    private static IEnumerable<Precept_Role> Roles()
    {
        if (!ModsConfig.IdeologyActive || Faction.OfPlayerSilentFail?.ideos == null)
        {
            return Enumerable.Empty<Precept_Role>();
        }

        return Faction.OfPlayer.ideos.AllIdeos
            .SelectMany(i => i.PreceptsListForReading.OfType<Precept_Role>())
            .Where(r => !r.ApparelRequirements.NullOrEmpty());
    }

    public static string Label(
        string key
    )
    {
        if (key.NullOrEmpty())
        {
            return "Ordo.OutfitPlanner.CheckNone".Translate();
        }

        return Options().FirstOrDefault(o => o.key == key).label ?? key.Substring(key.IndexOf(':') + 1);
    }

    // The requirements behind a key, or none when it names nothing in this game
    public static List<ApparelRequirement> Requirements(
        string key
    )
    {
        if (key.NullOrEmpty())
        {
            return new List<ApparelRequirement>();
        }

        if (key.StartsWith(TitlePrefix))
        {
            return DefDatabase<RoyalTitleDef>.GetNamedSilentFail(key.Substring(TitlePrefix.Length))?.requiredApparel ?? new List<ApparelRequirement>();
        }

        var name = key.Substring(RolePrefix.Length);
        return Roles().FirstOrDefault(r => r.def.defName == name)?.ApparelRequirements.Select(r => r.requirement).Where(r => r != null).ToList()
            ?? new List<ApparelRequirement>();
    }

    // As ApparelRequirement.IsMet, over apparel defs instead of a pawn's worn apparel
    public static bool Met(
        ApparelRequirement requirement,
        IEnumerable<ThingDef> things
    )
    {
        foreach (var thing in things)
        {
            if (!requirement.bodyPartGroupsMatchAny.Any(g => thing.apparel.bodyPartGroups.Contains(g)))
            {
                continue;
            }

            var tags = thing.apparel.tags ?? new List<string>();
            if (requirement.requiredDefs?.Contains(thing) == true
                || requirement.requiredTags?.Any(tags.Contains) == true
                || requirement.allowedTags?.Any(tags.Contains) == true)
            {
                return true;
            }
        }

        return false;
    }

    // What would meet a requirement, for the warning: its group label, or a few of the apparel it accepts
    public static string Describe(
        ApparelRequirement requirement
    )
    {
        if (!requirement.groupLabel.NullOrEmpty())
        {
            return requirement.groupLabel;
        }

        var some = requirement.AllRequiredApparel().Select(t => t.label).Distinct().Take(4).ToList();
        return some.Count > 0 ? some.ToCommaListOr() : requirement.ToString();
    }

    // The unmet requirements, described
    public static List<string> Missing(
        Outfit outfit
    )
    {
        var things = outfit.UsableItems.Select(i => i.Thing).ToList();
        return Requirements(outfit.requirementFor).Where(r => !Met(r, things)).Select(Describe).ToList();
    }
}
