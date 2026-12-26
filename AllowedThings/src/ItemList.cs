using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// The items of a category under a heading per subcategory, as a list or as icons. In the list, an item's row is
/// drawn by vanilla's own <c>Listing_TreeThingFilter.DoThingDef</c>, so what other mods patch into it still works. Rows can grow (Vanilla Ranching
/// Expanded lists a pen's animals under theirs), so each is measured when drawn, and those out of view are skipped by the
/// height they had.
/// </summary>
public sealed class ItemList
{
    private sealed class Row
    {
        public CategoryNode Node;
        public ThingDef Item; // null for the category's heading
        public bool Undiscovered; // one row for all of the category's
        public List<ThingDef> Tiles; // a row of icons, where null is the undiscovered ones
    }

    private static readonly QuickSearchFilter NoSearch = new();
    private static readonly Color CountColor = new(0.62f, 0.6f, 0.4f);
    public static readonly Color NotAllowedColor = new(1f, 0.6f, 0.2f);

    private sealed class Section
    {
        public CategoryNode Node;
        public List<ThingDef> Items;
        public bool Undiscovered;
    }

    private readonly List<Section> sections = new();
    private readonly List<Row> rows = new();
    private int rowsFor = -1; // icons in a row, or 0 for the list
    private readonly Dictionary<(ThingCategoryDef, ThingDef, bool), float> heights = new();
    private (FilterModel, int, CategoryNode, string, bool, HashSet<ThingDef>, HashSet<ThingDef>, int) madeFor;

    public readonly List<ThingDef> Found = new();

    // only: list just these, from any category. inStock: leave out all others, except from a search.
    public void Update(
        FilterModel model,
        CategoryNode selected,
        string search,
        bool showBlocked,
        HashSet<ThingDef> only = null,
        HashSet<ThingDef> inStock = null
    )
    {
        if (search.Length > 0 || only != null)
            inStock = null;
        var key = (model, model.Version, selected, search, showBlocked, only, inStock, inStock?.Count ?? 0);
        if (key.Equals(madeFor))
            return;

        madeFor = key;
        rowsFor = -1;
        sections.Clear();
        Found.Clear();
        foreach (var node in (search.Length > 0 || only != null ? model.Root : selected).ThisAndDescendants())
        {
            var whole = search.Length > 0 && CategoryMatches(node, search);
            var items = node.Items.Where(def => only?.Contains(def) ??
                                                (showBlocked || !model.Blocked(def)) &&
                                                (inStock == null || inStock.Contains(def)) &&
                                                (search.Length == 0 || whole || ItemMatches(def, search))).ToList();
            var undiscovered = search.Length == 0 && only == null && inStock == null && node.Undiscovered.Count > 0;
            if (items.Count == 0 && !undiscovered)
                continue;

            sections.Add(new Section { Node = node, Items = items, Undiscovered = undiscovered });
            Found.AddRange(items);
        }
    }

    public bool Empty => sections.Count == 0;

    private void MakeRows(
        int perRow
    )
    {
        if (rowsFor == perRow)
            return;

        rowsFor = perRow;
        rows.Clear();
        foreach (var section in sections)
        {
            rows.Add(new Row { Node = section.Node });
            if (perRow > 0)
            {
                var tiles = section.Undiscovered ? section.Items.Append(null) : section.Items;
                rows.AddRange(tiles.Chunk(perRow).Select(chunk => new Row { Node = section.Node, Tiles = chunk.ToList() }));
                continue;
            }

            rows.AddRange(section.Items.Select(def => new Row { Node = section.Node, Item = def }));
            if (section.Undiscovered)
                rows.Add(new Row { Node = section.Node, Undiscovered = true });
        }
    }

    // onHeading: a heading's name was clicked
    public void Draw(
        Rect rect,
        FilterContext context,
        FilterModel model,
        bool searching,
        bool icons,
        Action<CategoryNode> onHeading
    )
    {
        MakeRows(icons ? Mathf.Max(1, Mathf.FloorToInt((rect.width - 16f + ItemTile.Gap) / (ItemTile.Size + ItemTile.Gap))) : 0);
        var listing = new Listing_TreeThingFilter(context.Filter, context.Parent, null, null, context.SmallVolumeHidden, NoSearch);
        var line = listing.lineHeight + listing.verticalSpacing;
        var view = new Rect(0f, 0f, rect.width - 16f, rows.Sum(row => HeightOf(row, line)));
        var state = context.State;
        Widgets.BeginScrollView(rect, ref state.scrollPosition, view);
        try
        {
            var top = state.scrollPosition.y;
            listing.visibleRect = new Rect(0f, top, view.width, rect.height);
            listing.Begin(new Rect(0f, 0f, view.width, Mathf.Max(view.height, rect.height)));
            try
            {
                foreach (var row in rows)
                {
                    var y = listing.curY;
                    var height = HeightOf(row, line);
                    if (y + height < top || y > top + rect.height)
                    {
                        listing.curY = y + height;
                        continue;
                    }

                    if (row.Tiles != null)
                        DrawTiles(listing, row, context, model);
                    else if (row.Item != null)
                        DrawItem(listing, row.Item, context, model);
                    else if (row.Undiscovered)
                        DrawUndiscovered(listing, row.Node, model);
                    else
                        DrawHeading(listing, row.Node, model, searching, onHeading);
                    if (row.Tiles == null)
                        heights[(row.Node.Def, row.Item, row.Undiscovered)] = listing.curY - y;
                }
            }
            finally
            {
                listing.End();
            }
        }
        finally
        {
            Widgets.EndScrollView();
        }
    }

