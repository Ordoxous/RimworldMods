using System;
using System.Collections.Generic;
using System.Linq;
using Ordo.NatureTab;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.ImproveTab;

// The Improve page: the colony's quality buildings, one row per kind and material, each opening to its pieces, with Simple
// Improve's marking for a piece, a kind, or everything listed. Only there with Simple Improve.
public sealed class ImprovePage : GroupedPage<FurnitureGroup, FurnitureItem>
{
    private const float QualitySlot = 28f;

    // A color for each quality, worst first, for the quality counts
    private static readonly Color[] QualityColors =
    {
        new(0.75f, 0.45f, 0.4f), new(0.65f, 0.65f, 0.65f), Color.white, new(0.45f, 0.9f, 0.45f),
        new(0.4f, 0.7f, 1f), new(0.8f, 0.5f, 1f), new(1f, 0.7f, 0.2f),
    };
    private static readonly Color MarkedColor = new(1f, 0.9f, 0.2f);

    // One page, which GameComponent_ImproveTab also saves the choices of. Made after the colors its columns use.
    public static readonly ImprovePage Instance = new();

    private FurnitureFilter filter;

    // Worst quality first, so what most needs improving is at the top
    private ImprovePage() => SortByDefault(2, descending: false);

    public override string LabelKey => "Ordo_ImproveTab_Page";
    protected override string NoneKey => "Ordo_ImproveTab_None";
    protected override string OpenTipKey => "Ordo_ImproveTab_OpenGroup";
    protected override string CloseTipKey => "Ordo_ImproveTab_CloseGroup";

    public void ResetChoices()
    {
        filter = new FurnitureFilter { includeArt = true };
        ResetSort();
        OpenAll(false);
    }

    public void ExposeChoices()
    {
        Scribe_Values.Look(ref filter.includeArt, "includeArt", true);
        Scribe_Values.Look(ref filter.onlyBelow, "onlyBelow");
        ExposeSort();
    }

    protected override object Key(FurnitureGroup group) => (group.def, group.stuff);

    protected override IEnumerable<FurnitureItem> Items(FurnitureGroup group) => group.items;

    protected override IComparable ItemOrder(FurnitureItem item) => item.thing.thingIDNumber;

    protected override string Label(FurnitureGroup group) => group.label;

    protected override List<FurnitureGroup> Build(
        Map map,
        Area area,
        int maxDistance) =>
        FurnitureSurvey.Build(map, filter);

    protected override void DrawHighlight(
        FurnitureGroup group,
        FurnitureItem item,
        Map map) =>
        ImproveHighlight.Draw(group, item, map);

    // By the kind, its material, or the room any piece is in
    protected override bool Matches(
        FurnitureGroup group,
        QuickSearchFilter search) =>
        search.Matches(group.label) || search.Matches(group.def.label)
        || group.stuff != null && search.Matches(group.stuff.label)
        || group.items.Any(i => i.room != null && search.Matches(i.room));

    public override bool DoToggles(
        ref float x,
        Rect bar,
        QuickSearchFilter search)
    {
        bool changed = Toggle(ref x, bar, "Ordo_ImproveTab_IncludeArt", ref filter.includeArt);
        BelowButton(ref x, bar);

        // Improve and Cancel for everything the search shows
        List<FurnitureGroup> shown = search.Active ? rows.Where(g => Matches(g, search)).ToList() : rows;
        var improveAll = new Rect(x, bar.y, 120f, bar.height);
        x += improveAll.width + 6f;
        TooltipHandler.TipRegion(improveAll, "Ordo_ImproveTab_ImproveAllTip".Translate());
        if (Widgets.ButtonText(improveAll, "Ordo_ImproveTab_ImproveAll".Translate()))
            ShowTargets(shown, "Ordo_ImproveTab_Everything".Translate());

        var cancelAll = new Rect(x, bar.y, 90f, bar.height);
        x += cancelAll.width + 12f;
        TooltipHandler.TipRegion(cancelAll, "Ordo_ImproveTab_CancelAllTip".Translate());
        if (Widgets.ButtonText(cancelAll, "Ordo_ImproveTab_CancelAll".Translate()))
            Cancel(shown.SelectMany(g => g.items));

        var openAll = new Rect(x, bar.y, 28f, bar.height);
        var closeAll = new Rect(openAll.xMax + 2f, bar.y, 28f, bar.height);
        x = closeAll.xMax + 12f;
        if (Widgets.ButtonImage(openAll.ContractedBy(4f), TexButton.Reveal))
            OpenAll(true);
        TooltipHandler.TipRegion(openAll, "Ordo_ImproveTab_OpenAll".Translate());
        if (Widgets.ButtonImage(closeAll.ContractedBy(4f), TexButton.Collapse))
            OpenAll(false);
        TooltipHandler.TipRegion(closeAll, "Ordo_ImproveTab_CloseAll".Translate());

        return changed;
    }

