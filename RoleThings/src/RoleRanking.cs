using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

// How one colonist would do in a role
public class RoleRating
{
    public Pawn Pawn;

    // The colonist's best skill among those the role uses, or null when it uses none
    public SkillRecord Skill;
    public Precept_Role CurrentRole;

    // Work they do now that the role would stop
    public List<WorkTypeDef> Stops = new();

    // Why they can't be given the role, or null
    public string Blocked;

    // Work the role is about that they're incapable of, or null. The game allows it with a warning
    public string Incapable;
    public bool Holds;
    public bool Best;
    public float Score;

    public bool CanAssign => Blocked == null && !Holds;
    public int Level => Skill == null || Skill.TotallyDisabled ? 0 : Skill.Level;
}

// Everyone who could be considered for a role, best first
public class RoleRanking
{
    // In skill levels. A type of work given up costs a tenth of their level in it, and half a level when it uses no skill
    private const float UnskilledWorkCost = 0.5f;
    private const float SkilledWorkCost = 0.1f;
    private const float MaxWorkCost = 6f;
    private const float IncapableCost = 20f;
    private const float Lifetime = 0.5f;

    private static readonly Dictionary<Precept_Role, RoleRanking> Cache = new();

    public readonly Precept_Role Role;
    public readonly List<SkillDef> Skills;
    public readonly List<RoleRating> Ratings;
    private readonly float madeAt = Time.realtimeSinceStartup;

    private RoleRanking(
        Precept_Role role
    )
    {
        Role = role;
        Skills = RoleNeeds.SkillsFor(role);
        Ratings = Candidates().Select(Rate)
            .OrderBy(rating => rating.Blocked != null)
            .ThenByDescending(rating => rating.Score)
            .ThenBy(rating => rating.Pawn.thingIDNumber)
            .ToList();

        // Being first of one isn't being best
        var able = Ratings.Where(rating => rating.Blocked == null).ToList();
        if (able.Count > 1 && able[0].Incapable == null && able[0].Score > able[^1].Score)
            able[0].Best = true;
    }

    // Kept for half a second, since windows ask every frame
    public static RoleRanking For(
        Precept_Role role
    )
    {
        if (Cache.TryGetValue(role, out var ranking) && Time.realtimeSinceStartup - ranking.madeAt < Lifetime)
            return ranking;

        // Holds no role longer than it's looked at, so none outlives its game
        foreach (var old in Cache.Where(pair => Time.realtimeSinceStartup - pair.Value.madeAt >= Lifetime).Select(pair => pair.Key).ToList())
            Cache.Remove(old);
        return Cache[role] = new RoleRanking(role);
    }

    public static void ClearCache() => Cache.Clear();

    public RoleRating Of(
        Pawn pawn
    ) => Ratings.FirstOrDefault(rating => rating.Pawn == pawn);

    private static IEnumerable<Pawn> Candidates() =>
        PawnsFinder.AllMaps_FreeColonistsSpawned.Where(pawn => pawn.IsFreeNonSlaveColonist && pawn.skills != null).Distinct();

    private RoleRating Rate(
        Pawn pawn
    )
    {
        var rating = new RoleRating
        {
            Pawn = pawn,
            CurrentRole = pawn.Ideo?.GetRole(pawn),
            Holds = Role.IsAssigned(pawn),
            Skill = Skills.Select(skill => pawn.skills.GetSkill(skill)).Where(skill => skill != null)
                .OrderByDescending(Worth).FirstOrDefault(),
            Blocked = BlockedReason(pawn),
            Incapable = IncapableOf(pawn)
        };

        // The holder already gave the work up, so for them there's nothing to lose
        var settings = pawn.workSettings;
        if (settings is { EverWork: true })
            rating.Stops = Role.DisabledWorkTypes.Where(work => !pawn.WorkTypeIsDisabled(work) && settings.WorkIsActive(work)).ToList();

        rating.Score = (rating.Skill == null ? 0f : Worth(rating.Skill))
            - Mathf.Min(MaxWorkCost, rating.Stops.Sum(work => WorkCost(pawn, work)))
            - (rating.Incapable != null ? IncapableCost : 0f);
        return rating;
    }

    private static float Worth(
        SkillRecord skill
    ) => skill.TotallyDisabled ? 0f : skill.Level + Passions.Bonus(skill.passion);

    private static float WorkCost(
        Pawn pawn,
        WorkTypeDef work
    ) => work.relevantSkills.NullOrEmpty() ? UnskilledWorkCost : pawn.skills.AverageOfRelevantSkillsFor(work) * SkilledWorkCost;

    private string BlockedReason(
        Pawn pawn
    )
    {
        if (pawn.Ideo == null)
            return "Ordo_RoleThings_NoIdeo".Translate();
        if (Role.GetFirstUnmetRequirement(pawn) is { } unmet)
            return unmet.GetLabelCap(Role);
        return null;
    }

    private string IncapableOf(
        Pawn pawn
    )
    {
        var all = Role.def.roleRequiredWorkTags;
        if (all != WorkTags.None)
        {
            var missing = all.GetAllSelectedItems<WorkTags>().Where(tag => tag != WorkTags.None && pawn.WorkTagIsDisabled(tag)).ToList();
            return missing.Count > 0 ? Labels(missing) : null;
        }

        var any = Role.def.roleRequiredWorkTagAny.GetAllSelectedItems<WorkTags>().Where(tag => tag != WorkTags.None).ToList();
        return any.Count > 0 && any.All(tag => pawn.WorkTagIsDisabled(tag)) ? Labels(any) : null;
    }

    private static string Labels(
        IEnumerable<WorkTags> tags
    ) => tags.Select(tag => tag.LabelTranslated().ToString()).ToCommaList();
}
