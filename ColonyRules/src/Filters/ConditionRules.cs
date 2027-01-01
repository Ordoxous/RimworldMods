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
            if (!group.exhaustive || !group.members.Any(member => member.Defs.Any(off.Contains)))
                continue;

            var states = group.members.SelectMany(member => member.Defs).Where(state => CanApply(state, def)).ToList();
            if (states.Count > 0 && states.All(off.Contains))
                return true;
        }

        return false;
    }

    // The only one of its group among these, in a group that says nothing with one
    public static bool PointlessAlone(
        SpecialThingFilterDef condition,
        List<SpecialThingFilterDef> among
    ) => Groups.Any(group => group.notAlone && group.members.Any(member => member.Defs.Contains(condition)) &&
                             group.members.Count(member => member.Defs.Any(among.Contains)) < 2);

    public static string ShortLabel(
        SpecialThingFilterDef condition
    ) => Groups.SelectMany(group => group.members).FirstOrDefault(member => member.Defs.Contains(condition))?.label ?? condition.label;
}
