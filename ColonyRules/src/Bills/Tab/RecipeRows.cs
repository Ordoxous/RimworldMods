using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

// What this mod adds to a recipe's row, after its name: a tick when the bench has a bill for it, its batch sizes, and
// how many of the product there are. Clicks are taken before Nice Bill Tab's row sees them, and the drawing goes on top.
public static class RecipeRows
{
    private const float Height = 18f;

    public class Row
    {
        public RecipeHolder Holder;
        public Rect Icon;
        public Rect Queued;
        public List<(Rect rect, RecipeHolder holder)> Batches;
        public Rect Stock;
        public int StockCount;
        public List<Bill> Bills;
    }

    private static readonly Dictionary<string, float> widths = new();
    private static readonly Dictionary<(RecipeDef, Precept_ThingStyle), List<Bill>> bills = new();
    private static int billsFrame = -1;

    private static BillThingsSettings Settings => BillThingsMod.Settings;

    // The row in the compact and category views: DrawRecipePreviewCompact shrinks its rect by 4, puts a 24 wide icon 4
    // inside that, and the name 12 after the left edge of the icon's column
    public static void DrawRecipePreviewCompact_Prefix(
        Rect recipePreviewRect,
        RecipeHolder data,
        ref bool selected,
        out Row __state
    )
    {
        var card = recipePreviewRect.ContractedBy(4f);
        card.height = 28f;
        var icons = NiceBillTab.Settings.PreviewRecipeIngredients && TabBillsDrawer.SimpleIngredientCache != null
                    && TabBillsDrawer.SimpleIngredientCache.TryGetValue(data.recipe, out var ingredients) ? ingredients.Count : 0;
        var right = card.xMax - 8f - icons * 22f - (Drawer.ExpansionActive ? 28f : 0f);
        __state = Prepare(data, new Rect(card.x + 4f, card.y + 2f, 24f, 24f), card.x + 36f, card.y + 5f, right, ref selected);
    }

    // The large view: a 50 wide icon, the name on the first line and the ingredients below
    public static void DrawRecipePreview_Prefix(
        Rect recipePreviewRect,
        RecipeHolder data,
        ref bool selected,
        out Row __state
    )
    {
        var card = recipePreviewRect.ContractedBy(6f);
        card.height = 58f;
        __state = Prepare(data, new Rect(card.x + 4f, card.y + 4f, 50f, 50f), card.x + 62f, card.y + 5f, card.xMax - (Drawer.ExpansionActive ? 36f : 8f), ref selected);
    }

