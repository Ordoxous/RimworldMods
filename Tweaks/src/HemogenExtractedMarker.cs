using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Gives a pawn the "hemogen extracted" hediff for a day when a hemogen pack is extracted. Vanilla's extraction only adds
/// blood loss, the same hediff a wound gives, so a surgery policy that transfuses for blood loss also transfused every
/// farmed pawn, using up to two packs for the one gained. With the marker, the policy can forbid it. It has no effects, so
/// it has no setting: what it changes is up to the policy.
/// </summary>
[StaticConstructorOnStartup]
public static class HemogenExtractedMarker
{
    public const string DefName = "Ordo_HemogenExtracted";

    private static readonly HediffDef Marker = DefDatabase<HediffDef>.GetNamedSilentFail(DefName);

    static HemogenExtractedMarker()
    {
        if (Marker == null)
            return;

        // Only called once a pack was made: an extraction that finds too little blood returns before it
        new Harmony(typeof(HemogenExtractedMarker).Namespace).TryPatch(
            AccessTools.Method(typeof(Recipe_ExtractHemogen), nameof(Recipe_ExtractHemogen.OnSurgerySuccess)),
            "Recipe_ExtractHemogen.OnSurgerySuccess",
            "extractions don't leave the hemogen extracted hediff, so surgery policies can't exclude them",
            postfix: new HarmonyMethod(typeof(HemogenExtractedMarker), nameof(Postfix_OnSurgerySuccess))
        );
    }

    // A second extraction merges into the marker, which then lasts a day from that one
    public static void Postfix_OnSurgerySuccess(Pawn pawn) => pawn.health.AddHediff(Marker);
}
