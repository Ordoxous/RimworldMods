using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.OutfitPlanner;

// The middle column: every apparel the colony can make, searchable, sortable by a stat, filterable by a grid cell, with
// what clashes with the outfit dimmed
public partial class MainTabWindow_OutfitPlanner
{
    private const float SortButtonWidth = 110f;

    private static readonly List<OutfitItem> NoClashes = new();

    private readonly QuickSearchWidget search = new();
    private Vector2 catalogScroll;
    private BodyPartGroupDef filterGroup;
    private ApparelLayerDef filterLayer;

    private List<ThingDef> catalog;
    private (bool children, bool unresearched, CatalogSort sort, string stat) catalogKey;

    // Labels more than one listed piece has (mods add their own "cap"), whose rows say which mod each is from
    private HashSet<string> duplicateLabels = new();
    private float catalogBuiltAt = -1f;

    private (List<ApparelLayerDef> layers, List<BodyPartGroupDef> groups) axes;
    private List<ThingDef> axesFor;
    private readonly Dictionary<ThingDef, List<OutfitItem>> clashes = new();
    private List<ThingDef> clashesFor;
    private string clashesKey;

    private List<ThingDef> Catalog(
        bool children
    )
    {
        // Rebuilt each second at most, so research finishing while the window's open shows up
        var key = (children, Settings.includeUnresearched, Settings.sort, Settings.sortStat);
        if (catalog == null || key != catalogKey || Time.realtimeSinceStartup - catalogBuiltAt > 1f)
        {
            catalog = CatalogSorting.Sorted(ApparelCatalog.Craftable(children, Settings.includeUnresearched), Settings.sort);
            catalogKey = key;
            catalogBuiltAt = Time.realtimeSinceStartup;
            duplicateLabels = catalog.GroupBy(t => t.label).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        }

        return catalog;
    }

    // The grid's columns and rows, from the catalog, rebuilt with it
    private (List<ApparelLayerDef> layers, List<BodyPartGroupDef> groups) Axes(
        bool children
    )
    {
        var listed = Catalog(children);
        if (axesFor != listed)
        {
            axes = (ApparelCatalog.Layers(listed), ApparelCatalog.Groups(listed));
            axesFor = listed;
        }

        return axes;
    }

    // What each listed piece clashes with in the outfit, rebuilt when the catalog or the outfit's items change
    private List<OutfitItem> Clashes(
        Outfit outfit,
        ThingDef thing
    )
    {
        var listed = Catalog(outfit.forChildren);
        var key = outfit.name + outfit.forChildren + string.Join(",", outfit.items.Select(i => i.thingDef));
        if (clashesFor != listed || clashesKey != key)
        {
            clashes.Clear();
            foreach (var t in listed)
            {
                var with = ApparelCatalog.ClashesWith(outfit, t);
                if (with.Count > 0)
                {
                    clashes[t] = with;
                }
            }

            clashesFor = listed;
            clashesKey = key;
        }

        return clashes.TryGetValue(thing, out var found) ? found : NoClashes;
    }

