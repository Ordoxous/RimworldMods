using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PeteTimesSix.SimpleSidearms;
using PeteTimesSix.SimpleSidearms.Utilities;
using RimWorld;
using RimWorld.Planet;
using SimpleSidearms.rimworld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

// Tools apart from sidearms: a colonist's tools take none of Simple Sidearms' slots and weight, and have a limit of their own,
// a number per colonist and a weight for each. A tool that is the colonist's chosen weapon still counts as a weapon.
//
// Patched by ToolsForWork, only with Simple Sidearms. No signature or field here names one of its types.
public static class ToolLimits
{
    public static void Patch(Harmony harmony)
    {
        const string without = "tools take up Simple Sidearms' weapon slots";
        harmony.TryPatch(AccessTools.Method(typeof(StatCalculator), nameof(StatCalculator.countForLimitType)), "Simple Sidearms' StatCalculator.countForLimitType", without,
            postfix: new HarmonyMethod(typeof(ToolLimits), nameof(Postfix_countForLimitType)));
        harmony.TryPatch(AccessTools.Method(typeof(StatCalculator), nameof(StatCalculator.weightForLimitType)), "Simple Sidearms' StatCalculator.weightForLimitType", without,
            postfix: new HarmonyMethod(typeof(ToolLimits), nameof(Postfix_weightForLimitType)));

        // The check for a weapon that exists. The one by kind (CanPickupSidearmType) also arms generated pawns, whose limits stay
        harmony.TryPatch(AccessTools.Method(typeof(StatCalculator), nameof(StatCalculator.CanPickupSidearmInstance)), "Simple Sidearms' StatCalculator.CanPickupSidearmInstance", without,
            prefix: new HarmonyMethod(typeof(ToolLimits), nameof(Prefix_CanPickupSidearmInstance)));

        if (!AutoArmForced.Active)
        {
            return;
        }

        var autoArm = AccessTools.TypeByName("AutoArm.Compatibility.SimpleSidearmsCompat");
        harmony.TryPatch(AutoArmMethod(autoArm, "FindSidearmToReplace"), "Auto Arm's SimpleSidearmsCompat.FindSidearmToReplace", "Auto Arm swaps sidearms for tools and tools for sidearms",
            postfix: new HarmonyMethod(typeof(ToolLimits), nameof(Postfix_FindSidearmToReplace)));
        harmony.TryPatch(AutoArmMethod(autoArm, "CreateAddSidearmJob"), "Auto Arm's SimpleSidearmsCompat.CreateAddSidearmJob", "Auto Arm fills tool slots with tools the colonist has no work for",
            postfix: new HarmonyMethod(typeof(ToolLimits), nameof(Postfix_CreateAddSidearmJob)));
    }

    private static MethodInfo AutoArmMethod(System.Type type, string name) =>
        type == null ? null : AccessTools.Method(type, name, new[] { typeof(Pawn), typeof(ThingWithComps) });

    // Only the player's own people, once they're in play: Simple Sidearms' limits also decide what generated pawns come with
    public static bool AppliesTo(Pawn pawn) => TweaksSettings.ToolsSeparateLimits && pawn != null && pawn.IsColonist && (pawn.Spawned || pawn.IsCaravanMember());

    public static bool IsWorkTool(Pawn pawn, ThingWithComps weapon) => IsWorkTool(pawn, weapon.def, weapon.Stuff);

    // A tool the pawn carries for work, rather than as the weapon chosen for them in Simple Sidearms
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsWorkTool(Pawn pawn, ThingDef def, ThingDef stuff)
    {
        if (!ToolsCategory.IsTool(def))
        {
            return false;
        }

        var memory = CompSidearmMemory.GetMemoryCompForPawn(pawn);
        if (memory == null)
        {
            return true;
        }

        var kind = new ThingDefStuffDefPair(def, stuff);
        return memory.PreferredMeleeWeapon != kind && memory.DefaultRangedWeapon != kind && memory.ForcedWeapon != kind && memory.ForcedWeaponWhileDrafted != kind;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<ThingWithComps> WorkTools(Pawn pawn) => pawn.GetCarriedWeapons(includeEquipped: true).Where(weapon => IsWorkTool(pawn, weapon)).ToList();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IEnumerable<ThingWithComps> WorkTools(Pawn pawn, object kind) => GettersFilters.filterForWeaponKind(WorkTools(pawn), (Enums.WeaponSearchType)kind);

    // type is Simple Sidearms' enum, taken as an object so its type isn't in the signature
    public static void Postfix_countForLimitType(Pawn pawn, object type, ref int __result)
    {
        if (__result > 0 && AppliesTo(pawn))
        {
            __result -= WorkTools(pawn, type).Count();
        }
    }

    public static void Postfix_weightForLimitType(Pawn pawn, object type, ref float __result)
    {
        if (__result > 0f && AppliesTo(pawn))
        {
            __result = Mathf.Max(0f, __result - WorkTools(pawn, type).Sum(tool => tool.GetStatValue(StatDefOf.Mass)));
        }
    }

    // For a tool, the limits here in place of Simple Sidearms'. Whether the pawn may use it (biocoding, bonds, roles) and has
    // room to carry it are asked as Simple Sidearms does.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Prefix_CanPickupSidearmInstance(ThingWithComps sidearmThing, Pawn pawn, ref string errString, ref bool __result)
    {
        if (sidearmThing == null || !AppliesTo(pawn) || !IsWorkTool(pawn, sidearmThing))
        {
            return true;
        }

        __result = false;
        if (!StatCalculator.canUseSidearmInstance(sidearmThing, pawn, out errString))
        {
            return false;
        }

        var mass = sidearmThing.GetStatValue(StatDefOf.Mass);
        if (mass > TweaksSettings.ToolsMaxMass)
        {
            errString = "Ordo_Tweaks_ToolTooHeavy".Translate(TweaksSettings.ToolsMaxMass.ToStringMass());
        }
        else if (WorkTools(pawn).Count >= TweaksSettings.ToolsCarried)
        {
            errString = "Ordo_Tweaks_ToolSlotsFull".Translate(TweaksSettings.ToolsCarried);
        }
        else if (mass >= MassUtility.FreeSpace(pawn))
        {
            errString = "SidearmPickupFail_NoFreeSpace".Translate();
        }
        else
        {
            errString = "SidearmPickupPass".Translate();
            __result = true;
        }

        return false;
    }

    // Auto Arm swaps by how well things fight: a gun isn't given up for a tool, nor a tool for a gun. A better copy of the same
    // tool goes another way (SameDefSwap).
    public static void Postfix_FindSidearmToReplace(Pawn pawn, ThingWithComps newWeapon, ref ThingWithComps __result)
    {
        if (__result != null && AppliesTo(pawn) && (IsWorkTool(pawn, newWeapon) || IsWorkTool(pawn, __result)))
        {
            __result = null;
        }
    }

    // With ToolsFetch on, tools are chosen for the pawn's work there. Without it, this is the only way they'd get any.
    public static void Postfix_CreateAddSidearmJob(Pawn pawn, ThingWithComps weapon, ref Verse.AI.Job __result)
    {
        if (__result != null && TweaksSettings.ToolsFetch && AppliesTo(pawn) && IsWorkTool(pawn, weapon))
        {
            __result = null;
        }
    }
}
