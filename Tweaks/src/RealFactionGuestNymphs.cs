using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Keeps Real Faction Guest from swapping RJW's nymphs for other pawns. Its prefix on <c>PawnGenerator.GeneratePawn</c>
/// gives most faction-less humanlike requests a modded faction's pawn kind of similar combat power, and RJW's nymph
/// events ask for its <c>Nymph</c> kind with no faction. RJW only makes a nymph of a request whose kind is still
/// <c>Nymph</c> when it reaches <c>GenerateNewPawnInternal</c>, so the swapped pawns came out as ordinary ones.
/// </summary>
[StaticConstructorOnStartup]
public static class RealFactionGuestNymphs
{
    private const string PrefixTypeName = "raceQuestPawn.PawnGenerator_GeneratePawn";

    static RealFactionGuestNymphs()
    {
        if (!ModsConfig.IsActive("Mlie.RealFactionGuest") || !ModsConfig.IsActive("rim.job.world"))
            return;

        // By name, so Tweaks needs no reference to Real Faction Guest's assembly. Its prefix has a try/catch, so the JIT
        // doesn't inline it into the patched GeneratePawn, and a prefix on it runs.
        new Harmony(typeof(RealFactionGuestNymphs).Namespace).TryPatch(
            AccessTools.Method(AccessTools.TypeByName(PrefixTypeName), "Prefix"),
            $"{PrefixTypeName}.Prefix",
            "Real Faction Guest still turns RJW's nymphs into other pawns",
            prefix: new HarmonyMethod(Prefix_RealFactionGuestPrefix)
        );
    }

    // False skips Real Faction Guest's prefix, not GeneratePawn
    public static bool Prefix_RealFactionGuestPrefix(ref PawnGenerationRequest request) =>
        !(IsNymph(request.KindDef) && TweaksSettings.RealFactionGuestKeepsNymphs);

    // RJW's own test (Nymph_Generator.IsNymph): any humanlike kind whose defName contains "Nymph"
    private static bool IsNymph(PawnKindDef kind) =>
        kind != null && kind.defName.Contains("Nymph") && kind.RaceProps is { Humanlike: true };
}
