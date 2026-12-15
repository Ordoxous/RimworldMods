using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// Choosing an upgrade: clicking an item's icon lists only what could take its place (what can't be worn with it), each
// compared with it at the same material and quality: the sort's stat (or the armor, sorted by name), the body part
// groups it covers or leaves bare, and what else it would replace. Hovering any piece in the catalog previews the outfit
// with it swapped in: the grid, the protection and the footer show the result before it's picked.
public partial class Dialog_OutfitPlanner
{
    private static readonly Color Better = new(0.45f, 0.85f, 0.45f);
    private static readonly Color PreviewColor = new(0.55f, 0.75f, 1f);
    private static readonly Color CellAdded = new(0.25f, 0.4f, 0.7f, 0.8f);
    private static readonly Color CellLost = new(0.6f, 0.25f, 0.2f, 0.35f);

    // The item an upgrade is being chosen for, or null
    private OutfitItem replacing;

    // The catalog piece under the mouse in this GUI event, set by the catalog, which is drawn before the outfit
    private ThingDef hovered;

    private (ThingDef thing, Outfit outfit, string key, Outfit preview, OutfitItem added) previewCache;
    private readonly Dictionary<ThingDef, List<(string text, Color color)>> compareCache = new();
    private string compareKey;

    // Kept only while it's still one of the outfit's wearable items: undo, removing it or another outfit end it
    private OutfitItem Replacing(
        Outfit outfit
    )
    {
        if (replacing != null && (outfit == null || !outfit.WearableItems.Contains(replacing)))
        {
            replacing = null;
        }

        return replacing;
    }

    // What changes whenever an outfit's items or their stats do
    private static string ItemsKey(
        Outfit outfit
    ) => outfit.forChildren + string.Join(",", outfit.items.Select(i => $"{i.thingDef}/{i.stuffDef}/{i.minQuality}"));

    // A new item for a piece picked in place of others, taking the bill settings of the one it replaces (the one being
    // upgraded, or the only one), and its material when it can be made of that
    private OutfitItem NewItem(
        ThingDef thing,
        List<OutfitItem> clashing
    )
    {
        var item = OutfitItem.For(thing);
        var from = replacing != null && clashing.Contains(replacing) ? replacing : clashing.Count == 1 ? clashing[0] : null;
        if (from == null)
        {
            return item;
        }

        item.repeatModeDef = from.repeatModeDef;
        item.count = from.count;
        item.minQuality = from.minQuality;
        item.minHp = from.minHp;
        item.countWorn = from.countWorn;
        if (from.Stuff is { } stuff && ApparelCatalog.Stuffs(thing, item.Recipe).Contains(stuff))
        {
            item.stuffDef = stuff.defName;
        }

        return item;
    }

    // Picks a piece: takes it out if it's in, else swaps it in for what it can't be worn with, where the first of them
    // was. Upgrading carries on with the new piece.
    private void Pick(
        Outfit outfit,
        ThingDef thing
    )
    {
        if (Contains(outfit, thing))
        {
            outfit.items.RemoveAll(i => i.thingDef == thing.defName);
            return;
        }

        var clashing = Clashes(outfit, thing);
        var added = NewItem(thing, clashing);
        var at = clashing.Count > 0 ? outfit.items.IndexOf(clashing[0]) : -1;
        outfit.items.RemoveAll(i => clashing.Contains(i));
        if (at >= 0 && at <= outfit.items.Count)
        {
            outfit.items.Insert(at, added);
        }
        else
        {
            outfit.items.Add(added);
        }

        if (replacing != null && clashing.Contains(replacing))
        {
            replacing = added;
        }
    }

    // The outfit as it would be if the hovered piece were picked, and the item it would add, or null
    private (Outfit preview, OutfitItem added)? Preview(
        Outfit outfit
    )
    {
        if (hovered == null || outfit == null)
        {
            return null;
        }

        var key = ItemsKey(outfit) + replacing?.thingDef;
        if (previewCache.thing != hovered || previewCache.outfit != outfit || previewCache.key != key)
        {
            var preview = new Outfit
            {
                name = outfit.name,
                forChildren = outfit.forChildren,
                requirementFor = outfit.requirementFor,
                items = outfit.items.ToList(),
            };
            OutfitItem added = null;
            if (Contains(outfit, hovered))
            {
                preview.items.RemoveAll(i => i.thingDef == hovered.defName);
            }
            else
            {
                var clashing = Clashes(outfit, hovered);
                added = NewItem(hovered, clashing);
                preview.items.RemoveAll(i => clashing.Contains(i));
                preview.items.Add(added);
            }

            previewCache = (hovered, outfit, key, preview, added);
        }

        return (previewCache.preview, previewCache.added);
    }

