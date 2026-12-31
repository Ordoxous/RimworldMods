using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PeteTimesSix.SimpleSidearms;
using PeteTimesSix.SimpleSidearms.Utilities;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

// Auto Arm skips a pawn whose weapon in hand has any positive stat offset, taking it for a tool in use. With Simple Sidearms a
// colonist who carries only tools always has one in hand, so they were skipped for good and never got a weapon. Now such a
// colonist is looked at, by Auto Arm's sidearm search alone: its search for a new primary would drop the tool. Once they carry a
// weapon, Auto Arm leaves them alone while they hold a tool, as before.
//
// Patched by ToolsForWork, only with Simple Sidearms: without it, a tool in hand is all a colonist can carry. By name, as
// Tweaks doesn't reference Auto Arm.
public static class AutoArmToolHolders
{
    public static void Patch(Harmony harmony)
    {
        if (!AutoArmForced.Active)
        {
            return;
        }

        const string lost = "Auto Arm gives no weapon to colonists who carry only tools";
        var jobGiver = AccessTools.TypeByName("AutoArm.Jobs.JobGiver_PickUpBetterWeapon");
        var sidearms = AccessTools.TypeByName("AutoArm.Compatibility.SimpleSidearmsCompat");

        // The skip goes last: without the others, lifting it would have Auto Arm swap tools for weapons
        var ready = harmony.TryPatch(Method(jobGiver, "GetWeaponRestriction"), "Auto Arm's JobGiver_PickUpBetterWeapon.GetWeaponRestriction", lost,
                        postfix: new HarmonyMethod(typeof(AutoArmToolHolders), nameof(Postfix_GetWeaponRestriction)))
                    && harmony.TryPatch(Method(sidearms, "ShouldTreatAsPrimaryReplacement"), "Auto Arm's SimpleSidearmsCompat.ShouldTreatAsPrimaryReplacement", lost,
                        postfix: new HarmonyMethod(typeof(AutoArmToolHolders), nameof(Postfix_ShouldTreatAsPrimaryReplacement)))
                    && harmony.TryPatch(Method(jobGiver, "ShouldConsiderWeapon"), "Auto Arm's JobGiver_PickUpBetterWeapon.ShouldConsiderWeapon", lost,
                        postfix: new HarmonyMethod(typeof(AutoArmToolHolders), nameof(Postfix_ShouldConsiderWeapon)));
        if (ready)
        {
            harmony.TryPatch(Method(jobGiver, "ShouldSkipEvaluation"), "Auto Arm's JobGiver_PickUpBetterWeapon.ShouldSkipEvaluation", lost,
                transpiler: new HarmonyMethod(typeof(AutoArmToolHolders), nameof(Transpiler_ShouldSkipEvaluation)));
        }
    }

    private static MethodInfo Method(Type type, string name) => type == null ? null : AccessTools.Method(type, name);

    // A colonist with a work tool in hand and no weapon on them. Wood and beer count as weapons to the game, not to Auto Arm.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool OnlyHasTools(Pawn pawn)
    {
        var held = pawn?.equipment?.Primary;
        return held != null
               && pawn.IsColonist
               && ToolLimits.IsWorkTool(pawn, held)
               && !pawn.GetCarriedWeapons(includeEquipped: true, includeTools: true)
                   .Any(weapon => !weapon.def.IsStuff && !weapon.def.IsIngestible && !ToolLimits.IsWorkTool(pawn, weapon));
    }

    // Hides the held tool's offsets from the check, so the rest of the method (how often a pawn is looked at) still applies
    public static List<StatModifier> OffsetsToSkipFor(ThingDef held, Pawn pawn) =>
        held.equippedStatOffsets != null && OnlyHasTools(pawn) ? null : held.equippedStatOffsets;

    public static IEnumerable<CodeInstruction> Transpiler_ShouldSkipEvaluation(IEnumerable<CodeInstruction> instructions)
    {
        var offsets = AccessTools.Field(typeof(ThingDef), nameof(ThingDef.equippedStatOffsets));
        var replaced = 0;
        foreach (var instruction in instructions)
        {
            if (!instruction.LoadsField(offsets))
            {
                yield return instruction;
                continue;
            }

            replaced++;
            yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            yield return CodeInstruction.Call(typeof(AutoArmToolHolders), nameof(OffsetsToSkipFor));
        }

        if (replaced != 1)
        {
            throw new InvalidOperationException($"expected one read of equippedStatOffsets, found {replaced}");
        }
    }

    // As for a forced primary: no search for a new one, which leaves the sidearm search
    public static void Postfix_GetWeaponRestriction(Pawn pawn, ref (ThingDef restrictToType, bool blockSearch, bool wasForced) __result)
    {
        if (!__result.blockSearch && OnlyHasTools(pawn))
        {
            __result.blockSearch = true;
        }
    }

    // The sidearm search too would swap a weapon that fights better for the one in hand
    public static void Postfix_ShouldTreatAsPrimaryReplacement(Pawn pawn, ref bool __result)
    {
        if (__result && OnlyHasTools(pawn))
        {
            __result = false;
        }
    }

    // Another tool wouldn't arm them, and picked as the best it would keep them from a weapon
    public static void Postfix_ShouldConsiderWeapon(Pawn pawn, ThingWithComps weapon, ref bool __result)
    {
        if (__result && ToolsCategory.IsTool(weapon.def) && OnlyHasTools(pawn))
        {
            __result = false;
        }
    }
}