    // Hides kinds whose every piece is already at least the chosen quality
    private void BelowButton(
        ref float x,
        Rect bar)
    {
        var rect = new Rect(x, bar.y, 170f, bar.height);
        x += rect.width + 12f;
        string current = filter.onlyBelow.HasValue
            ? "Ordo_ImproveTab_Below".Translate(filter.onlyBelow.Value.GetLabel()).ToString()
            : "Ordo_ImproveTab_AnyQuality".Translate().ToString();
        TooltipHandler.TipRegion(rect, "Ordo_ImproveTab_BelowTip".Translate());
        if (!Widgets.ButtonText(rect, current.Truncate(rect.width - 10f)))
            return;
        var options = new List<FloatMenuOption>
        {
            new("Ordo_ImproveTab_AnyQuality".Translate(), () => SetBelow(null)),
        };
        foreach (QualityCategory quality in FurnitureSurvey.Qualities.Skip(1))
            options.Add(new FloatMenuOption("Ordo_ImproveTab_Below".Translate(quality.GetLabel()), () => SetBelow(quality)));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private void SetBelow(QualityCategory? quality)
    {
        filter.onlyBelow = quality;
        MainTabWindow_Nature.SurveyNow();
    }

    protected override List<Column<FurnitureGroup>> MakeColumns() => new()
    {
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Kind", width = 230f, headerIndent = IconSize + 8f, leftAligned = true,
            sortText = g => g.label,
            draw = (rect, g) => IconCell(rect,
                r => Widgets.ThingIcon(r, g.def, g.stuff), g.label,
                g.label + "\n\n" + g.def.description + "\n\n" + "Ordo_ImproveTab_JumpTip".Translate(),
                () => JumpToNext(g)),
            drawItem = (rect, i) => IconCell(rect,
                r => Widgets.ThingIcon(r, i.thing), i.thing.LabelNoParenthesisCap,
                i.thing.LabelCap + "\n\n" + "Ordo_ImproveTab_SelectTip".Translate(),
                () => CameraJumper.TryJumpAndSelect(i.thing)),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Count", tipKey = "Ordo_ImproveTab_CountTip", width = 54f, descendingFirst = true,
            sortValue = g => g.Count,
            draw = (rect, g) => NumberCell(rect, g.Count.ToString(), Color.white),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Quality", tipKey = "Ordo_ImproveTab_QualityTip",
            width = QualitySlot * FurnitureSurvey.Qualities.Length,
            // Worst first, then fewest of the worst, so the kinds most in need of improving come first
            sortValue = g => (int)g.Lowest * 10000 - g.CountOf(g.Lowest),
            itemSortValue = i => (int)i.quality,
            draw = DrawQualities,
            drawUnderHeader = rect =>
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                for (int slot = 0; slot < FurnitureSurvey.Qualities.Length; slot++)
                {
                    GUI.color = QualityColors[slot];
                    Widgets.Label(new Rect(rect.x + slot * QualitySlot, rect.y, QualitySlot, rect.height),
                        ("Ordo_ImproveTab_QualityShort_" + FurnitureSurvey.Qualities[slot]).Translate());
                }
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
            },
            drawItem = (rect, i) =>
            {
                int slot = Array.IndexOf(FurnitureSurvey.Qualities, i.quality);
                NumberCell(rect, i.quality.GetLabel().CapitalizeFirst(),
                    QualityColors[slot]);
            },
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Room", tipKey = "Ordo_ImproveTab_RoomTip", width = 110f, leftAligned = true,
            draw = (rect, g) =>
            {
                // The room's name when they're all in one, else how many rooms
                List<FurnitureItem> indoors = g.items.Where(i => i.room != null).ToList();
                int rooms = indoors.Select(i => i.thing.GetRoom()).Distinct().Count();
                if (rooms == 1)
                    NumberCell(rect,
                        indoors[0].room.CapitalizeFirst().Truncate(rect.width), Color.gray);
                else if (rooms > 1)
                    NumberCell(rect,
                        "Ordo_ImproveTab_Rooms".Translate(rooms), Color.gray);
            },
            drawItem = (rect, i) => NumberCell(rect,
                (i.room ?? "Ordo_ImproveTab_Outdoors".Translate().ToString()).CapitalizeFirst().Truncate(rect.width),
                i.room == null ? Color.gray : Color.white),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Beauty", tipKey = "Ordo_ImproveTab_BeautyTip", width = 64f, descendingFirst = true,
            sortValue = g => g.Beauty,
            itemSortValue = i => i.beauty,
            draw = (rect, g) => NumberCell(rect, g.Beauty.ToString("0.#"), Color.white),
            drawItem = (rect, i) => NumberCell(rect, i.beauty.ToString("0.#"), Color.white),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Value", tipKey = "Ordo_ImproveTab_ValueTip", width = 76f, descendingFirst = true,
            sortValue = g => g.Value,
            itemSortValue = i => i.value,
            draw = (rect, g) => NumberCell(rect, g.Value.ToStringMoney(), Color.white),
            drawItem = (rect, i) => NumberCell(rect, i.value.ToStringMoney(), Color.white),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            labelKey = "Ordo_ImproveTab_Marked", tipKey = "Ordo_ImproveTab_MarkedTip", width = 96f, descendingFirst = true,
            sortValue = g => g.Marked,
            draw = (rect, g) =>
            {
                if (!g.canImprove)
                    return;
                int marked = g.Marked;
                CountCell(rect, marked, MarkedColor);
                if (marked > 0)
                    TooltipHandler.TipRegion(rect, MarkedTip(g));
            },
            drawItem = (rect, i) =>
            {
                if (i.marked)
                    NumberCell(rect, TargetText(i.target), MarkedColor);
            },
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            width = 100f,
            draw = (rect, g) =>
            {
                if (!g.canImprove)
                {
                    ViewOnlyCell(rect, g);
                    return;
                }
                ButtonCell(rect, g.Improvable(null) > 0 || FurnitureSurvey.Qualities.Any(q => g.Improvable(q) > 0),
                    "Ordo_ImproveTab_Improve", "Ordo_ImproveTab_ImproveTip".Translate(g.label), () => ShowTargets(new[] { g }, g.label));
            },
            drawItem = (rect, i) => ButtonCell(rect, i.canImprove && i.quality != QualityCategory.Legendary,
                "Ordo_ImproveTab_Improve", "Ordo_ImproveTab_ImproveOneTip".Translate(i.thing.Label), () => ShowTargets(i)),
        },
        new GroupedColumn<FurnitureGroup, FurnitureItem>
        {
            width = 70f,
            draw = (rect, g) => ButtonCell(rect, g.Marked > 0, "Ordo_ImproveTab_Cancel",
                "Ordo_ImproveTab_CancelTip".Translate(g.label), () => Cancel(g.items)),
            drawItem = (rect, i) => ButtonCell(rect, i.marked, "Ordo_ImproveTab_Cancel",
                "Ordo_ImproveTab_CancelOneTip".Translate(i.thing.Label), () => Cancel(new[] { i })),
        },
    };

    // A slot for each quality, worst first: how many of the kind have it, blank for none
    private static void DrawQualities(
        Rect rect,
        FurnitureGroup group)
    {
        var tip = new List<string>();
        for (int i = 0; i < FurnitureSurvey.Qualities.Length; i++)
        {
            QualityCategory quality = FurnitureSurvey.Qualities[i];
            int count = group.CountOf(quality);
            if (count == 0)
                continue;
            NumberCell(
                new Rect(rect.x + i * QualitySlot, rect.y, QualitySlot, rect.height), count.ToString(), QualityColors[i]);
            tip.Add($"{quality.GetLabel().CapitalizeFirst()}: {count}");
        }
        TooltipHandler.TipRegion(rect, string.Join("\n", tip));
    }

    private static void ViewOnlyCell(
        Rect rect,
        FurnitureGroup group)
    {
        NumberCell(rect, "Ordo_ImproveTab_ViewOnly".Translate(), Color.gray,
            (group.isArt ? "Ordo_ImproveTab_ArtTip" : "Ordo_ImproveTab_NotBuiltTip").Translate(group.label));
    }

    private static string TargetText(QualityCategory? target) =>
        target.HasValue
            ? "Ordo_ImproveTab_To".Translate(target.Value.GetLabel()).ToString()
            : "SimpleImprove_TargetAny".Translate().ToString();

    // How many are marked for each target: "Excellent: 3, Any improvement: 1"
    private static string MarkedTip(FurnitureGroup group) =>
        string.Join("\n", group.items.Where(i => i.marked).GroupBy(i => i.target).OrderBy(t => t.Key.HasValue ? (int)t.Key.Value : -1)
            .Select(t => $"{TargetText(t.Key).CapitalizeFirst()}: {t.Count()}"));

    // The targets Simple Improve offers, each with how many pieces it would mark: any improvement, then each quality some
    // listed piece is below
    private static void ShowTargets(
        IEnumerable<FurnitureGroup> groups,
        string what)
    {
        List<FurnitureItem> items = groups.Where(g => g.canImprove).SelectMany(g => g.items).ToList();
        var options = new List<FloatMenuOption>();
        AddTarget(options, items, null, what);
        foreach (QualityCategory quality in FurnitureSurvey.Qualities.Skip(1))
            AddTarget(options, items, quality, what);
        if (options.Count == 0)
            options.Add(new FloatMenuOption("Ordo_ImproveTab_NothingToImprove".Translate(), null));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private static void ShowTargets(FurnitureItem item) => ShowTargets(new[] { new FurnitureGroup
    {
        def = item.thing.def, stuff = item.thing.Stuff, canImprove = item.canImprove, items = { item },
    } }, item.thing.Label);

    private static void AddTarget(
        List<FloatMenuOption> options,
        List<FurnitureItem> items,
        QualityCategory? target,
        string what)
    {
        List<FurnitureItem> taken = items.Where(i => i.quality != QualityCategory.Legendary
            && (!target.HasValue || i.quality < target.Value) && !(i.marked && i.target == target)).ToList();
        if (taken.Count == 0)
            return;
        string label = (target.HasValue ? target.Value.GetLabel().CapitalizeFirst() : "SimpleImprove_TargetAny".Translate().ToString())
            + $" ({taken.Count})";
        options.Add(new FloatMenuOption(label, () => Mark(taken, target, what)));
    }

    private static void Mark(
        List<FurnitureItem> items,
        QualityCategory? target,
        string what)
    {
        Map map = items.FirstOrDefault()?.thing.Map;
        int count = SimpleImproveAdapter.Mark(items.Select(i => i.thing), target);
        if (count == 0)
            return;
        SimpleImproveAdapter.WarnAbout(target, map);
        SoundDefOf.Designate_PlanAdd.PlayOneShotOnCamera();
        Messages.Message("Ordo_ImproveTab_MarkedMessage".Translate(count, what, TargetText(target)), MessageTypeDefOf.SilentInput,
            historical: false);
        MainTabWindow_Nature.SurveyNow();
    }

    private static void Cancel(IEnumerable<FurnitureItem> items)
    {
        if (SimpleImproveAdapter.Cancel(items.Select(i => i.thing)) == 0)
            return;
        SoundDefOf.Designate_Cancel.PlayOneShotOnCamera();
        MainTabWindow_Nature.SurveyNow();
    }

    // Each click jumps to the kind's next piece, worst first
    private void JumpToNext(FurnitureGroup group) =>
        JumpToNext(Key(group), group.items.Where(i => i.thing.Spawned).OrderBy(i => i.quality).ThenBy(i => i.thing.thingIDNumber)
            .Select(i => i.thing).ToList());
}