    // The material a piece is compared at: the replaced piece's, if it can be made of it, else its default
    private static ThingDef CompareStuff(
        ThingDef thing,
        OutfitItem with
    )
    {
        if (!thing.MadeFromStuff)
        {
            return null;
        }

        var stuff = with.StatStuff;
        return stuff != null && GenStuff.AllowedStuffsFor(thing).Contains(stuff) ? stuff : GenStuff.DefaultStuffFor(thing);
    }

    // A candidate against the item being replaced, as coloured parts: the sort's stat (the armor, sorted by name),
    // the grid's groups it covers that the item doesn't and the other way round, and what else it would replace
    private List<(string text, Color color)> Compare(
        Outfit outfit,
        ThingDef thing
    )
    {
        var key = ItemsKey(outfit) + replacing.thingDef + replacing.stuffDef + replacing.minQuality + Settings.sort + Settings.sortStat;
        if (key != compareKey)
        {
            compareCache.Clear();
            compareKey = key;
        }

        if (compareCache.TryGetValue(thing, out var found))
        {
            return found;
        }

        var parts = new List<(string text, Color color)>();
        var old = replacing.Thing;
        var quality = replacing.minQuality;
        var stuff = CompareStuff(thing, replacing);
        var byName = Settings.sort == CatalogSort.Name;
        foreach (var sort in byName ? CatalogSorting.Armor : new[] { Settings.sort })
        {
            var delta = CatalogSorting.Value(thing, sort, stuff, quality) - CatalogSorting.Value(old, sort, replacing.StatStuff, quality);
            var same = Mathf.Abs(delta) < 0.001f;
            if (same && byName)
            {
                continue;
            }

            var better = CatalogSorting.LowerIsBetter(sort) ? delta < 0f : delta > 0f;
            var color = same ? Color.gray : better ? Better : ColorLibrary.RedReadable;
            parts.Add(($"{CatalogSorting.ShortLabel(sort)} {(same ? "=" : CatalogSorting.ValueToString(sort, delta, true))}", color));
        }

        var groups = Axes(outfit.forChildren).groups;
        var before = ApparelCatalog.Interfering(old);
        var after = ApparelCatalog.Interfering(thing);
        foreach (var group in groups)
        {
            var had = before.Contains(group);
            var has = after.Contains(group);
            if (has && !had)
            {
                parts.Add(("+" + group.label, Better));
            }
            else if (had && !has)
            {
                parts.Add(("-" + group.label, ColorLibrary.RedReadable));
            }
        }

        var also = Clashes(outfit, thing).Where(i => i != replacing).Select(i => i.Thing.label).ToList();
        if (also.Count > 0)
        {
            parts.Add(("Ordo.OutfitPlanner.AlsoReplaces".Translate(also.ToCommaList()), ColorLibrary.Gold));
        }

        compareCache[thing] = parts;
        return parts;
    }

    // Coloured parts on one line, as many as fit, then an ellipsis
    private static void DrawParts(
        Rect rect,
        List<(string text, Color color)> parts
    )
    {
        var x = rect.x;
        var gap = Text.CalcSize("  ").x;
        var tint = GUI.color;
        foreach (var (text, color) in parts)
        {
            var width = Text.CalcSize(text).x;
            if (x + width > rect.xMax)
            {
                GUI.color = Color.gray * tint;
                Widgets.Label(new Rect(x, rect.y, rect.xMax - x + 10f, rect.height), "...");
                break;
            }

            GUI.color = color * tint;
            Widgets.Label(new Rect(x, rect.y, width + 2f, rect.height), text);
            x += width + gap;
        }

        GUI.color = tint;
    }

    // Above the catalog while upgrading: what for, and a button to stop
    private float DoReplacingBanner(
        Rect row
    )
    {
        Widgets.DrawBoxSolid(row, CellAdded);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(row.ContractedBy(4f, 0f), "Ordo.OutfitPlanner.Replacing".Translate(replacing.Thing.label).Truncate(row.width - 32f));
        Text.Anchor = TextAnchor.UpperLeft;
        TooltipHandler.TipRegion(row, "Ordo.OutfitPlanner.ReplacingTip".Translate(replacing.Thing.label));
        if (Widgets.ButtonImage(row.RightPartPixels(24f).ContractedBy(4f), Widgets.CheckboxOffTex))
        {
            replacing = null;
            catalogScroll = Vector2.zero;
        }

        return row.height + 4f;
    }
}
