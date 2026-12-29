using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// A "Do until you have X" bill under Better Workbench Management also counts, for its product and each item its "Count
/// additional items" filter allows:
/// - the item's unique form, if it's a weapon with one (Odyssey's "unique revolver" for a revolver bill), counted with the
///   bill's own options (equipped, away, stockpile, quality, hit points) through BWM's own per-item count. A unique form
///   the filter already allows isn't counted twice.
/// - its unfinished items (an unfinished gun whose recipe makes it), lying anywhere on the bill's map or carried by the
///   colony's pawns there. With the MultiFloors fork counting bills across levels, every level's, as it counts the
///   products: its <c>BillsAcrossLevels.MapOf</c> names the level each count is for.
/// Counting an unfinished item would stop it being finished: vanilla only lets a pawn resume one while the bill
/// <c>ShouldDoNow</c>, so 4 revolvers and 1 unfinished one would end a "until 5" bill with the fifth left on the bench
/// whenever its maker was interrupted. So unfinished items stop new ones being started but never stop one being
/// finished: while the bill would want more without its unfinished items and one of its recipe is waiting, the bill
/// stays active ("resume only") for the pawns who can resume one (its maker, or anyone with No Job Authors), and no one starts a new one.
/// The unique form is found as BWM's filter can't: by the unique def's description link to its base weapon, or its
/// def name less "_Unique" (vanilla, Vanilla Weapons Expanded and the others in the author's list follow both).
/// </summary>
[StaticConstructorOnStartup]
public static class BwmCountUniqueAndUnfinished
{
    private const string PackageId = "falconne.BWM";
    private const string DetourName = "ImprovedWorkbenches.RecipeWorkerCounter_CountProducts_Detour";
    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    // BWM's CountProducts(ExtendedBillData, ThingDef, Bill_Production, RecipeWorkerCounter, bool)
    private static MethodInfo countProducts;
    private static AccessTools.FieldRef<object, ThingFilter> productFilter;

    // Each weapon's unique forms, built on first use (after every def has loaded)
    private static Dictionary<ThingDef, List<ThingDef>> uniqueForms;

    // Every unfinished thing def a recipe uses
    private static List<ThingDef> unfinishedDefs;

    // Inside our own call to BWM's count for a unique form, so it isn't added to again
    [ThreadStatic] private static bool countingUnique;

    // The bill whose ShouldDoNow is running, and the unfinished items its count added; ran is set when the count ran in
    // full (not answered by BillCountCache), so the tally is the count's own
    [ThreadStatic] private static Bill_Production tallying;
    [ThreadStatic] private static int tally;
    [ThreadStatic] private static bool ran;

    private sealed class BillState
    {
        // The unfinished items the bill's last full count included
        public int Unfinished;

        // The tick the bill was last found "resume only"; -1 for not
        public int ResumeOnlyTick = -1;
    }

    private static readonly ConditionalWeakTable<Bill_Production, BillState> States = new();