    private void DoCatalog(
        Rect rect
    )
    {
        var outfit = Selected;
        var y = rect.y;
        search.OnGUI(new Rect(rect.x, y, rect.width - SortButtonWidth - 4f, 24f));
        var sortRect = new Rect(rect.xMax - SortButtonWidth, y, SortButtonWidth, 24f);
        if (Widgets.ButtonText(sortRect, CatalogSorting.Label(Settings.sort)))
        {
            var options = System.Enum.GetValues(typeof(CatalogSort)).Cast<CatalogSort>()
                .Where(s => s != CatalogSort.Offset)
                .Select(s => new FloatMenuOption(CatalogSorting.Label(s), () => Settings.sort = s))
                .ToList();

            // Then each stat some piece changes for its wearer, such as move speed or a mod's shooting accuracy
            options.AddRange(CatalogSorting.OffsetStats().Select(stat => new FloatMenuOption("Ordo.OutfitPlanner.Sort.Offset".Translate(stat.LabelCap), () =>
            {
                Settings.sort = CatalogSort.Offset;
                Settings.sortStat = stat.defName;
            })));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        TooltipHandler.TipRegion(sortRect, "Ordo.OutfitPlanner.SortTip".Translate());
        y += 28f;

        var replaced = Replacing(outfit);
        var half = (rect.width - Gap) / 2f;
        Widgets.CheckboxLabeled(new Rect(rect.x, y, half, 24f), "Ordo.OutfitPlanner.Unresearched".Translate(), ref Settings.includeUnresearched);

        // While upgrading, what clashes is the point, so the second toggle keeps to pieces that replace only the item
        var secondRect = new Rect(rect.x + half + Gap, y, half, 24f);
        if (replaced == null)
        {
            Widgets.CheckboxLabeled(secondRect, "Ordo.OutfitPlanner.HideClashing".Translate(), ref Settings.hideClashing);
        }
        else
        {
            Widgets.CheckboxLabeled(secondRect, "Ordo.OutfitPlanner.ReplaceOnlyThis".Translate(), ref Settings.replaceOnlyThis);
            TooltipHandler.TipRegion(secondRect, "Ordo.OutfitPlanner.ReplaceOnlyThisTip".Translate(replaced.Thing.label));
        }

        y += 28f;

        if (replaced != null)
        {
            y += DoReplacingBanner(new Rect(rect.x, y, rect.width, 50f));
        }

        if (filterGroup != null || filterLayer != null)
        {
            var filterRow = new Rect(rect.x, y, rect.width, 24f);
            Widgets.DrawBoxSolid(filterRow, CellFilled);
            Text.Anchor = TextAnchor.MiddleLeft;
            var filterText = filterLayer == null ? "Ordo.OutfitPlanner.CoveringGroup".Translate(filterGroup.LabelCap)
                : filterGroup == null ? "Ordo.OutfitPlanner.OnLayer".Translate(filterLayer.LabelCap)
                : "Ordo.OutfitPlanner.Covering".Translate(filterGroup.LabelCap, filterLayer.label);
            Widgets.Label(filterRow.ContractedBy(4f, 0f), filterText);
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonImage(filterRow.RightPartPixels(24f).ContractedBy(4f), Widgets.CheckboxOffTex))
            {
                filterGroup = null;
                filterLayer = null;
            }

            y += 28f;
        }

        var list = new Rect(rect.x, y, rect.width, rect.yMax - y);
        Widgets.DrawMenuSection(list);

        var listed = Catalog(outfit?.forChildren ?? false)
            .Where(t => search.filter.Matches(t.label))
            .Where(t => ApparelCatalog.Covers(t, filterGroup, filterLayer))
            .ToList();

        // While upgrading: what can't be worn with the item, then (after a heading, a null) what covers the same parts on
        // another layer, each ranked by the change in the sort's stat, best first
        List<ThingDef> things;
        if (replaced == null)
        {
            things = listed.Where(t => !Settings.hideClashing || outfit == null || Contains(outfit, t) || Clashes(outfit, t).Count == 0).ToList();
        }
        else
        {
            List<ThingDef> Ranked(
                IEnumerable<ThingDef> candidates
            ) => Settings.sort == CatalogSort.Name
                ? candidates.ToList()
                : candidates.OrderByDescending(t => Compare(outfit, t).score).ThenBy(t => t.label).ToList();

            // With "only this item", nothing that'd take out another of the outfit's items too
            bool Allowed(
                ThingDef t
            ) => !Settings.replaceOnlyThis || Removed(outfit, t).TrueForAll(i => i == replaced);

            things = Ranked(listed.Where(t => t != replaced.Thing && ApparelCatalog.Clash(t, replaced.Thing) && Allowed(t)));
            var others = Ranked(listed.Where(t => !Contains(outfit, t) && SameParts(t, replaced.Thing) && Allowed(t)));
            if (others.Count > 0)
            {
                things.Add(null);
                things.AddRange(others);
            }
        }

        // While upgrading, each row is as tall as its comparison, a difference to a line
        var heights = things.Select(t => t == null ? 24f : replaced == null ? RowHeight : CompareRowHeight(outfit, t)).ToList();
        var overList = Mouse.IsOver(list);
        var view = new Rect(0f, 0f, list.width - 16f, heights.Sum());
        Widgets.BeginScrollView(list.ContractedBy(2f), ref catalogScroll, view);
        var y0 = 0f;
        for (var i = 0; i < things.Count; i++)
        {
            var row = new Rect(0f, y0, view.width, heights[i]);
            y0 += heights[i];
            if (row.yMax < catalogScroll.y || row.y > catalogScroll.y + list.height)
            {
                continue;
            }

            if (things[i] == null)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.LowerLeft;
                GUI.color = Color.gray;
                Widgets.Label(row.ContractedBy(4f, 2f), "Ordo.OutfitPlanner.OtherLayers".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
                Widgets.DrawLineHorizontal(row.x, row.yMax - 1f, row.width);
                TooltipHandler.TipRegion(row, "Ordo.OutfitPlanner.OtherLayersTip".Translate(replaced.Thing.label));
                continue;
            }

            if (overList && Mouse.IsOver(row))
            {
                hovered = things[i];
            }

            DoCatalogRow(row, things[i], outfit, replaced);
        }

        Widgets.EndScrollView();
    }

