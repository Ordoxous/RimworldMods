using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

// Which products an effect applies to
public enum ProductFilter
{
    Any,
    MeleeWeapons,
    RangedWeapons,
    Apparel,
    Art
}

// Which of a recipe's products a yield effect raises
public enum YieldFilter
{
    // Every product
    Any,
    // A recipe's own products, not butchery, smelting or stone blocks
    Made,
    Butchery,
    Smelted,
    StoneBlocks
}

public static class ProductFilters
{
    public static bool Matches(
        this ProductFilter filter,
        ThingDef product
    ) => filter switch
    {
        ProductFilter.MeleeWeapons => product?.IsMeleeWeapon == true,
        ProductFilter.RangedWeapons => product?.IsRangedWeapon == true,
        ProductFilter.Apparel => product?.IsApparel == true,
        ProductFilter.Art => product?.HasComp(typeof(CompArt)) == true,
        _ => true
    };

    public static bool Matches(
        this YieldFilter filter,
        RecipeDef recipe
    )
    {
        var special = recipe.specialProducts;
        return filter switch
        {
            YieldFilter.Made => special.NullOrEmpty(),
            YieldFilter.Butchery => special?.Contains(SpecialProductType.Butchery) == true,
            YieldFilter.Smelted => special?.Contains(SpecialProductType.Smelted) == true,
            YieldFilter.StoneBlocks => special?.Contains(SpecialProductType.StoneBlocks) == true,
            _ => true
        };
    }
}

/// <summary>A fraction of a quality level on what's made at the bench; see <see cref="ProductEffectPatches"/>.</summary>
public class QualityBonus : UpgradeEffect
{
    public float amount;

    public ProductFilter products = ProductFilter.Any;

    public override float QualityFor(
        ThingDef product
    ) => products.Matches(product) ? amount : 0f;

    public override string Describe(
        float scale
    ) => (products == ProductFilter.Any
        ? "Ordo_WorkbenchUpgrades_QualityBonus".Translate((amount * scale).ToString("0.##"))
        : "Ordo_WorkbenchUpgrades_QualityBonusFor".Translate((amount * scale).ToString("0.##"), ("Ordo_WorkbenchUpgrades_Products_" + products).Translate())).Resolve();
}

/// <summary>More of what's made at the bench, as a fraction (0.1 = +10%).</summary>
public class YieldFactor : UpgradeEffect
{
    public float factor;

    public YieldFilter recipes = YieldFilter.Any;

    public override float YieldFor(
        RecipeDef recipe
    ) => recipes.Matches(recipe) ? factor : 0f;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_Yield".Translate((factor * scale).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset),
        ("Ordo_WorkbenchUpgrades_Yield_" + recipes).Translate()).Resolve();
}

/// <summary>Less chance that a meal made at the bench is poisoned (0.3 = 30% less).</summary>
public class FoodPoisonReduction : UpgradeEffect
{
    public float reduction;

    public override float FoodPoisonReductionValue => reduction;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_FoodPoison".Translate((-reduction * scale).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}

/// <summary>
/// The patches that apply product effects. Quality: vanilla's GenRecipe.PostProcessProduct asks
/// QualityUtility.GenerateQualityCreatedByPawn for a product's quality without saying which bench or product, so a prefix
/// notes the product, the quality postfix finds the bench from the crafter's bill, and a finalizer forgets the product.
/// Yield: a postfix wraps GenRecipe.MakeRecipeProducts, which knows the bench. It doesn't use the recipe's
/// workTableEfficiencyStat, since vanilla rounds those products up: +5% on a one-item product would double it.
/// </summary>
public static class ProductEffectPatches
{
    // Upgrades raise quality by up to one level, and never to Legendary: that stays inspiration's
    public const float QualityCap = 1f;

    [ThreadStatic]
    private static Thing processing;

    public static CompUpgradeSlots BenchOf(
        Pawn pawn
    ) => (pawn?.CurJob?.bill?.billStack?.billGiver as Thing)?.TryGetComp<CompUpgradeSlots>();

    public static void PostProcessProduct_Prefix(
        Thing product
    )
    {
        processing = product;
    }

    public static Exception PostProcessProduct_Finalizer(
        Exception __exception
    )
    {
        processing = null;
        return __exception;
    }

    public static void GenerateQuality_Postfix(
        Pawn pawn,
        ref QualityCategory __result
    )
    {
        if (processing == null || BenchOf(pawn) is not { } comp || __result >= QualityCategory.Masterwork)
        {
            return;
        }

        var bonus = Mathf.Min(comp.QualityBonusFor(processing.def), QualityCap);
        if (bonus <= 0f)
        {
            return;
        }

        var levels = Mathf.FloorToInt(bonus) + (Rand.Chance(bonus - Mathf.Floor(bonus)) ? 1 : 0);
        if (levels > 0)
        {
            __result = (QualityCategory)Mathf.Min((int)__result + levels, (int)QualityCategory.Masterwork);
        }
    }

    public static IEnumerable<Thing> MakeRecipeProducts_Postfix(
        IEnumerable<Thing> __result,
        RecipeDef recipeDef,
        IBillGiver billGiver
    )
    {
        var comp = (billGiver as Thing)?.TryGetComp<CompUpgradeSlots>();
        var factor = comp?.YieldFor(recipeDef) ?? 0f;
        var noFilth = comp?.SuppressFilth == true;
        // Vanilla makes butchery's blood while the products are enumerated (Corpse.ButcherProducts), so filth is held off
        // only around each step of the enumeration
        using var products = __result.GetEnumerator();
        while (true)
        {
            bool more;
            RunningEffectPatches.suppressFilth = noFilth;
            try
            {
                more = products.MoveNext();
            }
            finally
            {
                RunningEffectPatches.suppressFilth = false;
            }

            if (!more)
            {
                break;
            }

            var product = products.Current;
            if (factor <= 0f || product is MinifiedThing || product.TryGetComp<CompQuality>() != null || product.def.stackLimit <= 1)
            {
                yield return product;
                continue;
            }

            product.stackCount = Mathf.Max(1, GenMath.RoundRandom(product.stackCount * (1f + factor)));
            // A stack over the limit leaves in pieces
            while (product.stackCount > product.def.stackLimit)
            {
                yield return product.SplitOff(product.def.stackLimit);
            }

            yield return product;
        }
    }

    // Vanilla rolls the room's food poisoning chance, then the cook's; a meal that came out poisoned is made safe with the
    // bench's reduction as the chance
    public static void FoodPoison_Postfix(
        CompFoodPoisonable __instance,
        Pawn pawn
    )
    {
        if (__instance.PoisonPercent <= 0f || BenchOf(pawn) is not { } comp)
        {
            return;
        }

        if (Rand.Chance(Mathf.Clamp01(comp.FoodPoisonReduction)))
        {
            __instance.poisonPct = 0f;
        }
    }
}
