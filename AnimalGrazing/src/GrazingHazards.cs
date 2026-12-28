using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>
/// What makes a post unsafe to graze at, other than threats: temperatures an animal tied there can't
/// stand, and game conditions that harm animals out in the open. Also which animals are too sick or hurt to graze.
/// </summary>
public static class GrazingHazards
{
    /// <summary>A post recalls once the temperature comes within this of the edge of its herd's safe range.</summary>
    public const float TemperatureMargin = 2f;

    /// <summary>
    /// A post recalled for temperature grazes again only once the temperature is this far inside the safe range,
    /// and handlers only lead an animal to a post this far inside its range, so a post doesn't flicker at the edge.
    /// </summary>
    public const float TemperatureResumeMargin = 6f;

    // Conditions that hurt animals standing unroofed: toxic buildup, lung rot, or (Anomaly) driving them berserk
    private static readonly string[] HarmfulConditionNames = { "ToxicFallout", "NoxiousHaze", "BloodRain" };
    private static List<GameConditionDef> harmfulConditions;

    private static List<GameConditionDef> HarmfulConditions
    {
        get
        {
            if (harmfulConditions != null)
                return harmfulConditions;
            harmfulConditions = new List<GameConditionDef>();
            foreach (var name in HarmfulConditionNames)
                if (DefDatabase<GameConditionDef>.GetNamedSilentFail(name) is { } def)
                    harmfulConditions.Add(def);
            return harmfulConditions;
        }
    }

    public static float TemperatureAt(Thing post) => post.Position.GetTemperature(post.Map);

    /// <summary>Whether <paramref name="temperature" /> is within <paramref name="margin" /> of leaving <paramref name="range" />.</summary>
    public static bool Outside(
        FloatRange range,
        float temperature,
        float margin
    ) => temperature < range.min + margin || temperature > range.max - margin;

    /// <summary>The temperatures every animal in the post's herd can stand, or null with no herd.</summary>
    public static FloatRange? HerdSafeRange(CompGrazingPost post)
    {
        FloatRange? range = null;
        foreach (var animal in GrazingReport.HerdOf(post))
        {
            var safe = animal.SafeTemperatureRange();
            range = range is { } r ? new FloatRange(Mathf.Max(r.min, safe.min), Mathf.Min(r.max, safe.max)) : safe;
        }
        return range;
    }

    /// <summary>Whether it's safe to lead <paramref name="animal" /> to <paramref name="post" /> at today's temperature.</summary>
    public static bool SafeFor(
        CompGrazingPost post,
        Pawn animal
    ) => !AnimalGrazingMod.Settings.recallInBadTemperature
        || !Outside(animal.SafeTemperatureRange(), TemperatureAt(post.parent), TemperatureResumeMargin);

    /// <summary>
    /// Whether <paramref name="animal" /> is recalled for its health. Either it's what the game itself calls sick (a visible disease,
    /// infection, parasites or toxic buildup, but not old age), until the illness is gone and not just tended; or it has a wound
    /// that needs tending, until it's tended or healed.
    /// </summary>
    public static bool RecalledSick(Pawn animal) =>
        AnimalGrazingMod.Settings.recallSick && (animal.health.hediffSet.AnyHediffMakesSickThought || HasUntendedWound(animal));

    // Scars and tended wounds aren't tendable. A missing part is only while it's fresh
    private static bool HasUntendedWound(Pawn animal)
    {
        foreach (var hediff in animal.health.hediffSet.hediffs)
            if (hediff is Hediff_Injury or Hediff_MissingPart && hediff.TendableNow())
                return true;
        return false;
    }

    /// <summary>A condition harming animals unroofed at the post, or null.</summary>
    public static GameConditionDef HarmfulConditionAt(Thing post)
    {
        var map = post.Map;
        if (post.Position.Roofed(map))
            return null;
        foreach (var def in HarmfulConditions)
            if (map.gameConditionManager.ConditionIsActive(def))
                return def;
        return null;
    }
}