    private static bool Contains(
        Outfit outfit,
        ThingDef thing
    ) => outfit.items.Any(i => i.thingDef == thing.defName);

    private void DoCatalogRow(
        Rect row,
        ThingDef thing,
        Outfit outfit,
        OutfitItem replaced
    )
    {
        var picked = outfit != null && Contains(outfit, thing);
        var clashing = outfit == null || picked ? NoClashes : Clashes(outfit, thing);
        var researched = ApparelCatalog.Researched(thing);

        if (picked)
        {
            Widgets.DrawHighlightSelected(row);
        }
        else
        {
            Widgets.DrawHighlightIfMouseover(row);
        }

        // Tall rows while upgrading, so a faint line between them
        if (replaced != null)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.15f);
            Widgets.DrawLineHorizontal(row.x, row.yMax - 1f, row.width);
            GUI.color = Color.white;
        }

        // Dimmed when it'd replace something, except while upgrading, when everything listed would
        GUI.color = clashing.Count > 0 && replaced == null || !researched ? ClashColor : Color.white;
        var top = row.TopPartPixels(RowHeight);
        Widgets.DefIcon(top.LeftPartPixels(RowHeight).ContractedBy(2f), thing);
        var labelRect = new Rect(row.x + RowHeight + 4f, row.y, row.width - RowHeight - 4f, RowHeight);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, thing.LabelCap);

        // On the right, small: the sort's value, or the layers, and who can wear it when it's one gender only
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color *= Color.gray;
        var right = Settings.sort == CatalogSort.Name ? ApparelCatalog.LayersLabel(thing) : CatalogSorting.ValueText(thing, Settings.sort);
        if (CatalogSorting.GenderLabel(thing) is { } gender)
        {
            right = $"{gender} · {right}";
        }

        if (duplicateLabels.Contains(thing.label) && thing.modContentPack != null)
        {
            right = $"{thing.modContentPack.Name.Truncate(110f)} · {right}";
        }

        Widgets.Label(labelRect.ContractedBy(4f, 0f), right);
        if (replaced != null)
        {
            DrawLines(new Rect(labelRect.x, row.y + RowHeight - 4f, labelRect.width - 4f, row.height - RowHeight), Compare(outfit, thing).lines);
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;

        // Built only while hovered: the stats behind it are too slow to work out for every row every frame
        TooltipHandler.TipRegion(row, new TipSignal(() =>
        {
            var tip = new StringBuilder(ThingTip(thing, null, QualityCategory.Normal));
            if (!researched)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.NotResearched".Translate().Colorize(ColorLibrary.RedReadable));
            }

            if (picked)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.ClickToRemove".Translate());
            }
            else if (replaced != null)
            {
                var comparison = Compare(outfit, thing);
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.ComparedWith".Translate(Removed(outfit, thing).Select(Valued)
                        .Select(i => $"{i.Thing.label} ({i.StatStuff?.label ?? "-"}, {i.minQuality.GetLabel()})").ToCommaList()))
                    .Append("\n").Append(string.Join("\n", comparison.lines.Select(p => "  " + p.text.Colorize(p.color))));
                if (comparison.perGroup.Count > 0)
                {
                    tip.Append("\n\n").Append("Ordo.OutfitPlanner.PerPart".Translate()).Append("\n")
                        .Append(string.Join("\n", comparison.perGroup.Select(l => "  " + l)));
                }

                tip.Append("\n\n").Append("Ordo.OutfitPlanner.ClickToSwap".Translate(replaced.Thing.label));
            }
            else if (clashing.Count > 0)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.Replaces".Translate(clashing.Select(c => c.Thing.label).ToCommaList()).Colorize(ColorLibrary.Gold));
            }

            return tip.ToString();
        }, thing.shortHash ^ 0x0F1A));

        if (!Widgets.ButtonInvisible(row))
        {
            return;
        }

        if (outfit == null)
        {
            Add(outfit = new Outfit { name = Settings.UniqueName("Ordo.OutfitPlanner.DefaultName".Translate()) });
        }

        RememberForUndo(outfit);
        Pick(outfit, thing);
        (picked ? SoundDefOf.Tick_Low : SoundDefOf.Tick_High).PlayOneShotOnCamera();
    }

    // What a piece covers and protects, and who can wear it, for tooltips
    private static string ThingTip(
        ThingDef thing,
        ThingDef stuff,
        QualityCategory quality
    )
    {
        stuff ??= thing.MadeFromStuff ? GenStuff.DefaultStuffFor(thing) : null;
        var sb = new StringBuilder();
        sb.AppendLine(thing.LabelCap.Colorize(ColoredText.TipSectionTitleColor));
        sb.AppendLine("Ordo.OutfitPlanner.Layers".Translate(ApparelCatalog.LayersLabel(thing)));
        sb.AppendLine("Ordo.OutfitPlanner.Covers".Translate(thing.apparel.GetCoveredOuterPartsString(ApparelCatalog.Body)));
        if (thing.modContentPack != null)
        {
            sb.AppendLine("Ordo.OutfitPlanner.FromMod".Translate(thing.modContentPack.Name).Colorize(Color.gray));
        }

        if (CatalogSorting.GenderLabel(thing) is { } gender)
        {
            sb.AppendLine("Ordo.OutfitPlanner.OnlyFor".Translate(gender).Colorize(ColorLibrary.Gold));
        }

        sb.AppendLine(stuff != null
            ? "Ordo.OutfitPlanner.StatsForStuff".Translate(stuff.label, quality.GetLabel())
            : "Ordo.OutfitPlanner.StatsFor".Translate(quality.GetLabel()));

        foreach (var stat in new[] { StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat, StatDefOf.Insulation_Cold, StatDefOf.Insulation_Heat })
        {
            var value = stat.Worker.GetValue(StatRequest.For(thing, stuff, quality));
            if (value != 0f)
            {
                sb.AppendLine($"  {stat.LabelCap}: {stat.ValueToString(value)}");
            }
        }

        foreach (var offset in thing.equippedStatOffsets ?? new List<StatModifier>())
        {
            sb.AppendLine($"  {offset.stat.LabelCap}: {offset.stat.ValueToString(offset.value, ToStringNumberSense.Offset)}");
        }

        return sb.ToString().TrimEndNewlines();
    }
}
