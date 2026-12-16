using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// Choosing an upgrade: clicking an item's icon (or right-clicking its cell) lists what could take its place: what can't
// be worn with it, then what covers the same parts on other layers. Each is compared with everything it would replace, a
// difference to a line, and ranked by the change in the sort's stat. Hovering any piece in the catalog previews the
// outfit with it swapped in: the grid, the protection and the footer show the result before it's picked.
public partial class MainTabWindow_OutfitPlanner
{
    private static readonly Color Better = new(0.45f, 0.85f, 0.45f);
    private static readonly Color PreviewColor = new(0.55f, 0.75f, 1f);
    private static readonly Color CellAdded = new(0.25f, 0.4f, 0.7f, 0.8f);
    private static readonly Color CellLost = new(0.6f, 0.25f, 0.2f, 0.35f);

    // The height of one line of the comparison, in the tiny font
    private const float CompareLineHeight = 16f;

    // The item an upgrade is being chosen for, or null
    private OutfitItem replacing;

    // What everything is compared at: a quality and a material, or null for each piece's own. Kept between openings.
    private static QualityCategory? compareQuality;
    private static ThingDef compareStuff;

    // The catalog piece under the mouse in this GUI event, set by the catalog, which is drawn before the outfit
    private ThingDef hovered;

    private (ThingDef thing, Outfit outfit, string key, Outfit preview, OutfitItem added) previewCache;
    private readonly Dictionary<ThingDef, Comparison> compareCache = new();
    private string compareKey;

    // A candidate against what it'd replace: the lines shown under it, the change on each body part for its tooltip,
    // and the change in the sort's stat, higher being better, that the list is ranked by
    private sealed class Comparison
    {
        public readonly List<(string text, Color color)> lines = new();
        public readonly List<string> perGroup = new();
        public float score;
    }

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

    // Upgrading lists, after what clashes with the item, what covers the same parts on another layer (a mod's hat on
    // its own headgear layer never clashes with a cap): each covers the other's main part, the first group it's made for.
    // Sharing any group would be too loose: a broadwrap, made for the head, neck and shoulders, would pass for a T-shirt.
    private static bool SameParts(
        ThingDef thing,
        ThingDef with
    ) => thing != with && !ApparelCatalog.Clash(thing, with)
        && with.apparel.bodyPartGroups.Count > 0 && ApparelCatalog.Interfering(thing).Contains(with.apparel.bodyPartGroups[0])
        && thing.apparel.bodyPartGroups.Count > 0 && ApparelCatalog.Interfering(with).Contains(thing.apparel.bodyPartGroups[0]);

    // What picking a piece takes out: what it can't be worn with, and while upgrading, the item being upgraded too,
    // as one from another layer doesn't clash with it
    private List<OutfitItem> Removed(
        Outfit outfit,
        ThingDef thing
    )
    {
        var removed = Clashes(outfit, thing).ToList();
        if (replacing != null && !removed.Contains(replacing) && outfit.items.Contains(replacing))
        {
            removed.Insert(0, replacing);
        }

        return removed;
    }

    // What changes whenever an outfit's items or their stats do
    private static string ItemsKey(
        Outfit outfit
    ) => outfit.forChildren + outfit.requirementFor + string.Join(",", outfit.items.Select(i => $"{i.thingDef}/{i.stuffDef}/{i.minQuality}"));

    // A new item for a piece picked in place of others, taking the bill settings of the one it replaces (the one being
    // upgraded, or the only one), and its material when it can be made of that
    private OutfitItem NewItem(
        ThingDef thing,
        List<OutfitItem> removed
    )
    {
        var item = OutfitItem.For(thing);
        var from = replacing != null && removed.Contains(replacing) ? replacing : removed.Count == 1 ? removed[0] : null;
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

    // Picks a piece: takes it out if it's in, else swaps it in for what it replaces, where the first of them was.
    // Upgrading carries on with the new piece.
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

        var removed = Removed(outfit, thing);
        var added = NewItem(thing, removed);
        var at = removed.Count > 0 ? outfit.items.IndexOf(removed[0]) : -1;
        outfit.items.RemoveAll(i => removed.Contains(i));
        if (at >= 0 && at <= outfit.items.Count)
        {
            outfit.items.Insert(at, added);
        }
        else
        {
            outfit.items.Add(added);
        }

        if (replacing != null && removed.Contains(replacing))
        {
            replacing = added;
        }
    }

