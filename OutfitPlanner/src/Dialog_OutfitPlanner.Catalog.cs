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
public partial class Dialog_OutfitPlanner
{
    private const float SortButtonWidth = 110f;

    private static readonly List<OutfitItem> NoClashes = new();

    private readonly QuickSearchWidget search = new();
    private Vector2 catalogScroll;
    private BodyPartGroupDef filterGroup;
    private ApparelLayerDef filterLayer;

    private List<ThingDef> catalog;
    private (bool children, bool unresearched, CatalogSort sort) catalogKey;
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
        var key = (children, Settings.includeUnresearched, Settings.sort);
        if (catalog == null || key != catalogKey || Time.realtimeSinceStartup - catalogBuiltAt > 1f)
        {
            catalog = CatalogSorting.Sorted(ApparelCatalog.Craftable(children, Settings.includeUnresearched), Settings.sort);
            catalogKey = key;
            catalogBuiltAt = Time.realtimeSinceStartup;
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
            Find.WindowStack.Add(new FloatMenu(System.Enum.GetValues(typeof(CatalogSort)).Cast<CatalogSort>()
                .Select(s => new FloatMenuOption(CatalogSorting.Label(s), () => Settings.sort = s))
                .ToList()));
        }

        TooltipHandler.TipRegion(sortRect, "Ordo.OutfitPlanner.SortTip".Translate());
        y += 28f;

        var half = (rect.width - Gap) / 2f;
        Widgets.CheckboxLabeled(new Rect(rect.x, y, half, 24f), "Ordo.OutfitPlanner.Unresearched".Translate(), ref Settings.includeUnresearched);
        Widgets.CheckboxLabeled(new Rect(rect.x + half + Gap, y, half, 24f), "Ordo.OutfitPlanner.HideClashing".Translate(), ref Settings.hideClashing);
        y += 28f;

        if (filterGroup != null && filterLayer != null)
        {
            var filterRow = new Rect(rect.x, y, rect.width, 24f);
            Widgets.DrawBoxSolid(filterRow, CellFilled);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(filterRow.ContractedBy(4f, 0f), "Ordo.OutfitPlanner.Covering".Translate(filterGroup.LabelCap, filterLayer.label));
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

        var things = Catalog(outfit?.forChildren ?? false)
            .Where(t => search.filter.Matches(t.label))
            .Where(t => filterGroup == null || ApparelCatalog.Covers(t, filterGroup, filterLayer))
            .Where(t => !Settings.hideClashing || outfit == null || Contains(outfit, t) || Clashes(outfit, t).Count == 0)
            .ToList();

        var view = new Rect(0f, 0f, list.width - 16f, things.Count * RowHeight);
        Widgets.BeginScrollView(list.ContractedBy(2f), ref catalogScroll, view);
        for (var i = 0; i < things.Count; i++)
        {
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight);
            if (row.yMax < catalogScroll.y || row.y > catalogScroll.y + list.height)
            {
                continue;
            }

            DoCatalogRow(row, things[i], outfit);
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
        Outfit outfit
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

        GUI.color = clashing.Count > 0 || !researched ? ClashColor : Color.white;
        Widgets.DefIcon(row.LeftPartPixels(RowHeight).ContractedBy(2f), thing);
        var labelRect = new Rect(row.x + RowHeight + 4f, row.y, row.width - RowHeight - 4f, row.height);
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

        Widgets.Label(labelRect.ContractedBy(4f, 0f), right);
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
        if (picked)
        {
            outfit.items.RemoveAll(i => i.thingDef == thing.defName);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        else
        {
            outfit.items.RemoveAll(i => clashing.Contains(i));
            outfit.items.Add(OutfitItem.For(thing));
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }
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
