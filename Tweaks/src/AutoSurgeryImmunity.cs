using System.Runtime.CompilerServices;
using AutoSurgeryPolicy;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Auto Surgery Policy's "Req Hediff" condition is met by any matching hediff, so a rule such as "administer antibiotics,
/// Req Hediff: infection" keeps ordering doses after the pawn is immune: immunity is kept by the pawn's immunity handler,
/// not on the hediff, and the hediff's severity only starts falling from wherever it was, so no severity range tells the
/// two apart. With this on, a hediff the pawn is fully immune to no longer counts for Req Hediff. Forbid Hediff is left
/// as it was. Orders already queued stay: the mod only removes its own orders in special cases (scars, xenogerms).
/// </summary>
[StaticConstructorOnStartup]
public static class AutoSurgeryImmunity
{
    private const string PackageId = "tlupatac.AutoSurgeryPolicy";
    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    static AutoSurgeryImmunity()
    {
        if (Active)
            Patch(new Harmony(typeof(AutoSurgeryImmunity).Namespace));
    }

    // Kept out of the static constructor so Auto Surgery Policy's types are only resolved when it's active
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony)
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(AutoSurgeryWorker), nameof(AutoSurgeryWorker.CheckSingleConditionMet)),
            "AutoSurgeryPolicy.AutoSurgeryWorker.CheckSingleConditionMet",
            "surgery policies keep ordering treatment for diseases the pawn is already immune to",
            postfix: new HarmonyMethod(typeof(AutoSurgeryImmunity), nameof(Postfix_CheckSingleConditionMet))
        );
    }

    public static void Postfix_CheckSingleConditionMet(Pawn pawn, SurgeryCondition cond, ref bool __result)
    {
        if (!__result || cond.type != ConditionType.RequiredHediff || cond.hediffDef?.CompProps<HediffCompProperties_Immunizable>() == null
            || !TweaksSettings.AutoSurgeryImmuneHediffs)
            return;

        // Immunity is per hediff def, but the mod's part and severity filters pick out hediffs, so check those it matched
        foreach (var hediff in pawn.health.hediffSet.hediffs)
        {
            if (AutoSurgeryWorker.HediffMatches(hediff, cond, checkSeverity: true)
                && hediff.TryGetComp<HediffComp_Immunizable>() is not { FullyImmune: true })
                return;
        }

        __result = false;
    }
}
