using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Psycaster gear (eltex apparel and staffs, and any gear boosting neural heat or psyfocus) can only be worn or
/// equipped by psycasters, and mechanitor gear (headsets, packs, the mechlord suit, and any gear boosting bandwidth,
/// control groups or other mechanitor stats) only by mechanitors. Vanilla only scores flagged mechanitor apparel low in
/// the outfit picker, and lets anyone put it on by hand.
/// </summary>
[StaticConstructorOnStartup]
public static class PsycasterMechanitorGear
{
    private enum Requirement : byte
    {
        None,
        Psycaster,
        Mechanitor,
    }

    private static readonly Dictionary<ThingDef, Requirement> RequirementCache = new();

    // Positive offsets on these mark psycaster gear; so does any stat in the psyfocus category, from mods too
    private static readonly HashSet<StatDef> PsycasterStats = StatsNamed(
        "PsychicEntropyMax",
        "PsychicEntropyMaxOffset",
        "PsychicEntropyRecoveryRate",
        "PsychicEntropyRecoveryRateOffset",
        "MeditationFocusGain"
    );

    // A negative offset here (less neural heat per cast) marks psycaster gear too
    private static readonly StatDef PsychicEntropyGain = DefDatabase<StatDef>.GetNamedSilentFail("PsychicEntropyGain");

    private static readonly StatCategoryDef PsyfocusCategory =
        DefDatabase<StatCategoryDef>.GetNamedSilentFail("PawnPsyfocus");

    private static readonly HashSet<StatDef> MechanitorStats = StatsNamed(
        "MechBandwidth",
        "MechControlGroups",
        "MechRemoteRepairDistance",
        "MechRemoteShieldDistance",
        "MechRemoteShieldEnergy",
        "MechFormingSpeed",
        "MechRepairSpeed"
    );

    // Vanilla Psycasts Expanded's psycaster hediff; vanilla's psylink stays alongside it, but check both
    private static readonly HediffDef VpePsycastHediff =
        DefDatabase<HediffDef>.GetNamedSilentFail("VPE_PsycastAbilityImplant");

    static PsycasterMechanitorGear()
    {
        var harmony = new Harmony(typeof(PsycasterMechanitorGear).Namespace);
        const string Lost = "anyone can use psycaster and mechanitor gear";

        // Ordering pawns to wear or equip, dressing others, outfit stands, the caravan gear tab, opportunistic pickups
        harmony.TryPatch(
            AccessTools.Method(
                typeof(EquipmentUtility),
                nameof(EquipmentUtility.CanEquip),
                [typeof(Thing), typeof(Pawn), typeof(string).MakeByRefType(), typeof(bool)]
            ),
            "EquipmentUtility.CanEquip",
            Lost,
            postfix: new HarmonyMethod(typeof(PsycasterMechanitorGear), nameof(Postfix_CanEquip))
        );

        // Pawns picking apparel for themselves through their outfit policy
        harmony.TryPatch(
            AccessTools.Method(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.ApparelScoreRaw)),
            "JobGiver_OptimizeApparel.ApparelScoreRaw",
            Lost + " through outfit policies",
            postfix: new HarmonyMethod(typeof(PsycasterMechanitorGear), nameof(Postfix_ApparelScoreRaw))
        );

