using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.RoleThings;

// Which skills a role uses, read from its def so that other mods' roles work. The first of these that names any skill is used:
// the skills it requires, the work it requires, the stats it improves, the stats its rituals count, and Social for a leader
public static class RoleNeeds
{
    public static List<SkillDef> SkillsFor(
        Precept_Role role
    )
    {
        var def = role.def;
        var skills = def.roleRequirements.OfType<RoleRequirement_MinSkillAny>()
            .SelectMany(requirement => requirement.skills.Select(need => need.skill))
            .Distinct().ToList();
        if (skills.Count == 0)
            skills = SkillsOf(def.roleRequiredWorkTags | def.roleRequiredWorkTagAny);
        if (skills.Count == 0 && def.roleEffects != null)
            skills = SkillsOf(def.roleEffects.OfType<RoleEffect_PawnStatModifier>().Select(effect => effect.statDef));
        if (skills.Count == 0)
            skills = SkillsOf(RitualStats(role));
        if (skills.Count == 0 && def.leaderRole)
            skills.Add(SkillDefOf.Social);
        return skills;
    }

    private static List<SkillDef> SkillsOf(
        WorkTags tags
    )
    {
        if (tags == WorkTags.None)
            return new List<SkillDef>();

        return DefDatabase<SkillDef>.AllDefsListForReading.Where(skill => (skill.disablingWorkTags & tags) != 0)
            .Concat(DefDatabase<WorkTypeDef>.AllDefsListForReading.Where(work => (work.workTags & tags) != 0).SelectMany(work => work.relevantSkills))
            .Distinct().ToList();
    }

    private static List<SkillDef> SkillsOf(
        IEnumerable<StatDef> stats
    ) => stats.Where(stat => stat != null)
        .SelectMany(stat => (stat.skillNeedFactors ?? new List<SkillNeed>()).Concat(stat.skillNeedOffsets ?? new List<SkillNeed>()))
        .Select(need => need.skill).Where(skill => skill != null)
        .Distinct().ToList();

    // The stats of the role's holder that count towards the quality of the ideoligion's rituals, such as a leader's speech
    private static IEnumerable<StatDef> RitualStats(
        Precept_Role role
    ) =>
        from ritual in role.ideo.PreceptsListForReading.OfType<Precept_Ritual>()
        where ritual.behavior?.def.roles != null && ritual.outcomeEffect?.def.comps != null
        from ritualRole in ritual.behavior.def.roles
        where ritualRole.precept == role.def
        from comp in ritual.outcomeEffect.def.comps.OfType<RitualOutcomeComp_PawnStatScaled>()
        where comp.roleId == ritualRole.id
        select comp.statDef;
}