    private static Row Prepare(
        RecipeHolder data,
        Rect icon,
        float left,
        float y,
        float right,
        ref bool selected
    )
    {
        var row = new Row { Holder = data, Icon = icon };
        var batches = Settings.mergeBatches ? RecipeList.BatchesOf(data) : null;
        // Any batch size's selection shows on the row
        if (batches != null && !selected)
        {
            selected = TabBillsDrawer.Selections.Any(selection => selection.SelectedExaclyRecipe && selection.style == null
                && batches.Any(batch => batch.recipe == selection.SelectedRecipe));
        }

        if (Settings.queuedMarks)
        {
            row.Bills = batches == null ? BillsFor(data) : new List<Bill>();
            foreach (var batch in batches ?? [])
                row.Bills.AddRange(BillsFor(batch) ?? []);
        }

        var queuedWidth = row.Bills.NullOrEmpty() ? 0f : row.Bills.Count > 1 ? 18f + Width(row.Bills.Count.ToString()) : 18f;
        var batchWidths = batches == null ? null : new List<float>();
        foreach (var batch in batches ?? [])
            batchWidths.Add(Width(BatchLabel(batch)) + 10f);
        var needed = queuedWidth + (queuedWidth > 0f ? 6f : 0f) + (batchWidths?.Sum(width => width + 3f) ?? 0f);
        var product = data.recipe.products is { Count: > 0 } products ? products[0].thingDef : null;
        var stockWidth = 0f;
        if (Settings.showStock && product != null && TabBillsDrawer.LastSelTable is { Spawned: true } bench)
        {
            row.StockCount = Stock.Of(bench.Map).Count(product);
            stockWidth = Width("Ordo_BillThings_InStock".Translate(row.StockCount)) + 4f;
        }

        // After the name; over the end of a long one, as the tick and batch sizes have to fit. The stock is left out then
        var x = Mathf.Min(left + Width(data.label, GameFont.Small) + 8f, right - needed);
        if (queuedWidth > 0f)
        {
            row.Queued = new Rect(x, y, queuedWidth, Height);
            x += queuedWidth + 6f;
            if (Widgets.ButtonInvisible(row.Queued))
            {
                // Clicking again goes to the next bill
                var current = row.Bills.FindIndex(bill => TabBillsDrawer.Selections.Any(selection => selection.SelectedBill == bill));
                BillCards.GoTo(row.Bills[(current + 1) % row.Bills.Count]);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        if (batches != null)
        {
            row.Batches = new List<(Rect, RecipeHolder)>();
            for (var i = 0; i < batches.Count; i++)
            {
                var rect = new Rect(x, y, batchWidths[i], Height);
                x += batchWidths[i] + 3f;
                row.Batches.Add((rect, batches[i]));
                Drawer.RecipeClick(rect, batches[i]);
            }
        }

        if (stockWidth > 0f && x + stockWidth <= right)
            row.Stock = new Rect(x, y, stockWidth, Height);
        return row;
    }

    public static void DrawRecipe_Postfix(
        Row __state
    )
    {
        var row = __state;
        if (row == null)
            return;
        if (row.Holder.style == null)
            IconBadges.Draw(row.Icon, row.Holder.recipe);
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, false))
        {
            if (row.Queued.width > 0f)
            {
                Widgets.DrawBoxSolid(row.Queued, new Color(0.17f, 0.22f, 0.15f));
                Widgets.DrawHighlightIfMouseover(row.Queued);
                GUI.DrawTexture(new Rect(row.Queued.x + 2f, row.Queued.y + 2f, 14f, 14f), Widgets.CheckboxOnTex);
                if (row.Bills.Count > 1)
                    Widgets.Label(new Rect(row.Queued.x + 17f, row.Queued.y, row.Queued.width, Height), row.Bills.Count.ToString());
                TooltipHandler.TipRegion(row.Queued, "Ordo_BillThings_QueuedTip".Translate(row.Bills.Count));
            }

            if (row.Batches != null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                foreach (var (rect, holder) in row.Batches)
                {
                    var chosen = TabBillsDrawer.Selections.Any(selection => selection.SelectedExaclyRecipe && selection.SelectedRecipe == holder.recipe);
                    Widgets.DrawBoxSolid(rect, chosen ? new Color(0.45f, 0.35f, 0.19f) : new Color(0.31f, 0.25f, 0.15f));
                    Widgets.DrawHighlightIfMouseover(rect);
                    Widgets.Label(rect, BatchLabel(holder));
                    TooltipHandler.TipRegion(rect, "Ordo_BillThings_VariantTip".Translate(holder.label));
                }

                Text.Anchor = TextAnchor.MiddleLeft;
            }

            if (row.Stock.width > 0f)
            {
                GUI.color = row.StockCount > 0 ? new Color(0.62f, 0.7f, 0.62f) : new Color(0.5f, 0.5f, 0.5f);
                Widgets.Label(row.Stock, "Ordo_BillThings_InStock".Translate(row.StockCount));
                TooltipHandler.TipRegion(row.Stock, "Ordo_BillThings_InStockTip".Translate(row.StockCount));
            }
        }

        GUI.color = Color.white;
    }

    private static string BatchLabel(
        RecipeHolder holder
    ) => "x" + RecipeList.Amount(holder);

    private static List<Bill> BillsFor(
        RecipeHolder holder
    )
    {
        if (billsFrame != Time.frameCount)
        {
            billsFrame = Time.frameCount;
            bills.Clear();
            foreach (var bill in TabBillsDrawer.LastSelTable?.billStack?.Bills ?? [])
            {
                if (!bills.TryGetValue((bill.recipe, bill.precept), out var list))
                    bills[(bill.recipe, bill.precept)] = list = new List<Bill>();
                list.Add(bill);
            }
        }

        return bills.GetValueOrDefault((holder.recipe, holder.style));
    }

    // Text sizes, measured once: every row is drawn every frame, on screen or not
    private static float Width(
        string text,
        GameFont font = GameFont.Tiny
    )
    {
        var key = (int)font + text;
        if (widths.TryGetValue(key, out var width))
            return width;
        if (widths.Count > 3000)
            widths.Clear();
        using (new TextBlock(font))
            return widths[key] = Text.CalcSize(text).x;
    }
}
