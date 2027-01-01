using System.Collections.Generic;
using System.Linq;
using Ordo.DrugPolicyUi;
using RimWorld;
using Verse;

namespace Ordo.PolicyThings;

// What making one policy as another would change in it, in words
public static class PolicyDifferences
{
    private const int MaxNamed = 5;

    public static List<string> Between(
        Policy old,
        Policy now
    )
    {
        var found = new List<string>();
        switch (old, now)
        {
            case (ApparelPolicy a, ApparelPolicy b):
                Filters(a.filter, b.filter, found);
                Exceptions(ApparelExceptions.Of(a), ApparelExceptions.Of(b), found);
                break;
            case (FoodPolicy a, FoodPolicy b):
                Filters(a.filter, b.filter, found);
                break;
            case (ReadingPolicy a, ReadingPolicy b):
                Filters(a.defFilter, b.defFilter, found);
                Filters(a.effectFilter, b.effectFilter, found);
                break;
            case (DrugPolicy a, DrugPolicy b):
                Drugs(a, b, found);
                break;
        }

        return found;
    }

    private static void Filters(
        ThingFilter old,
        ThingFilter now,
        List<string> found
    )
    {
        var (before, after) = (old.AllowedThingDefs.ToHashSet(), now.AllowedThingDefs.ToHashSet());
        Names("Ordo_PolicyThings_Allows", after.Except(before), found);
        Names("Ordo_PolicyThings_Forbids", before.Except(after), found);
        foreach (var toggle in old.disallowedSpecialFilters.Union(now.disallowedSpecialFilters).Where(toggle => toggle != null && toggle.configurable))
            Note(toggle.LabelCap, YesNo(old.Allows(toggle)), YesNo(now.Allows(toggle)), found);
        Note("Ordo_PolicyThings_HitPoints".Translate(), Percents(old.AllowedHitPointsPercents), Percents(now.AllowedHitPointsPercents), found);
        Note("Quality".Translate(), Qualities(old.AllowedQualityLevels), Qualities(now.AllowedQualityLevels), found);
        Note("Ordo_PolicyThings_MentalBreak".Translate(), Percents(old.AllowedMentalBreakChance), Percents(now.AllowedMentalBreakChance), found);
    }

    private static void Names(
        string key,
        IEnumerable<ThingDef> defs,
        List<string> found
    )
    {
        var labels = defs.Select(def => def.label).OrderBy(label => label).ToList();
        if (labels.Count == 0)
            return;
        var text = labels.Take(MaxNamed).ToCommaList();
        found.Add(key.Translate(labels.Count > MaxNamed ? "Ordo_PolicyThings_ExceptionMore".Translate(text, labels.Count - MaxNamed).ToString() : text));
    }

    private static void Exceptions(
        List<ApparelException> old,
        List<ApparelException> now,
        List<string> found
    )
    {
        Note("Ordo_PolicyThings_Exceptions".Translate(), old.Count.ToString(), now.Count.ToString(), found);
        for (var i = 0; i < old.Count && i < now.Count; i++)
        {
            var inside = new List<string>();
            Filters(old[i].filter, now[i].filter, inside);
            if (inside.Count > 0)
                found.Add("Ordo_PolicyThings_InException".Translate(ExceptionTabs.Label(now[i]), string.Join(", ", inside)));
        }
    }

    // A group's settings are what counts for its drugs; their own entries are copies of them
    private static void Drugs(
        DrugPolicy old,
        DrugPolicy now,
        List<string> found
    )
    {
        var (before, after) = (PolicyGroups.Entries(old), PolicyGroups.Entries(now));
        foreach (var group in DrugGroups.All.Where(group => group.members.Any(after.ContainsKey)))
        {
            var (a, b) = (PolicyGroups.For(old, group), PolicyGroups.For(now, group));
            var inside = new List<string>();
            Entry(a.allowedForAddiction, a.allowedForJoy, a.allowScheduled, a.daysFrequency, a.onlyIfMoodBelow, a.onlyIfJoyBelow, a.takeToInventory,
                b.allowedForAddiction, b.allowedForJoy, b.allowScheduled, b.daysFrequency, b.onlyIfMoodBelow, b.onlyIfJoyBelow, b.takeToInventory, inside);
            Note("Ordo_DrugPolicyUi_ToleranceColumn".Translate(), a.onlyIfToleranceBelow.ToStringPercent(), b.onlyIfToleranceBelow.ToStringPercent(), inside);
            foreach (var drug in group.members.Where(after.ContainsKey))
                Note(drug.LabelCap, YesNo(a.Enabled(drug)), YesNo(b.Enabled(drug)), inside);
            if (inside.Count > 0)
                found.Add(group.LabelCap + ": " + string.Join(", ", inside));
        }

        foreach (var (drug, b) in after)
        {
            if (DrugGroups.GroupOf(drug) != null)
                continue;
            var inside = new List<string>();
            if (before.TryGetValue(drug, out var a))
                Entry(a.allowedForAddiction, a.allowedForJoy, a.allowScheduled, a.daysFrequency, a.onlyIfMoodBelow, a.onlyIfJoyBelow, a.takeToInventory,
                    b.allowedForAddiction, b.allowedForJoy, b.allowScheduled, b.daysFrequency, b.onlyIfMoodBelow, b.onlyIfJoyBelow, b.takeToInventory, inside);
            if (inside.Count > 0)
                found.Add(drug.LabelCap + ": " + string.Join(", ", inside));
        }
    }

    private static void Entry(
        bool addictionA, bool joyA, bool scheduledA, float daysA, float moodA, float recreationA, int carryA,
        bool addictionB, bool joyB, bool scheduledB, float daysB, float moodB, float recreationB, int carryB,
        List<string> found
    )
    {
        Note("Ordo_PolicyThings_Drug_Addiction".Translate(), YesNo(addictionA), YesNo(addictionB), found);
        Note("Ordo_PolicyThings_Drug_Joy".Translate(), YesNo(joyA), YesNo(joyB), found);
        Note("Ordo_PolicyThings_Drug_Scheduled".Translate(), YesNo(scheduledA), YesNo(scheduledB), found);
        // Do nothing without a schedule
        if (scheduledA || scheduledB)
        {
            Note("Ordo_PolicyThings_Drug_Days".Translate(), daysA.ToString("0.##"), daysB.ToString("0.##"), found);
            Note("Ordo_PolicyThings_Drug_Mood".Translate(), moodA.ToStringPercent(), moodB.ToStringPercent(), found);
            Note("Ordo_PolicyThings_Drug_Recreation".Translate(), recreationA.ToStringPercent(), recreationB.ToStringPercent(), found);
        }

        Note("Ordo_PolicyThings_Drug_Carry".Translate(), carryA.ToString(), carryB.ToString(), found);
    }

    private static void Note(
        string label,
        string before,
        string after,
        List<string> found
    )
    {
        if (before != after)
            found.Add("Ordo_PolicyThings_Difference".Translate(label, before, after));
    }

    private static string YesNo(
        bool value
    ) => (value ? "Yes" : "No").Translate();

    private static string Percents(
        FloatRange range
    ) => range.min.ToStringPercent() + " - " + range.max.ToStringPercent();

    private static string Qualities(
        QualityRange range
    ) => range.min.GetLabel() + " - " + range.max.GetLabel();
}
