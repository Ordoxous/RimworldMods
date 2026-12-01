using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>Bills at the bench need this many fewer levels of each required skill.</summary>
public class SkillRequirementOffset : UpgradeEffect
{
    public int levels;

    public override int SkillLevelsValue => levels;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_SkillOffset".Translate(levels).Resolve();
}

/// <summary>Bills at the bench need less of each ingredient (0.9 = 10% less), optionally only for some products.</summary>
public class IngredientCost : UpgradeEffect
{
    public float factor = 1f;

    public ProductFilter products = ProductFilter.Any;

    public override float IngredientFactorFor(
        RecipeDef recipe
    ) => recipe.specialProducts.NullOrEmpty() && products.Matches(recipe.ProducedThingDef) ? factor : 1f;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_IngredientCost".Translate((factor - 1f).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}

/// <summary>Mech gestation at the bench goes faster (0.2 = +20%).</summary>
public class GestationSpeed : UpgradeEffect
{
    public float value;

    public override float GestationSpeedValue => value;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_GestationSpeed".Translate((value * scale).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}

/// <summary>
/// Skill requirements, ingredient counts and gestation. Vanilla checks a bill's skill requirements in
/// WorkGiver_DoBill.StartOrResumeBillJob through RecipeDef.FirstSkillRequirementPawnDoesntSatisfy, which isn't told the
/// bench, so a prefix notes the bench and a finalizer forgets it. Ingredient counts go through
/// RecipeWorker.GetIngredientCount, which is given the bill. Gestation advances by Bill_Mech.WorkSpeedMultiplier.
/// </summary>
public static class BillEffectPatches
{
    [ThreadStatic]
    private static Thing checkingAt;

    public static void StartOrResumeBillJob_Prefix(
        IBillGiver giver
    )
    {
        checkingAt = giver as Thing;
    }

    public static Exception StartOrResumeBillJob_Finalizer(
        Exception __exception
    )
    {
        checkingAt = null;
        return __exception;
    }

    // Runs code as if checking bills at bench, for scenarios
    public static T At<T>(
        Thing bench,
        Func<T> check
    )
    {
        var previous = checkingAt;
        checkingAt = bench;
        try
        {
            return check();
        }
        finally
        {
            checkingAt = previous;
        }
    }

    public static void FirstSkillRequirement_Postfix(
        RecipeDef __instance,
        Pawn pawn,
        ref SkillRequirement __result
    )
    {
        if (__result == null || checkingAt?.TryGetComp<CompUpgradeSlots>() is not { } comp || pawn?.skills == null)
        {
            return;
        }

        var levels = comp.SkillLevelsOffset;
        if (levels <= 0)
        {
            return;
        }

        __result = null;
        foreach (var requirement in __instance.skillRequirements)
        {
            if (pawn.skills.GetSkill(requirement.skill).Level < requirement.minLevel - levels)
            {
                __result = requirement;
                return;
            }
        }
    }

    public static void GetIngredientCount_Postfix(
        Bill bill,
        ref float __result
    )
    {
        if ((bill?.billStack?.billGiver as Thing)?.TryGetComp<CompUpgradeSlots>() is { } comp)
        {
            __result *= comp.IngredientFactorFor(bill.recipe);
        }
    }

    public static void WorkSpeedMultiplier_Postfix(
        Bill_Mech __instance,
        ref float __result
    )
    {
        if ((__instance.billStack?.billGiver as Thing)?.TryGetComp<CompUpgradeSlots>() is { } comp)
        {
            __result *= 1f + comp.GestationSpeed;
        }
    }
}
