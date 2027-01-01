using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

// Nice Bill Tab's category view of the recipes, with RecipeTypes' groups in place of the game's categories, and an
// "Add all" button on each group
public static class RecipeGroups
{
    private const int CategoryView = 2;
    private const int ConfirmFrom = 6;

    private static int otherView = 1;

    public static bool Shown => NiceBillTab.Settings.RecipeListMode == CategoryView;

    // To the category view, or back to the one before it. This is Nice Bill Tab's own setting, so it's saved as such.
    public static void Toggle()
    {
        if (Shown)
            NiceBillTab.Settings.RecipeListMode = otherView;
        else
        {
            otherView = NiceBillTab.Settings.RecipeListMode;
            NiceBillTab.Settings.RecipeListMode = CategoryView;
        }

        NiceBillTabMod.instance.WriteSettings();
        CategoryTreeBuilder.RefreshTree();
    }

    public static bool BuildCategoryTree_Prefix(
        List<RecipeHolder> __0
    )
    {
        if (!BillThingsMod.Settings.recipeTypes)
            return true;
        Drawer.SetTree(Build(__0));
        return false;
    }

    public static CategoryTreeNode Build(
        List<RecipeHolder> recipes
    )
    {
        var root = new CategoryTreeNode(ThingCategoryDefOf.Root) { Expanded = true };
        foreach (var holder in recipes)
        {
            var node = root;
            foreach (var category in RecipeTypes.PathOf(holder.recipe))
                node = node.GetOrCreateChild(category);
            node.AddRecipe(holder);
        }

        Sort(root);
        return root;
    }

    private static void Sort(
        CategoryTreeNode node
    )
    {
        var sorted = new Dictionary<ThingCategoryDef, CategoryTreeNode>();
        foreach (var category in node.Children.Keys.OrderBy(RecipeTypes.Order))
            sorted[category] = node.Children[category];
        node.Children = sorted;
        foreach (var child in node.Children.Values)
            Sort(child);
    }

    // A list, not an iterator: an iterator's hidden class can't load without Nice Bill Tab, and the game then drops every
    // type in the mod
    public static List<RecipeHolder> RecipesIn(
        CategoryTreeNode node
    )
    {
        var recipes = new List<RecipeHolder>();
        foreach (var child in node.Children.Values)
            recipes.AddRange(RecipesIn(child));
        recipes.AddRange(node.Recipes);
        return recipes;
    }

    // The label is a 24 high bar from X to width; clicks on the button are taken before the bar sees them
    public static void DrawLabel_Prefix(
        CategoryTreeNode node,
        float Y,
        float X,
        float width,
        out Rect __state
    )
    {
        __state = new Rect(X, Y, width - X, 24f);
        if (BillThingsMod.Settings.queueGroups && Widgets.ButtonInvisible(AddButton(__state)))
            AskToAdd(node);
    }

    public static void DrawLabel_Postfix(
        CategoryTreeNode node,
        Rect __state
    )
    {
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight, ColoredText.SubtleGrayColor))
        {
            var button = AddButton(__state);
            if (BillThingsMod.Settings.queueGroups && Mouse.IsOver(__state))
            {
                Widgets.DrawBoxSolid(button, new Color(0.31f, 0.25f, 0.15f));
                Widgets.DrawHighlightIfMouseover(button);
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.white;
                Widgets.Label(button, "Ordo_BillThings_AddAll".Translate());
                TooltipHandler.TipRegion(button, "Ordo_BillThings_AddAllTip".Translate());
            }
            else
                Widgets.Label(button, RecipesIn(node).Count().ToString());
        }

        GUI.color = Color.white;
    }

    private static Rect AddButton(
        Rect bar
    ) => new(bar.xMax - 58f, bar.y + 3f, 54f, 18f);

    private static void AskToAdd(
        CategoryTreeNode node
    )
    {
        var bench = TabBillsDrawer.LastSelTable;
        var recipes = Missing(node, bench);
        if (recipes.Count == 0)
        {
            Messages.Message("Ordo_BillThings_AddAllNone".Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }

        var label = Label(node);
        if (recipes.Count < ConfirmFrom)
            AddAll(bench, recipes, label);
        else
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("Ordo_BillThings_AddAllConfirm".Translate(recipes.Count, label), () => AddAll(bench, recipes, label)));
    }

    // A row of batch sizes counts once, and is there already when any of them has a bill
    public static List<RecipeHolder> Missing(
        CategoryTreeNode node,
        Building_WorkTable bench
    ) => RecipesIn(node).Where(holder => !(RecipeList.BatchesOf(holder) ?? [holder])
        .Any(batch => bench.BillStack.Bills.Any(bill => bill.recipe == batch.recipe && bill.precept == batch.style))).ToList();

    private static string Label(
        CategoryTreeNode node
    ) => node.Recipes.Count > 0 ? RecipeTypes.Label([node.Parent?.categoryDef ?? node.categoryDef, node.categoryDef]) : node.categoryDef.LabelCap.ToString();

    public static BillGroup AddAll(
        Building_WorkTable bench,
        List<RecipeHolder> recipes,
        string label
    )
    {
        if (bench is not { Spawned: true } || BillGroups.Instance is not { } groups)
            return null;
        var bills = new List<Bill>();
        foreach (var holder in recipes)
        {
            var bill = holder.recipe.MakeNewBill(holder.style);
            bench.BillStack.AddBill(bill);
            bills.Add(bill);
        }

        var group = groups.Make(label, bills);
        QueueGroups.SetGrouping(QueueGrouping.Mine);
        TabBillsDrawer.shouldRefreshFilter = true;
        SoundDefOf.Click.PlayOneShotOnCamera();
        return group;
    }
}