        // "Swap outfit" with an outfit stand, which checks each piece with Apparel.PawnCanWear. That isn't patched
        // itself: pawn generation dresses pawns through Pawn_ApparelTracker.Wear, which checks it too
        harmony.TryPatch(
            AccessTools.Method(typeof(JobDriver_UseOutfitStand), nameof(JobDriver_UseOutfitStand.Notify_Starting)),
            "JobDriver_UseOutfitStand.Notify_Starting",
            Lost + " through outfit stand swaps",
            transpiler: new HarmonyMethod(typeof(PsycasterMechanitorGear), nameof(Transpiler_UseOutfitStand))
        );
    }

    /// <summary>Whether the setting stops <paramref name="pawn"/> using <paramref name="thing"/>, and why.</summary>
    public static bool Forbids(Thing thing, Pawn pawn, out string reason)
    {
        reason = null;
        if (thing == null || pawn == null || !TweaksSettings.GearForPsycastersAndMechanitors)
            return false;

        switch (RequirementOf(thing.def))
        {
            case Requirement.Psycaster when !IsPsycaster(pawn):
                reason = "Ordo_Tweaks_GearPsycastersOnly".Translate();
                return true;
            case Requirement.Mechanitor when !MechanitorUtility.IsMechanitor(pawn):
                reason = "Ordo_Tweaks_GearMechanitorsOnly".Translate();
                return true;
            default:
                return false;
        }
    }

    public static bool IsPsycaster(Pawn pawn) =>
        pawn.HasPsylink || (VpePsycastHediff != null && pawn.health?.hediffSet?.HasHediff(VpePsycastHediff) == true);

    public static void Postfix_CanEquip(Thing thing, Pawn pawn, ref string cantReason, ref bool __result)
    {
        if (__result && Forbids(thing, pawn, out var reason))
        {
            cantReason = reason;
            __result = false;
        }
    }

    public static void Postfix_ApparelScoreRaw(Pawn pawn, Apparel ap, ref float __result)
    {
        // The score vanilla gives apparel the pawn can't wear
        if (pawn != null && Forbids(ap, pawn, out _))
            __result = -10f;
    }

    public static IEnumerable<CodeInstruction> Transpiler_UseOutfitStand(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(Apparel), nameof(Apparel.PawnCanWear));
        var replacement = AccessTools.Method(typeof(PsycasterMechanitorGear), nameof(PawnCanWear));
        var replaced = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                replaced++;
            }

            yield return instruction;
        }

        if (replaced == 0)
            Log.Warning("[Tweaks] JobDriver_UseOutfitStand.Notify_Starting no longer calls Apparel.PawnCanWear, so outfit stand swaps ignore psycaster and mechanitor gear.");
    }

    public static bool PawnCanWear(Apparel apparel, Pawn pawn, bool ignoreGender) =>
        apparel.PawnCanWear(pawn, ignoreGender) && !Forbids(apparel, pawn, out _);

    private static Requirement RequirementOf(ThingDef def)
    {
        if (!RequirementCache.TryGetValue(def, out var requirement))
            RequirementCache[def] = requirement = Classify(def);
        return requirement;
    }

    private static Requirement Classify(ThingDef def)
    {
        if (!def.IsApparel && !def.IsWeapon)
            return Requirement.None;
        if (def.apparel?.mechanitorApparel == true)
            return Requirement.Mechanitor;

        var offsets = def.equippedStatOffsets;
        if (offsets == null)
            return Requirement.None;
        if (offsets.Any(o => o.value > 0f && MechanitorStats.Contains(o.stat)))
            return Requirement.Mechanitor;
        if (offsets.Any(IsPsycasterOffset))
            return Requirement.Psycaster;
        return Requirement.None;
    }

    private static bool IsPsycasterOffset(StatModifier offset)
    {
        if (offset.stat == PsychicEntropyGain)
            return offset.value < 0f;
        return offset.value > 0f
            && (PsycasterStats.Contains(offset.stat) || (PsyfocusCategory != null && offset.stat.category == PsyfocusCategory));
    }

    private static HashSet<StatDef> StatsNamed(params string[] names) =>
        names.Select(DefDatabase<StatDef>.GetNamedSilentFail).Where(s => s != null).ToHashSet();

    /// <summary>The gear each requirement applies to, for checking the classification in game.</summary>
    public static string Describe()
    {
        var gear = DefDatabase<ThingDef>.AllDefsListForReading
            .Select(d => (def: d, requirement: RequirementOf(d)))
            .Where(x => x.requirement != Requirement.None)
            .GroupBy(x => x.requirement)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(x => x.def.defName).OrderBy(n => n))}");
        return string.Join("\n", gear);
    }
}
