using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>Toggles (<see cref="SpecialThingFilterDef"/>) shown side by side. See Defs/ConditionGroups.xml.</summary>
public class ConditionGroupDef : Def
{
    public float order;
    public bool exhaustive;
    public bool notAlone;
    public List<ConditionMember> members = new();
}

public class ConditionMember
{
    // One defName, or several with commas between: one toggle for all of them
    [NoTranslate]
    public string filter;

    [MustTranslate]
    public string label;

    [Unsaved]
    private List<SpecialThingFilterDef> defs;

    // Without those of mods that aren't loaded
    public List<SpecialThingFilterDef> Defs => defs ??= filter.Split(',')
        .Select(name => DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail(name.Trim()))
        .Where(def => def != null)
        .ToList();
}