    // The outfit's items with a piece picked: the items, and the new one, or null when picking takes it out
    private (List<OutfitItem> items, OutfitItem added) Picked(
        Outfit outfit,
        ThingDef thing
    )
    {
        if (Contains(outfit, thing))
        {
            return (outfit.items.Where(i => i.thingDef != thing.defName).ToList(), null);
        }

        var removed = Removed(outfit, thing);
        var added = NewItem(thing, removed);
        return (outfit.items.Where(i => !removed.Contains(i)).Append(added).ToList(), added);
    }

    private static Outfit WithItems(
        Outfit outfit,
        List<OutfitItem> items
    ) => new()
    {
        name = outfit.name,
        forChildren = outfit.forChildren,
        requirementFor = outfit.requirementFor,
        items = items,
    };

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
            var (items, added) = Picked(outfit, hovered);
            previewCache = (hovered, outfit, key, WithItems(outfit, items), added);
        }

        return (previewCache.preview, previewCache.added);
    }

    private static StatDef ArmorStat(
        CatalogSort sort
    ) => sort switch
    {
        CatalogSort.Sharp => StatDefOf.ArmorRating_Sharp,
        CatalogSort.Blunt => StatDefOf.ArmorRating_Blunt,
        CatalogSort.Heat => StatDefOf.ArmorRating_Heat,
        _ => null,
    };

    // An item as it's compared: at the chosen quality and material, where it can be made of it
    private static OutfitItem Valued(
        OutfitItem item
    )
    {
        if (compareQuality == null && compareStuff == null)
        {
            return item;
        }

        var copy = item.Copy();
        if (compareQuality is { } quality)
        {
            copy.minQuality = quality;
        }

        if (compareStuff != null && item.Thing is { MadeFromStuff: true } thing && GenStuff.AllowedStuffsFor(thing).Contains(compareStuff))
        {
            copy.stuffDef = compareStuff.defName;
        }

        return copy;
    }

    private static float StatValue(
        OutfitItem item,
        StatDef stat
    ) => stat.Worker.GetValue(StatRequest.For(item.Thing, item.StatStuff, item.minQuality));

    private static bool BlocksShooting(
        ThingDef thing
    ) => thing.GetCompProperties<CompProperties_Shield>()?.blocksRangedWeapons == true;

    private static bool MixedGenders(
        IEnumerable<OutfitItem> items
    )
    {
        var genders = items.Select(i => i.Thing?.apparel.gender ?? Gender.None).ToList();
        return genders.Contains(Gender.Male) && genders.Contains(Gender.Female);
    }

    // A candidate against what it'd replace (the item being upgraded, and any others it can't be worn with), cached per
    // candidate until the outfit, the item, the sort or what it's compared at changes
    private Comparison Compare(
        Outfit outfit,
        ThingDef thing
    )
    {
        var key = ItemsKey(outfit) + replacing.thingDef + replacing.stuffDef + replacing.minQuality + Settings.sort + Settings.sortStat
            + compareQuality + compareStuff?.defName;
        if (key != compareKey)
        {
            compareCache.Clear();
            compareKey = key;
        }

        if (!compareCache.TryGetValue(thing, out var found))
        {
            compareCache[thing] = found = BuildComparison(outfit, thing);
        }

        return found;
    }

    private Comparison BuildComparison(
        Outfit outfit,
        ThingDef thing
    )
    {
        var c = new Comparison();

        // The whole swap: the new item, at the material and quality it'd get, against everything it replaces, each at
        // its own (or what everything is compared at), and the outfit before against after
        var removedItems = Removed(outfit, thing);
        var addedItem = NewItem(thing, removedItems);
        var valued = outfit.WearableItems.ToDictionary(i => i, Valued);
        var removed = removedItems.Select(i => valued.TryGetValue(i, out var v) ? v : Valued(i)).ToList();
        var added = Valued(addedItem);
        var before = valued.Values.ToList();
        var after = before.Where(i => !removed.Contains(i)).Append(added).ToList();
        var old = valued.TryGetValue(replacing, out var o) ? o : Valued(replacing);
        var groups = Axes(outfit.forChildren).groups;

        void Add(
            string text,
            int judged
        ) => c.lines.Add((text, judged > 0 ? Better : judged < 0 ? ColorLibrary.RedReadable : Color.white));

        // Armor isn't added up across pieces, which cover different parts: it's the change in the share of damage
        // stopped, as the protection column works it out, averaged over the groups the swap touches. The rest is added
        // up: the new piece's less the replaced pieces'.
        var touched = groups.Where(g => ApparelCatalog.Interfering(thing).Contains(g) || removed.Any(i => ApparelCatalog.Interfering(i.Thing).Contains(g))).ToList();
        var stopped = touched.ToDictionary(g => g, g => OutfitProtection.Stats.Select(s =>
            OutfitProtection.Stopped(OutfitProtection.Covering(after, g), s) - OutfitProtection.Stopped(OutfitProtection.Covering(before, g), s)).ToArray());

        float Delta(
            CatalogSort sort
        )
        {
            var armor = ArmorStat(sort);
            if (armor != null)
            {
                var index = System.Array.IndexOf(OutfitProtection.Stats, armor);
                return touched.Count == 0 ? 0f : touched.Average(g => stopped[g][index]);
            }

            return CatalogSorting.Value(added.Thing, sort, added.StatStuff, added.minQuality)
                - removed.Sum(i => CatalogSorting.Value(i.Thing, sort, i.StatStuff, i.minQuality));
        }

        // The sort's stat first, even when it's the same, then the armor, insulation and work that change
        var byName = Settings.sort == CatalogSort.Name;
        var sorts = (byName ? new List<CatalogSort>() : new List<CatalogSort> { Settings.sort })
            .Concat(CatalogSorting.Armor)
            .Concat(new[] { CatalogSort.InsulationCold, CatalogSort.InsulationHeat, CatalogSort.Work })
            .Distinct();
        foreach (var sort in sorts)
        {
            var delta = Delta(sort);
            var lower = CatalogSorting.LowerIsBetter(sort);
            if (sort == Settings.sort)
            {
                c.score = lower ? -delta : delta;
            }

            var same = Mathf.Abs(delta) < 0.001f;
            var label = CatalogSorting.ShortLabel(sort);
            if (same)
            {
                if (!byName && sort == Settings.sort)
                {
                    c.lines.Add(($"{label} =", Color.gray));
                }

                continue;
            }

            var text = ArmorStat(sort) != null
                ? "Ordo.OutfitPlanner.Stopped".Translate(label).ToString() + " " + (delta > 0f ? "+" : "") + delta.ToStringPercent("F0")
                : label + " " + CatalogSorting.ValueToString(sort, delta, true);
            Add(text, (delta > 0f) != lower ? 1 : -1);
        }

        // What the pieces change for their wearer, such as move speed for boots
        var offsetSort = Settings.sort == CatalogSort.Offset ? CatalogSorting.OffsetStat : null;
        var stats = removed.Select(i => i.Thing).Append(thing)
            .SelectMany(t => t.equippedStatOffsets ?? new List<StatModifier>())
            .Select(m => m.stat)
            .Distinct()
            .Where(s => s != offsetSort)
            .OrderBy(s => s.label);
        foreach (var stat in stats)
        {
            var delta = (thing.equippedStatOffsets?.GetStatOffsetFromList(stat) ?? 0f)
                - removed.Sum(i => i.Thing.equippedStatOffsets?.GetStatOffsetFromList(stat) ?? 0f);
            if (Mathf.Abs(delta) >= 0.0001f)
            {
                Add($"{stat.label} {stat.ValueToString(delta, ToStringNumberSense.Offset)}", CatalogSorting.Judge(stat, delta));
            }
        }

        // A shield belt that stops its wearer shooting, which no stat shows
        var blocks = BlocksShooting(thing);
        var blocked = removed.Any(i => BlocksShooting(i.Thing));
        if (blocks && !blocked)
        {
            Add("Ordo.OutfitPlanner.BlocksShooting".Translate(), -1);
        }
        else if (blocked && !blocks)
        {
            Add("Ordo.OutfitPlanner.UnblocksShooting".Translate(), 1);
        }

        // Durability against the item being upgraded (hit points are each piece's own, so not added up), and the
        // weight added up
        var hp = StatValue(added, StatDefOf.MaxHitPoints) - StatValue(old, StatDefOf.MaxHitPoints);
        if (Mathf.Abs(hp) >= 1f)
        {
            Add("Ordo.OutfitPlanner.HitPoints".Translate(hp.ToString("+0;-0")), hp > 0f ? 1 : -1);
        }

        var wearOld = old.Thing.apparel.wearPerDay;
        var wearNew = thing.apparel.wearPerDay;
        if (wearOld > 0f && Mathf.Abs(wearNew / wearOld - 1f) >= 0.05f)
        {
            Add((wearNew > wearOld ? "Ordo.OutfitPlanner.WearsFaster" : "Ordo.OutfitPlanner.WearsSlower").Translate(Mathf.Abs(wearNew / wearOld - 1f).ToStringPercent("F0")),
                wearNew > wearOld ? -1 : 1);
        }

        var mass = StatValue(added, StatDefOf.Mass) - removed.Sum(i => StatValue(i, StatDefOf.Mass));
        if (Mathf.Abs(mass) >= 0.05f)
        {
            Add($"{StatDefOf.Mass.label} {StatDefOf.Mass.ValueToString(mass, ToStringNumberSense.Offset)}", mass > 0f ? -1 : 1);
        }

        // The grid's groups the outfit would cover that it doesn't now, on any layer, and those it'd leave bare
        bool Covered(
            List<OutfitItem> items,
            BodyPartGroupDef group
        ) => items.Any(i => ApparelCatalog.Interfering(i.Thing).Contains(group));

        var gained = groups.Where(g => Covered(after, g) && !Covered(before, g)).Select(g => g.label).ToList();
        var lost = groups.Where(g => Covered(before, g) && !Covered(after, g)).Select(g => g.label).ToList();
        if (gained.Count > 0)
        {
            Add("Ordo.OutfitPlanner.AlsoCovers".Translate(gained.ToCommaList()), 1);
        }

        if (lost.Count > 0)
        {
            Add("Ordo.OutfitPlanner.LeavesBare".Translate(lost.ToCommaList()), -1);
        }

        var also = removed.Where(i => i != old).Select(i => i.Thing.label).ToList();
        if (also.Count > 0)
        {
            c.lines.Add(("Ordo.OutfitPlanner.AlsoReplaces".Translate(also.ToCommaList()), ColorLibrary.Gold));
        }

        // What it costs beyond what it replaces, material by material
        var costs = new Dictionary<ThingDef, int>();
        foreach (var (item, sign) in removed.Select(i => (i, -1)).Append((added, 1)))
        {
            foreach (var cost in item.Thing.CostListAdjusted(item.StatStuff, errorOnNullStuff: false))
            {
                costs.TryGetValue(cost.thingDef, out var n);
                costs[cost.thingDef] = n + sign * cost.count;
            }
        }

        var changed = costs.Where(kv => kv.Value != 0).OrderByDescending(kv => kv.Value).ToList();
        if (changed.Count > 0)
        {
            var text = "Ordo.OutfitPlanner.CostChange".Translate(changed.Select(kv => $"{kv.Value:+0;-0} {kv.Key.label}").ToCommaList());
            Add(text, changed.All(kv => kv.Value < 0) ? 1 : changed.All(kv => kv.Value > 0) ? -1 : 0);
        }

        // Whether it can be made: the research it still needs, and a bench on the map
        var recipe = addedItem.Recipe;
        var missing = recipe == null ? new List<ResearchProjectDef>() : MissingResearch(recipe);
        if (missing.Count > 0)
        {
            Add("Ordo.OutfitPlanner.NeedsResearch".Translate(missing.Select(r => r.label).ToCommaList()), -1);
        }

        var levels = MultiFloorsLevels.WithLevels(Find.CurrentMap).ToList();
        if (levels.Count > 0 && recipe != null && !recipe.AllRecipeUsers.Any(u => levels.Any(m => m.listerThings.ThingsOfDef(u).Any())))
        {
            c.lines.Add(("Ordo.OutfitPlanner.NoBenchBuilt".Translate(recipe.AllRecipeUsers.Select(u => u.label).ToCommaList(useAnd: false)), ColorLibrary.Gold));
        }

        // What the ideoligions, the requirement being checked for, and the genders make of the result
        var beforeOutfit = WithItems(outfit, outfit.items.ToList());
        var afterOutfit = WithItems(outfit, outfit.items.Where(i => !removedItems.Contains(i)).Append(addedItem).ToList());
        if (OutfitIdeology.Active)
        {
            var dislikedBefore = OutfitIdeology.Disliked(beforeOutfit);
            var dislikedAfter = OutfitIdeology.Disliked(afterOutfit);
            foreach (var line in dislikedAfter.Except(dislikedBefore))
            {
                Add(line, -1);
            }

            foreach (var line in dislikedBefore.Except(dislikedAfter))
            {
                Add("Ordo.OutfitPlanner.NoLonger".Translate(line), 1);
            }
        }

        if (!outfit.requirementFor.NullOrEmpty())
        {
            var missedBefore = OutfitRequirements.Missing(beforeOutfit).Count;
            var missedAfter = OutfitRequirements.Missing(afterOutfit).Count;
            var label = OutfitRequirements.Label(outfit.requirementFor);
            if (missedAfter > missedBefore)
            {
                Add("Ordo.OutfitPlanner.BreaksRequirement".Translate(label), -1);
            }
            else if (missedAfter < missedBefore)
            {
                Add((missedAfter == 0 ? "Ordo.OutfitPlanner.MeetsRequirement" : "Ordo.OutfitPlanner.NearerRequirement").Translate(label), 1);
            }
        }

        if (MixedGenders(afterOutfit.items) && !MixedGenders(beforeOutfit.items))
        {
            Add("Ordo.OutfitPlanner.MakesMixed".Translate(CatalogSorting.GenderLabel(thing) ?? ""), -1);
        }

        // For the tooltip: the change in damage stopped on each part the swap touches
        foreach (var group in touched)
        {
            var changes = OutfitProtection.Stats.Select((s, i) => (s, d: stopped[group][i])).Where(x => Mathf.Abs(x.d) >= 0.005f).ToList();
            if (changes.Count > 0)
            {
                c.perGroup.Add($"{group.LabelCap}: " + changes.Select(x => $"{CatalogSorting.ShortLabel(ArmorSort(x.s))} {(x.d > 0f ? "+" : "")}{x.d.ToStringPercent("F0")}"
                    .Colorize(x.d > 0f ? Better : ColorLibrary.RedReadable)).ToCommaList());
            }
        }

        return c;
    }

    private static CatalogSort ArmorSort(
        StatDef stat
    ) => stat == StatDefOf.ArmorRating_Sharp ? CatalogSort.Sharp : stat == StatDefOf.ArmorRating_Blunt ? CatalogSort.Blunt : CatalogSort.Heat;

    // The research a recipe still needs: its own, and its benches' when none of them is researched
    private static List<ResearchProjectDef> MissingResearch(
        RecipeDef recipe
    )
    {
        var projects = new List<ResearchProjectDef>();
        if (recipe.researchPrerequisite != null)
        {
            projects.Add(recipe.researchPrerequisite);
        }

        projects.AddRange(recipe.researchPrerequisites ?? new List<ResearchProjectDef>());
        var users = recipe.AllRecipeUsers.ToList();
        if (users.Count > 0 && !users.Any(u => u.researchPrerequisites.NullOrEmpty() || u.researchPrerequisites.All(r => r.IsFinished)))
        {
            projects.AddRange(users[0].researchPrerequisites);
        }

        return projects.Where(r => !r.IsFinished).Distinct().ToList();
    }

    // A catalog row's height while upgrading: the label, then a line for each difference
    private float CompareRowHeight(
        Outfit outfit,
        ThingDef thing
    ) => RowHeight + Compare(outfit, thing).lines.Count * CompareLineHeight + 2f;

    // The comparison, a difference to a line
    private static void DrawLines(
        Rect rect,
        List<(string text, Color color)> lines
    )
    {
        // Left-aligned under the label, whatever the row's right-hand text left the anchor at
        var anchor = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleLeft;
        var tint = GUI.color;
        for (var i = 0; i < lines.Count; i++)
        {
            var (text, color) = lines[i];
            GUI.color = color * tint;
            var line = new Rect(rect.x, rect.y + i * CompareLineHeight, rect.width, CompareLineHeight);
            Widgets.Label(line, text.Truncate(line.width));
        }

        GUI.color = tint;
        Text.Anchor = anchor;
    }

    // Above the catalog while upgrading: what for, a button to stop, and what everything is compared at
    private float DoReplacingBanner(
        Rect rect
    )
    {
        var row = rect.TopPartPixels(24f);
        Widgets.DrawBoxSolid(row, CellAdded);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(row.ContractedBy(4f, 0f), "Ordo.OutfitPlanner.Replacing".Translate(replacing.Thing.label).Truncate(row.width - 32f));
        Text.Anchor = TextAnchor.UpperLeft;
        TooltipHandler.TipRegion(row, "Ordo.OutfitPlanner.ReplacingTip".Translate(replacing.Thing.label));
        if (Widgets.ButtonImage(row.RightPartPixels(24f).ContractedBy(4f), Widgets.CheckboxOffTex))
        {
            replacing = null;
            catalogScroll = Vector2.zero;
            return row.height + 4f;
        }

        var at = new Rect(rect.x, row.yMax + 2f, rect.width, 24f);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.gray;
        var labelWidth = Text.CalcSize("Ordo.OutfitPlanner.CompareAt".Translate()).x + 6f;
        Widgets.Label(at.LeftPartPixels(labelWidth), "Ordo.OutfitPlanner.CompareAt".Translate());
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        var half = (at.width - labelWidth - 4f) / 2f;
        var qualityRect = new Rect(at.x + labelWidth, at.y, half, at.height);
        var stuffRect = new Rect(qualityRect.xMax + 4f, at.y, half, at.height);
        var own = "Ordo.OutfitPlanner.EachOwn".Translate();

        if (Widgets.ButtonText(qualityRect, compareQuality?.GetLabel().CapitalizeFirst() ?? "Ordo.OutfitPlanner.OwnQuality".Translate()))
        {
            var options = new List<FloatMenuOption> { new(own, () => compareQuality = null) };
            options.AddRange(QualityUtility.AllQualityCategories.Select(q => new FloatMenuOption(q.GetLabel().CapitalizeFirst(), () => compareQuality = q)));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        TooltipHandler.TipRegion(qualityRect, "Ordo.OutfitPlanner.CompareQualityTip".Translate());

        if (Widgets.ButtonText(stuffRect, (compareStuff?.LabelCap ?? "Ordo.OutfitPlanner.OwnStuff".Translate()).Truncate(stuffRect.width - 6f)))
        {
            Find.WindowStack.Add(new FloatMenu(StuffOptions(own)));
        }

        TooltipHandler.TipRegion(stuffRect, "Ordo.OutfitPlanner.CompareStuffTip".Translate());
        Text.Font = GameFont.Small;
        return at.yMax - rect.y + 4f;
    }

    // The materials to compare at: what the stock holds first, with how much, then the rest any craftable piece can use
    private List<FloatMenuOption> StuffOptions(
        string own
    )
    {
        var status = OutfitStatus.Now;
        var stuffs = ApparelCatalog.RecipesByThing.Keys
            .Where(t => t.MadeFromStuff)
            .SelectMany(t => GenStuff.AllowedStuffsFor(t))
            .Distinct()
            .Select(s => (stuff: s, stock: status.Stock(s)))
            .OrderByDescending(s => s.stock > 0)
            .ThenBy(s => s.stuff.label);
        var options = new List<FloatMenuOption> { new(own, () => compareStuff = null) };
        options.AddRange(stuffs.Select(s => new FloatMenuOption(
            s.stock > 0 ? $"{s.stuff.LabelCap} ({s.stock})" : s.stuff.LabelCap.ToString(),
            () => compareStuff = s.stuff,
            s.stuff)));
        return options;
    }
}
