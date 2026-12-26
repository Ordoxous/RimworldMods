using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>What the toggles (fresh, rotten, tainted...) mean for a kind of item, rather than for one thing.</summary>
public static class ConditionRules
{
    private static List<ConditionGroupDef> groups;

    public static List<ConditionGroupDef> Groups =>
        groups ??= DefDatabase<ConditionGroupDef>.AllDefs.OrderBy(group => group.order).ToList();

    // As ThingFilter.Allows(Thing), a toggle works only on things in its own category
    public static bool CanApply(
        SpecialThingFilterDef condition,
        ThingDef def
    ) => condition.parentCategory != null && def.IsWithinCategory(condition.parentCategory) && condition.Worker.CanEverMatch(def);

    /// <summary>
    /// True when no thing of this kind can be accepted with these toggles off: one of them always matches it, or it can only
    /// ever be in states that are all off. A meal is always fresh; a corpse is ruled out once fresh and rotten are both off.
    /// </summary>
    public static bool RulesOut(
        List<SpecialThingFilterDef> off,
        ThingDef def
    )
    {
        foreach (var condition in off)
        {
            if (condition.parentCategory != null && def.IsWithinCategory(condition.parentCategory) && condition.Worker.AlwaysMatches(def))
                return true;
        }

        foreach (var group in Groups)
        {
            if (!group.exhaustive || !group.members.Any(member => member.Def != null && off.Contains(member.Def)))
                continue;

            var states = group.members.Where(member => member.Def != null && CanApply(member.Def, def)).ToList();
            if (states.Count > 0 && states.All(member => off.Contains(member.Def)))
                return true;
        }

        return false;
    }

    public static string ShortLabel(
        SpecialThingFilterDef condition
    ) => Groups.SelectMany(group => group.members).FirstOrDefault(member => member.Def == condition)?.label ?? condition.label;
}