    private static void DrawItem(
        Listing_TreeThingFilter listing,
        ThingDef def,
        FilterContext context,
        FilterModel model
    )
    {
        var before = context.Filter.Allows(def);
        var y = listing.curY;
        // Before the row, as Mint Menus takes any click on the name
        if (RightClicked(new Rect(0f, y, listing.LabelWidth, listing.lineHeight)))
            FilterMenu.OpenFor(model, def);
        // No map, so the original doesn't draw its own count, which has only stored resources
        listing.DoThingDef(def, 0, null);
        DrawCount(listing, def, y, context);
        if (context.Filter.Allows(def) != before)
            model.MarkDirty();
    }

    // Where the original has its count, left of the mark for items sold by the tenth
    private static void DrawCount(
        Listing_TreeThingFilter listing,
        ThingDef def,
        float y,
        FilterContext context
    )
    {
        var here = context.NotAllowedHere.GetValueOrDefault(def);
        if (Event.current.type != EventType.repaint || StockCounter.Count(def, context.Map) is var count && count <= 0 && here <= 0)
            return;

        string text = here > 0 ? "Ordo_AllowedThings_Here".Translate(here) : count.ToStringCached();
        var width = Text.CalcSize(text).x + 4f;
        var rect = new Rect(listing.LabelWidth - 23f - width, y, width, listing.lineHeight);
        // Over the end of a long name
        if (listing.XAtIndentLevel(1) + 18f + Text.CalcSize(def.LabelCap).x > rect.x)
            Widgets.DrawBoxSolid(rect, Widgets.MenuSectionBGFillColor);
        using (new TextBlock(TextAnchor.MiddleRight, here > 0 ? NotAllowedColor : CountColor))
            Widgets.Label(rect, text);
        if (here > 0)
            TooltipHandler.TipRegion(rect, HereTip(here, count));
    }

    public static string HereTip(
        int here,
        int onMap
    ) => "Ordo_AllowedThings_HereTip".Translate(here) + "\n\n" + "Ordo_AllowedThings_OnMap".Translate(onMap);

    private static void DrawTiles(
        Listing_TreeThingFilter listing,
        Row row,
        FilterContext context,
        FilterModel model
    )
    {
        var tile = new Rect(0f, listing.curY + 2f, ItemTile.Size, ItemTile.Size);
        foreach (var def in row.Tiles)
        {
            if (def == null)
                ItemTile.DrawUndiscovered(tile, row.Node.Undiscovered, model);
            else
                ItemTile.Draw(tile, def, context, model);
            tile.x += ItemTile.Size + ItemTile.Gap;
        }

        listing.curY += ItemTile.Size + ItemTile.Gap;
    }

    private static void DrawUndiscovered(
        Listing_TreeThingFilter listing,
        CategoryNode node,
        FilterModel model
    )
    {
        var before = model.Filter.AllowedDefCount;
        listing.DoUndiscoveredEntry(0, true, node.Undiscovered);
        if (model.Filter.AllowedDefCount != before)
            model.MarkDirty();
    }

    private static void DrawHeading(
        Listing_TreeThingFilter listing,
        CategoryNode node,
        FilterModel model,
        bool searching,
        Action<CategoryNode> onHeading
    )
    {
        var row = listing.GetRect(listing.lineHeight);
        listing.Gap(listing.verticalSpacing);
        Widgets.DrawLightHighlight(row);
        var label = new Rect(row.x + 4f, row.y, listing.LabelWidth - 8f, row.height);
        Widgets.DrawHighlightIfMouseover(label);
        using (new TextBlock(TextAnchor.MiddleLeft, Color.white))
            Widgets.Label(label, node.Label.Truncate(label.width));
        if (RightClicked(label))
            FilterMenu.OpenFor(model, node);
        TooltipHandler.TipRegionByKey(label, "Ordo_AllowedThings_CategoryTip");
        if (Widgets.ButtonInvisible(label))
            onHeading(node);

        // A search shows part of the category, which its tick would change all of
        if (!searching)
            CategoryTick(new Rect(listing.LabelWidth, row.y, listing.lineHeight, listing.lineHeight), node, model);
    }

    public static bool RightClicked(
        Rect rect
    )
    {
        if (Event.current.type != EventType.mouseDown || Event.current.button != 1 || !Mouse.IsOver(rect))
            return false;
        Event.current.Use();
        return true;
    }

    public static void CategoryTick(
        Rect rect,
        CategoryNode node,
        FilterModel model
    )
    {
        if (node.Usable == 0)
            return;
        var state = Widgets.CheckboxMulti(rect, node.State, paintable: true);
        if (state == node.State)
            return;
        FilterEditor.SetCategory(model, node, state == MultiCheckboxState.On, false);
        model.MarkDirty();
        model.Refresh();
    }

    private float HeightOf(
        Row row,
        float line
    ) => row.Tiles != null ? ItemTile.Size + ItemTile.Gap : heights.TryGetValue((row.Node.Def, row.Item, row.Undiscovered), out var height) ? height : line;

    private static bool CategoryMatches(
        CategoryNode node,
        string search
    )
    {
        // The root ("Root", "Everything") isn't a name to search for
        for (var at = node; at.Parent != null; at = at.Parent)
        {
            if (Contains(at.Def.label, search))
                return true;
        }

        return false;
    }

    private static bool ItemMatches(
        ThingDef def,
        string search
    ) => Contains(def.label, search) || Contains(def.modContentPack?.Name, search);

    private static bool Contains(
        string text,
        string search
    ) => text != null && text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
}
