using System.Collections.Generic;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>Toggles (<see cref="SpecialThingFilterDef"/>) shown side by side. See Defs/ConditionGroups.xml.</summary>
public class ConditionGroupDef : Def
{
    public float order;
    public bool exhaustive;
    public List<ConditionMember> members = new();
}

public class ConditionMember
{
    [NoTranslate]
    public string filter;

    [MustTranslate]
    public string label;

    [Unsaved]
    private bool resolved;

    [Unsaved]
    private SpecialThingFilterDef def;

    // Null when the mod that adds it isn't loaded
    public SpecialThingFilterDef Def
    {
        get
        {
            if (!resolved)
            {
                def = DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail(filter);
                resolved = true;
            }

            return def;
        }
    }
}
