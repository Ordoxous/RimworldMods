using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Vanilla's "tattered apparel" alert names the colonists but not what they're wearing. This lists, under each one, the
/// worn items behind the thought, with their quality and hit points, the ones at its worse stage in red.
/// </summary>
[StaticConstructorOnStartup]
public static class TatteredApparelAlertItems
{
    static TatteredApparelAlertItems()
    {
        // Alert_TatteredApparel has no GetExplanation of its own, so the prefix is on its base and checks the type
        new Harmony(typeof(TatteredApparelAlertItems).Namespace).TryPatch(
            AccessTools.Method(typeof(Alert_Thought), nameof(Alert_Thought.GetExplanation)),
            "Alert_Thought.GetExplanation",
            "the tattered apparel alert doesn't list the items",
            prefix: new HarmonyMethod(Prefix_GetExplanation)
        );
    }

    public static bool Prefix_GetExplanation(
        Alert_Thought __instance,
        ref TaggedString __result
    )
    {
        if (__instance is not Alert_TatteredApparel || !TweaksSettings.TatteredApparelAlertItems)
            return true;

        // The report, not the private AffectedPawns, so a mod that filters the alert's culprits filters this too
        var pawns = __instance.GetReport().culpritsPawns;
        if (pawns == null)
            return true;

        var text = new StringBuilder();
        foreach (var pawn in pawns)
        {
            text.AppendLine("  - " + pawn.NameShortColored.Resolve());
            if (pawn.apparel == null)
                continue;

            foreach (var apparel in pawn.apparel.WornApparel)
            {
                if (!Counts(pawn, apparel, out var fraction))
                    continue;

                var label = apparel.LabelNoCount.CapitalizeFirst();
                text.AppendLine("      " + (fraction < ThoughtWorker_ApparelDamaged.MinForTattered ? label.Colorize(ColorLibrary.RedReadable) : label));
            }
        }

        __result = "AlertTatteredApparelDesc".Translate(text.ToString());
        return false;
    }

    // The same test as ThoughtWorker_ApparelDamaged: below half its hit points, and the pawn minds
    private static bool Counts(
        Pawn pawn,
        Apparel apparel,
        out float fraction
    )
    {
        fraction = apparel.def.useHitPoints ? (float)apparel.HitPoints / apparel.MaxHitPoints : 1f;
        return apparel.def.useHitPoints
               && apparel.def.apparel.careIfDamaged
               && !pawn.apparel.IsLocked(apparel)
               && fraction < ThoughtWorker_ApparelDamaged.MinForFrayed;
    }
}
