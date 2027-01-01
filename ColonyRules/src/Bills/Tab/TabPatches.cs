using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NiceBillTab;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

[StaticConstructorOnStartup]
public static class TabPatches
{
    // For the scenarios: how many of the patches went in
    public static int Applied { get; private set; }
    public static int Wanted { get; private set; }

    static TabPatches()
    {
        // Now that the defs are loaded, and before a game is: reading settings while a save loads would break the loading
        _ = BillThingsMod.Settings;
        if (Ordo.ColonyRules.Parts.Bills && Ordo.ColonyRules.Parts.NiceBillTab)
            Patch(new Harmony(BillThingsMod.HarmonyId));
    }

    // Apart, so that nothing looks for Nice Bill Tab's types without it
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(
        Harmony harmony
    )
    {
        var drawer = typeof(TabBillsDrawer);

        Wanted++;
        if (!Drawer.Ready)
            Log.Warning("[ColonyRules] Nice Bill Tab has changed, so its own bill cards are shown.");
        else if (harmony.TryPatch(AccessTools.Method(drawer, "DrawBillPreview"), "TabBillsDrawer.DrawBillPreview", "Nice Bill Tab's own bill cards are shown",
                     prefix: new HarmonyMethod(typeof(BillCards), nameof(BillCards.DrawBillPreview_Prefix)) { priority = Priority.Last }))
            Applied++;

        // Groups. Their card prefix runs before BillCards', which draws the card in what's left of the space.
        const string noGroups = "the bill queue has no groups";
        Add(harmony, "DrawBillPreview", noGroups, new HarmonyMethod(typeof(QueueGroups), nameof(QueueGroups.DrawBillPreview_Prefix)) { priority = Priority.First },
            new HarmonyMethod(typeof(QueueGroups), nameof(QueueGroups.DrawBillPreview_Postfix)));
        Add(harmony, "DrawBillQueue", noGroups, new HarmonyMethod(typeof(QueueGroups), nameof(QueueGroups.DrawBillQueue_Prefix)),
            new HarmonyMethod(typeof(QueueGroups), nameof(QueueGroups.DrawBillQueue_Postfix)));
        Add(harmony, "HandleBillDrop", "bills can't be dragged into groups", new HarmonyMethod(typeof(QueueGroups), nameof(QueueGroups.HandleBillDrop_Prefix)));
        Add(harmony, "DrawRecipeTreeNodeLabel", "recipe groups have no Add all button", new HarmonyMethod(typeof(RecipeGroups), nameof(RecipeGroups.DrawLabel_Prefix)),
            new HarmonyMethod(typeof(RecipeGroups), nameof(RecipeGroups.DrawLabel_Postfix)));
        Wanted++;
        if (Drawer.HasTree && harmony.TryPatch(AccessTools.Method(typeof(CategoryTreeBuilder), "BuildCategoryTree"), "CategoryTreeBuilder.BuildCategoryTree",
                "recipes keep Nice Bill Tab's categories", prefix: new HarmonyMethod(typeof(RecipeGroups), nameof(RecipeGroups.BuildCategoryTree_Prefix))))
            Applied++;

        // After the Expansion's prefixes, which hide recipes and make room for its own buttons
        Wanted++;
        if (harmony.TryPatch(AccessTools.Method(drawer, nameof(TabBillsDrawer.DrawRecipeList), [typeof(List<RecipeHolder>), typeof(float), typeof(float), typeof(float)]),
                "TabBillsDrawer.DrawRecipeList", "recipes can't be filtered by what's makeable, and batch sizes keep their own rows",
                prefix: new HarmonyMethod(typeof(RecipeList), nameof(RecipeList.DrawRecipeList_Prefix)) { priority = Priority.Last }))
            Applied++;
        var postfix = new HarmonyMethod(typeof(RecipeRows), nameof(RecipeRows.DrawRecipe_Postfix));
        foreach (var (row, prefix) in new[]
                 {
                     ("DrawRecipePreviewCompact", nameof(RecipeRows.DrawRecipePreviewCompact_Prefix)),
                     ("DrawRecipePreview", nameof(RecipeRows.DrawRecipePreview_Prefix)),
                 })
        {
            Wanted++;
            if (harmony.TryPatch(AccessTools.Method(drawer, row), "TabBillsDrawer." + row, "recipe rows don't show bills, stock and batch sizes",
                    prefix: new HarmonyMethod(typeof(RecipeRows), prefix) { priority = Priority.Last }, postfix: postfix))
                Applied++;
        }

        if (Drawer.ExpansionActive)
        {
            Wanted++;
            if (harmony.TryPatch(Drawer.ExpansionSearch, "SideBySideBillsTabDrawer.DrawRecipeSearch", "the Makeable button is above the recipes instead of beside the search",
                    prefix: new HarmonyMethod(typeof(RecipeList), nameof(RecipeList.DrawRecipeSearch_Prefix))))
                Applied++;
        }
    }

    private static void Add(
        Harmony harmony,
        string method,
        string lost,
        HarmonyMethod prefix,
        HarmonyMethod postfix = null
    )
    {
        Wanted++;
        if (harmony.TryPatch(AccessTools.Method(typeof(TabBillsDrawer), method), "TabBillsDrawer." + method, lost, prefix: prefix, postfix: postfix))
            Applied++;
    }
}