    static BwmCountUniqueAndUnfinished()
    {
        if (!Active)
        {
            return;
        }

        var detour = GenTypes.GetTypeInAnyAssembly(DetourName);
        countProducts = detour == null ? null : AccessTools.DeclaredMethod(detour, "CountProducts");
        var extendedBillData = GenTypes.GetTypeInAnyAssembly("ImprovedWorkbenches.ExtendedBillData");
        var filterField = extendedBillData == null ? null : AccessTools.Field(extendedBillData, "ProductAdditionalFilter");
        if (countProducts == null || filterField == null || countProducts.GetParameters().Length != 5)
        {
            Log.Warning("[Tweaks] Better Workbench Management's per-item count wasn't found; bills won't count unique and unfinished forms.");
            return;
        }

        productFilter = AccessTools.FieldRefAccess<object, ThingFilter>(filterField);

        var harmony = new Harmony(typeof(BwmCountUniqueAndUnfinished).Namespace);
        harmony.TryPatch(
            countProducts,
            $"{DetourName}.CountProducts",
            "bills don't count unique weapons or unfinished items",
            postfix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Postfix_CountProducts))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill_Production), nameof(Bill_Production.ShouldDoNow)),
            "Bill_Production.ShouldDoNow",
            "a bill counting its unfinished items can stop before they're finished",
            prefix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Prefix_ShouldDoNow)),
            postfix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Postfix_ShouldDoNow)) { priority = Priority.Low }
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew)),
            "Bill.PawnAllowedToStartAnew",
            "a bill finishing its unfinished items may start new ones too",
            postfix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Postfix_PawnAllowedToStartAnew))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredients"),
            "WorkGiver_DoBill.TryFindBestBillIngredients",
            "a bill finishing its unfinished items may start new ones too",
            prefix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Prefix_TryFindBestBillIngredients))
        );

        // An unfinished item made or bound to a bill, or destroyed, changes counts; drop the cached ones
        harmony.TryPatch(
            AccessTools.PropertySetter(typeof(UnfinishedThing), nameof(UnfinishedThing.BoundBill)),
            "UnfinishedThing.BoundBill",
            "cached bill counts miss a new unfinished item for up to 20 seconds",
            postfix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Postfix_UnfinishedChanged))
        );
        harmony.TryPatch(
            AccessTools.DeclaredMethod(typeof(UnfinishedThing), nameof(UnfinishedThing.Destroy)),
            "UnfinishedThing.Destroy",
            "cached bill counts still include a destroyed unfinished item for up to 20 seconds",
            postfix: new HarmonyMethod(typeof(BwmCountUniqueAndUnfinished), nameof(Postfix_UnfinishedChanged))
        );
    }

    private static bool On => TweaksSettings.BwmCountUniqueAndUnfinished;

    // BWM's count for one item: the bill's product (defaultProduct, where BWM only corrects vanilla's count) or an item
    // its filter allows. Adds that item's unique forms and unfinished items
    public static void Postfix_CountProducts(
        object extendedBillData,
        ThingDef productThingDef,
        Bill_Production bill,
        RecipeWorkerCounter recipeWorkerCounter,
        ref int __result
    )
    {
        if (countingUnique || productThingDef == null || bill?.Map == null || !On)
        {
            return;
        }

        var filter = extendedBillData == null ? null : productFilter(extendedBillData);
        if (UniqueForms(productThingDef) is { } uniques)
        {
            countingUnique = true;
            try
            {
                foreach (var unique in uniques)
                {
                    if (filter == null || !filter.Allows(unique))
                    {
                        __result += (int)countProducts.Invoke(null, [extendedBillData, unique, bill, recipeWorkerCounter, false]);
                    }
                }
            }
            finally
            {
                countingUnique = false;
            }
        }

        var unfinished = CountUnfinished(bill, productThingDef);
        __result += unfinished;
        if (tallying == bill)
        {
            tally += unfinished;
            ran = true;
        }
    }

    /// <summary>
    /// The products of the unfinished items whose recipe makes this item, on the map being counted: lying there or carried
    /// by the colony's pawns. That's the bill's map, or with the MultiFloors fork counting bills across levels, each level
    /// in turn, as it counts the products themselves.
    /// </summary>
    public static int CountUnfinished(
        Bill_Production bill,
        ThingDef product
    )
    {
        var map = CountedMap(bill);
        if (map == null)
        {
            return 0;
        }

        var count = 0;
        foreach (var def in UnfinishedDefs())
        {
            foreach (var thing in map.listerThings.ThingsOfDef(def))
            {
                count += UnfinishedCount(thing, bill, product);
            }
        }

        foreach (var pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        {
            if (pawn.carryTracker?.CarriedThing is { } carried)
            {
                count += UnfinishedCount(carried, bill, product);
            }
        }

        return count;
    }

    // How many of the product an unfinished item makes, if it's one of the product's and its stuff is allowed
    private static int UnfinishedCount(
        Thing thing,
        Bill_Production bill,
        ThingDef product
    ) => thing is UnfinishedThing { Recipe.products: { Count: > 0 } products } unfinished && products[0].thingDef == product
         && (!bill.limitToAllowedStuff || !product.MadeFromStuff || unfinished.Stuff == null || bill.ingredientFilter.Allows(unfinished.Stuff))
        ? products[0].count
        : 0;

    // The MultiFloors fork's BillsAcrossLevels.MapOf: the level being counted, or the bill's map. Found by name, since
    // Tweaks may run with the Workshop MultiFloors (which counts bills on their own level only) or none
    private static readonly Func<Bill, Map> MapOf = FindMapOf();

    private static Func<Bill, Map> FindMapOf()
    {
        var type = GenTypes.GetTypeInAnyAssembly("MultiFloors.Ordo.BillsAcrossLevels");
        var method = type == null ? null : AccessTools.DeclaredMethod(type, "MapOf", [typeof(Bill)]);
        return method != null && method.ReturnType == typeof(Map) ? AccessTools.MethodDelegate<Func<Bill, Map>>(method) : null;
    }

    private static Map CountedMap(
        Bill bill
    ) => MapOf != null ? MapOf(bill) : bill.Map;

    /// <summary>The unique forms of a weapon, or null if it has none.</summary>
    public static List<ThingDef> UniqueForms(
        ThingDef def
    )
    {
        if (uniqueForms == null)
        {
            var forms = new Dictionary<ThingDef, List<ThingDef>>();
            foreach (var unique in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!unique.HasComp<CompUniqueWeapon>())
                {
                    continue;
                }

                var baseDef = unique.descriptionHyperlinks?.Select(link => link.def).OfType<ThingDef>().FirstOrDefault(other => !other.HasComp<CompUniqueWeapon>())
                              ?? (unique.defName.EndsWith("_Unique") ? DefDatabase<ThingDef>.GetNamedSilentFail(unique.defName.Substring(0, unique.defName.Length - "_Unique".Length)) : null);
                if (baseDef != null && baseDef != unique)
                {
                    if (!forms.TryGetValue(baseDef, out var list))
                    {
                        forms[baseDef] = list = [];
                    }

                    list.Add(unique);
                }
            }

            uniqueForms = forms;
        }

        return uniqueForms.TryGetValue(def, out var found) ? found : null;
    }

    private static List<ThingDef> UnfinishedDefs() =>
        unfinishedDefs ??= DefDatabase<RecipeDef>.AllDefsListForReading.Select(recipe => recipe.unfinishedThingDef).Where(def => def != null).Distinct().ToList();

    public static void Prefix_ShouldDoNow(
        Bill_Production __instance,
        out bool __state
    )
    {
        __state = __instance.paused;
        tallying = __instance;
        tally = 0;
        ran = false;
    }

    // Unfinished items stop new ones being started, never one being finished: a bill the count says is done, which
    // would want more without its unfinished items, stays active to resume one of them
    public static void Postfix_ShouldDoNow(
        Bill_Production __instance,
        bool __state,
        ref bool __result
    )
    {
        var bill = __instance;
        var fullCount = ran && tallying == bill;
        var counted = tally;
        tallying = null;

        var state = States.GetOrCreateValue(bill);
        if (fullCount)
        {
            state.Unfinished = counted;
        }

        state.ResumeOnlyTick = -1;
        if (__result || !On || bill.suspended || bill.repeatMode != BillRepeatModeDefOf.TargetCount || __state || state.Unfinished <= 0
            || bill is not Bill_ProductionWithUft uftBill || !AnyResumable(uftBill, null))
        {
            return;
        }

        // Answered from BillCountCache when it's on, so this costs little
        var finished = bill.recipe.WorkerCounter.CountProducts(bill) - state.Unfinished;
        if (finished >= bill.targetCount)
        {
            return;
        }

        // ShouldDoNow paused it on reaching the target with the unfinished items; it isn't satisfied yet
        bill.paused = false;
        state.ResumeOnlyTick = Find.TickManager.TicksGame;
        __result = true;
    }

    /// <summary>True when the bill is active only so its unfinished items can be finished.</summary>
    public static bool ResumeOnly(
        Bill bill
    ) => bill is Bill_Production production && States.TryGetValue(production, out var state)
         && state.ResumeOnlyTick >= 0 && state.ResumeOnlyTick == Find.TickManager.TicksGame;

    // An unfinished item vanilla's work giver would resume for this bill: its bound one, or one of its recipe made by
    // the pawn (any pawn when null), as WorkGiver_DoBill.ClosestUnfinishedThingForBill finds them. No Job Authors lets
    // anyone resume the bound one, and hides who made it; one no bill holds is resumed only with some of its settings.
    private static bool AnyResumable(
        Bill_ProductionWithUft bill,
        Pawn pawn
    )
    {
        var shared = SharedAuthors.For(bill.recipe);
        if (bill.BoundUft != null)
        {
            return pawn == null || shared || bill.BoundWorker == pawn;
        }

        var map = bill.Map;
        if (map == null || bill.recipe.unfinishedThingDef == null || shared && !SharedAuthors.TakeUpUnbound)
        {
            return false;
        }

        foreach (var thing in map.listerThings.ThingsOfDef(bill.recipe.unfinishedThingDef))
        {
            if (thing is UnfinishedThing unfinished && unfinished.Recipe == bill.recipe
                && (shared || unfinished.Creator != null && (pawn == null || unfinished.Creator == pawn)))
            {
                return true;
            }
        }

        return false;
    }

    // While resume only, only a pawn who can resume one of its unfinished items may take the bill
    public static void Postfix_PawnAllowedToStartAnew(
        Bill __instance,
        Pawn p,
        ref bool __result
    )
    {
        if (__result && ResumeOnly(__instance) && !AnyResumable((Bill_ProductionWithUft)__instance, p))
        {
            __result = false;
        }
    }

    // And if that pawn can't reach its unfinished item, it doesn't start a new one instead
    public static bool Prefix_TryFindBestBillIngredients(
        Bill bill,
        ref bool __result
    )
    {
        if (!ResumeOnly(bill))
        {
            return true;
        }

        __result = false;
        return false;
    }

    public static void Postfix_UnfinishedChanged()
    {
        if (On)
        {
            BillCountCache.Clear();
        }
    }
}
