using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

[StaticConstructorOnStartup]
public static class ApparelPatches
{
    static ApparelPatches()
    {
        var harmony = new Harmony(PolicyThingsMod.HarmonyId);
        harmony.TryPatch(AccessTools.Method(typeof(ApparelPolicy), nameof(ApparelPolicy.ExposeData)), "ApparelPolicy.ExposeData",
            "apparel policy exceptions aren't saved", postfix: new HarmonyMethod(typeof(ApparelPatches), nameof(ExposeData_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(ApparelPolicy), nameof(ApparelPolicy.CopyFrom)), "ApparelPolicy.CopyFrom",
            "a copied apparel policy has no exceptions", postfix: new HarmonyMethod(typeof(ApparelPatches), nameof(CopyFrom_Postfix)));

        // The window offers exceptions only if colonists follow them
        if (harmony.TryPatch(AccessTools.Method(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.TryGiveJob)),
                "JobGiver_OptimizeApparel.TryGiveJob", "apparel policies have no exceptions",
                transpiler: new HarmonyMethod(typeof(ApparelPatches), nameof(TryGiveJob_Transpiler))))
        {
            harmony.TryPatch(AccessTools.Method(typeof(Dialog_ManageApparelPolicies), nameof(Dialog_ManageApparelPolicies.DoContentsRect)),
                "Dialog_ManageApparelPolicies.DoContentsRect", "apparel policy exceptions can't be edited",
                prefix: new HarmonyMethod(typeof(ExceptionTabs), nameof(ExceptionTabs.DoContentsRect_Prefix)),
                transpiler: new HarmonyMethod(typeof(ApparelPatches), nameof(DoContentsRect_Transpiler)));
        }
    }

    public static void ExposeData_Postfix(
        ApparelPolicy __instance
    ) => ApparelExceptions.Expose(__instance);

    public static void CopyFrom_Postfix(
        ApparelPolicy __instance,
        Policy other
    )
    {
        if (other is ApparelPolicy policy)
            ApparelExceptions.CopyFrom(__instance, policy);
    }

    // What to take off, and what to put on. Only here, so the many other users of ThingFilter.Allows pay nothing.
    public static IEnumerable<CodeInstruction> TryGiveJob_Transpiler(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var allows = AccessTools.Method(typeof(ThingFilter), nameof(ThingFilter.Allows), new[] { typeof(Thing) });
        var found = 0;
        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(allows))
            {
                yield return instruction;
                continue;
            }

            found++;
            yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction);
            yield return CodeInstruction.Call(typeof(ApparelPatches), nameof(PolicyAllows));
        }

        if (found != 2)
            throw new InvalidOperationException($"expected 2 checks of the policy, found {found}");
    }

    public static bool PolicyAllows(
        ThingFilter filter,
        Thing apparel,
        Pawn pawn
    ) => pawn.outfits.CurrentApparelPolicy is { } policy && policy.filter == filter
        ? ApparelExceptions.Allows(policy, apparel)
        : filter.Allows(apparel);

    // The same filter panel, for the exception picked in the row above it
    public static IEnumerable<CodeInstruction> DoContentsRect_Transpiler(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var filter = AccessTools.Field(typeof(ApparelPolicy), nameof(ApparelPolicy.filter));
        var state = AccessTools.Field(typeof(Dialog_ManageApparelPolicies), nameof(Dialog_ManageApparelPolicies.thingFilterState));
        var list = instructions.ToList();
        var filters = 0;
        var states = 0;
        foreach (var instruction in list)
        {
            if (instruction.LoadsField(filter))
            {
                filters++;
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(ExceptionTabs), nameof(ExceptionTabs.FilterShown));
            }
            else if (instruction.LoadsField(state))
            {
                states++;
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(ExceptionTabs), nameof(ExceptionTabs.StateShown));
            }
        }

        if (filters != 1 || states != 1)
            throw new InvalidOperationException($"expected one filter and one panel state, found {filters} and {states}");
        return list;
    }
}
