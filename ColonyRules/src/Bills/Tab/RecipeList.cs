using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

// Which rows the recipe list has: only what can be made now, when that's switched on, and one row for all the batch
// sizes of a recipe
public static class RecipeList
{
    private const float MaxAge = 2f;
    private const int ChecksPerFrame = 8;
    private const float ToggleWidth = 74f;
    private const float GroupsWidth = 56f;

    public static bool MakeableOnly;

    private static readonly Dictionary<RecipeDef, (bool can, float time)> makeable = new();
    private static readonly Dictionary<RecipeDef, string> signatures = new();
    private static Building_WorkTable makeableBench;
    private static int makeableVersion;
    // When the buttons were last drawn beside the Expansion's search
    private static int searchFrame = -1;

    // The shown list, what it was made from, and its batches. In an object, as a static field can't name Nice Bill Tab's types
    // (see NiceBillTab in Parts).
    private sealed class Listing
    {
        public Dictionary<RecipeHolder, List<RecipeHolder>> Batches = new();
        public List<RecipeHolder> Source;
        public (int count, bool makeable, int version, bool merge, bool types) Made;
        public List<RecipeHolder> Shown;
    }

    private static readonly Listing listing = new();

    // The row's other batch sizes, itself included, smallest first; null for a recipe of its own
    public static List<RecipeHolder> BatchesOf(
        RecipeHolder holder
    ) => listing.Batches.GetValueOrDefault(holder);

    // Beside the Expansion's recipe search
    public static void DrawRecipeSearch_Prefix(
        ref Rect searchRect,
        bool useDubsCloneSearch
    )
    {
        if (useDubsCloneSearch || TogglesWidth == 0f)
            return;
        searchFrame = Time.frameCount;
        searchRect.width -= TogglesWidth;
        DrawToggles(new Rect(searchRect.xMax + 4f, searchRect.y, TogglesWidth, searchRect.height));
    }

    private static float TogglesWidth => (BillThingsMod.Settings.makeableFilter ? ToggleWidth + 4f : 0f) + (BillThingsMod.Settings.recipeTypes ? GroupsWidth + 4f : 0f);

    private static void DrawToggles(
        Rect rect
    )
    {
        var x = rect.x;
        if (BillThingsMod.Settings.makeableFilter)
        {
            if (Toggle(new Rect(x, rect.y, ToggleWidth, rect.height), "Ordo_BillThings_Makeable", MakeableOnly))
                MakeableOnly = !MakeableOnly;
            x += ToggleWidth + 4f;
        }

        if (BillThingsMod.Settings.recipeTypes && Toggle(new Rect(x, rect.y, GroupsWidth, rect.height), "Ordo_BillThings_RecipeGroups", RecipeGroups.Shown))
            RecipeGroups.Toggle();
    }

    private static bool Toggle(
        Rect rect,
        string key,
        bool on
    )
    {
        Widgets.DrawBoxSolid(rect, on ? new Color(0.36f, 0.42f, 0.24f) : new Color(0.16f, 0.17f, 0.18f));
        Widgets.DrawHighlightIfMouseover(rect);
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter, on ? Color.white : new Color(0.75f, 0.75f, 0.75f)))
            Widgets.Label(rect, key.Translate());
        TooltipHandler.TipRegion(rect, (key + "Tip").Translate());
        if (!Widgets.ButtonInvisible(rect))
            return false;
        (on ? SoundDefOf.Tick_Low : SoundDefOf.Tick_High).PlayOneShotOnCamera();
        return true;
    }

    public static void DrawRecipeList_Prefix(
        ref List<RecipeHolder> filteredRecipes,
        ref float y,
        float width
    )
    {
        var bench = TabBillsDrawer.LastSelTable;
        if (filteredRecipes == null || bench is not { Spawned: true })
            return;
        QueueGroups.DrawBarOverRecipes(ref y, width);
        // Nice Bill Tab's own layout has no search bar to put it beside
        if (TogglesWidth > 0f && searchFrame != Time.frameCount)
        {
            DrawToggles(new Rect(4f, y + 2f, TogglesWidth, 20f));
            y += 24f;
        }

        filteredRecipes = Shown(filteredRecipes, bench);
        if (filteredRecipes.Count == 0 && MakeableOnly && BillThingsMod.Settings.makeableFilter)
        {
            using (new TextBlock(GameFont.Small, TextAnchor.UpperCenter, ColoredText.SubtleGrayColor))
                Widgets.Label(new Rect(0f, y + 16f, width, 24f), "Ordo_BillThings_NothingMakeable".Translate());
        }
    }

    public static List<RecipeHolder> Shown(
        List<RecipeHolder> list,
        Building_WorkTable bench
    )
    {
        var onlyMakeable = MakeableOnly && BillThingsMod.Settings.makeableFilter;
        if (onlyMakeable)
            CheckMakeable(list, bench);
        var from = (list.Count, onlyMakeable, onlyMakeable ? makeableVersion : 0, BillThingsMod.Settings.mergeBatches, BillThingsMod.Settings.recipeTypes);
        if (listing.Shown != null && listing.Source == list && listing.Made == from)
            return listing.Shown;
        listing.Source = list;
        listing.Made = from;
        var shown = list;
        if (onlyMakeable)
        {
            shown = new List<RecipeHolder>();
            foreach (var holder in list)
            {
                if (makeable[holder.recipe].can)
                    shown.Add(holder);
            }
        }

        listing.Batches = new Dictionary<RecipeHolder, List<RecipeHolder>>();
        if (BillThingsMod.Settings.mergeBatches)
            shown = Merge(shown);
        listing.Shown = shown;
        Drawer.ForgetTree();
        return shown;
    }

    // A few of the old answers are renewed each frame; the first look at a bench checks everything at once
    private static void CheckMakeable(
        List<RecipeHolder> list,
        Building_WorkTable bench
    )
    {
        if (makeableBench != bench)
        {
            makeableBench = bench;
            makeable.Clear();
            makeableVersion++;
        }

        List<Pawn> pawns = null;
        var renewed = 0;
        foreach (var holder in list)
        {
            var recipe = holder.recipe;
            var known = makeable.TryGetValue(recipe, out var old);
            if (known && (renewed >= ChecksPerFrame || Time.realtimeSinceStartup - old.time < MaxAge))
                continue;
            if (known)
                renewed++;
            pawns ??= Workers.On(bench.Map);
            var can = CanMake(recipe, bench, pawns);
            makeable[recipe] = (can, Time.realtimeSinceStartup);
            if (!known || can != old.can)
                makeableVersion++;
        }
    }

    public static bool CanMake(
        RecipeDef recipe,
        Building_WorkTable bench,
        List<Pawn> pawns
    ) => Workers.AnyoneCan(recipe, bench.def, pawns) && Stock.Of(bench.Map).Missing(recipe, null, bench).Count == 0;

    private static List<RecipeHolder> Merge(
        List<RecipeHolder> list
    )
    {
        var groups = new Dictionary<string, List<RecipeHolder>>();
        foreach (var holder in list)
        {
            if (Signature(holder) is not { } key)
                continue;
            if (!groups.TryGetValue(key, out var same))
                groups[key] = same = new List<RecipeHolder>();
            // Smallest first; those making the same number stay in order
            var at = same.Count;
            while (at > 0 && Amount(same[at - 1]) > Amount(holder))
                at--;
            same.Insert(at, holder);
        }

        // Two recipes making the same number differ in some other way, so they keep their own rows
        foreach (var key in groups.Keys.ToList())
        {
            var amounts = new HashSet<int>();
            foreach (var holder in groups[key])
                amounts.Add(Amount(holder));
            if (amounts.Count < 2 || amounts.Count < groups[key].Count)
                groups.Remove(key);
        }

        if (groups.Count == 0)
            return list;
        var merged = new List<RecipeHolder>(list.Count);
        foreach (var holder in list)
        {
            if (Signature(holder) is not { } signature || !groups.TryGetValue(signature, out var group))
                merged.Add(holder);
            else if (listing.Batches.TryAdd(group[0], group))
                merged.Add(group[0]);
        }

        return merged;
    }

    public static int Amount(
        RecipeHolder holder
    ) => holder.recipe.products[0].count;

    // The same for recipes that differ only in how much they take and make; null for one that can't be merged
    private static string Signature(
        RecipeHolder holder
    )
    {
        var recipe = holder.recipe;
        if (holder.style != null || recipe.products is not { Count: 1 } || !recipe.specialProducts.NullOrEmpty())
            return null;
        if (signatures.TryGetValue(recipe, out var signature))
            return signature;
        var ingredients = recipe.ingredients
            .Select(ingredient => string.Join(",", ingredient.filter.AllowedThingDefs.Select(def => def.shortHash).OrderBy(hash => hash)))
            .OrderBy(filter => filter);
        return signatures[recipe] = $"{recipe.products[0].thingDef.defName}|{recipe.products[0].stuff?.defName}|{recipe.requiredGiverWorkType?.defName}|{string.Join(";", ingredients)}";
    }
}
