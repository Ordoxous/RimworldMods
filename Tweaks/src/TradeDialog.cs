using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.Tweaks;

/// <summary>
/// Additions to the trade dialog's list (<see cref="Dialog_Trade"/>):
/// <list type="bullet">
/// <item>A "Filters" button beside Cancel (<c>TradeListFilters</c>), with: only rows with changes; only the colony's or
/// only the trader's items; hiding what the trader won't trade; and grouping variants, which folds the rows of one item
/// (differing in quality, hit points or material) under a header with arrows for the whole group. Filters apply when
/// the list is rebuilt (opening, searching, sorting, Reset, changing a filter), so a row set back to 0 under "only
/// changes" stays put until then. The choices last the session, except "only changes", which each trade starts
/// without.</item>
/// <item>A tint on rows with a count set (<c>TradeHighlightChanges</c>): green for selling, blue for buying.</item>
/// <item>The value sold and bought, in the silver row's empty price columns (<c>TradeTotals</c>), with the item counts and
/// mass in their tooltips.</item>
/// </list>
/// Dragging across arrows is <see cref="TradeDrag"/>, and the extra sorters are <see cref="TradeSorters"/>.
/// </summary>
[StaticConstructorOnStartup]
public static class TradeDialog
{
    public enum SideFilter
    {
        All,
        Colony,
        Trader
    }

    // The filter choices, for the session
    public static bool ChangesOnly;
    public static SideFilter Side;
    public static bool HideWontTrade;
    public static bool GroupVariants;

    // Expanded groups, by item, for the session
    private static readonly HashSet<ThingDef> Expanded = [];

    /// <summary>One line of the grouped list: an ungrouped row, a group's header, or a row in an expanded group.</summary>
    public readonly struct Entry(Tradeable row, TradeGroup group)
    {
        public readonly Tradeable Row = row;
        public readonly TradeGroup Group = group;
        public bool IsHeader => Row == null;
        public bool InGroup => Row != null && Group != null;
    }

    /// <summary>The rows of one item, each a different quality, hit points or material.</summary>
    public sealed class TradeGroup(ThingDef def, List<Tradeable> members)
    {
        public readonly ThingDef Def = def;
        public readonly List<Tradeable> Members = members;
    }

    // The grouped list for the open dialog, or null to draw the dialog's own list
    public static List<Entry> Entries;
    private static Dialog_Trade _entriesFor;

    private const float RowHeight = 30f;
    private const float GroupIndent = 20f;

    private static readonly Color SellTint = new(0.3f, 0.85f, 0.3f, 0.12f);
    private static readonly Color BuyTint = new(0.3f, 0.6f, 1f, 0.14f);
    private static readonly Color MixedTint = new(1f, 1f, 1f, 0.07f);
    private static readonly Color TotalsColor = new(0.8f, 0.8f, 0.8f);
    private static readonly Color ActiveFiltersColor = new(1f, 0.85f, 0.4f);

    static TradeDialog()
    {
        var harmony = new Harmony(typeof(TradeDialog).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.CacheTradeables)),
            "Dialog_Trade.CacheTradeables",
            "the trade dialog's filters and groups don't apply",
            postfix: new HarmonyMethod(Postfix_CacheTradeables)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.FillMainRect)),
            "Dialog_Trade.FillMainRect",
            "the trade dialog's groups aren't drawn and its list doesn't scroll while dragging",
            prefix: new HarmonyMethod(Prefix_FillMainRect)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.DoWindowContents)),
            "Dialog_Trade.DoWindowContents",
            "the trade dialog has no Filters button",
            prefix: new HarmonyMethod(Prefix_DoWindowContents),
            postfix: new HarmonyMethod(Postfix_DoWindowContents)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.PostOpen)),
            "Dialog_Trade.PostOpen",
            "\"only changes\" stays on from the last trade",
            prefix: new HarmonyMethod(Prefix_PostOpen)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TradeUI), nameof(TradeUI.DrawTradeableRow)),
            "TradeUI.DrawTradeableRow",
            "changed trade rows aren't tinted and the silver row shows no totals",
            prefix: new HarmonyMethod(Prefix_DrawTradeableRow),
            postfix: new HarmonyMethod(Postfix_DrawTradeableRow)
        );
    }

    // --- Filters and groups ---

    public static void Prefix_PostOpen() => ChangesOnly = false;

    public static void Postfix_CacheTradeables(Dialog_Trade __instance)
    {
        Entries = null;
        _entriesFor = null;
        if (!TweaksSettings.TradeListFilters || __instance.cachedTradeables == null)
            return;

        if (ChangesOnly || Side != SideFilter.All || HideWontTrade)
            __instance.cachedTradeables.RemoveAll(tradeable => !PassesFilters(tradeable));

        if (GroupVariants)
            RebuildEntries(__instance);
    }

    public static bool PassesFilters(Tradeable tradeable)
    {
        if (ChangesOnly && tradeable.CountToTransfer == 0)
            return false;
        if (HideWontTrade && !tradeable.TraderWillTrade)
            return false;
        return Side switch
        {
            SideFilter.Colony => tradeable.CountHeldBy(Transactor.Colony) > 0,
            SideFilter.Trader => tradeable.CountHeldBy(Transactor.Trader) > 0,
            _ => true
        };
    }

    private static void RebuildEntries(Dialog_Trade dialog)
    {
        Entries = BuildEntries(dialog.cachedTradeables);
        _entriesFor = dialog;
    }

    /// <summary>
    /// The list with the rows of one item folded under a header, where there are two or more of them. A header takes the
    /// place of its first row, and its rows follow it in their sorted order while it's expanded. Pawns, the currency and
    /// rows the trader won't trade (kept apart from those it will) aren't grouped with others.
    /// </summary>
    public static List<Entry> BuildEntries(List<Tradeable> tradeables)
    {
        var groups = new Dictionary<(ThingDef, bool), TradeGroup>();
        foreach (var tradeable in tradeables)
        {
            if (!Groupable(tradeable))
                continue;
            var key = (tradeable.ThingDef, tradeable.TraderWillTrade);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = new TradeGroup(tradeable.ThingDef, []);
            group.Members.Add(tradeable);
        }

        var entries = new List<Entry>(tradeables.Count);
        var placed = new HashSet<TradeGroup>();
        foreach (var tradeable in tradeables)
        {
            if (!Groupable(tradeable) || groups[(tradeable.ThingDef, tradeable.TraderWillTrade)] is not { Members.Count: > 1 } group)
            {
                entries.Add(new Entry(tradeable, null));
                continue;
            }

            if (!placed.Add(group))
                continue;
            entries.Add(new Entry(null, group));
            if (Expanded.Contains(group.Def))
                entries.AddRange(group.Members.Select(member => new Entry(member, group)));
        }

        return entries;
    }

    private static bool Groupable(Tradeable tradeable) =>
        tradeable.IsThing && !tradeable.IsCurrency && tradeable.ThingDef != null && tradeable.AnyThing is not Pawn;

    /// <summary>Whether a group is open. The open groups are shared by the trade and transfer dialogs, for the session.</summary>
    public static bool IsExpanded(ThingDef def) => Expanded.Contains(def);

    public static void SetExpanded(ThingDef def, bool expanded)
    {
        if (expanded)
            Expanded.Add(def);
        else
            Expanded.Remove(def);
    }

    // --- The list ---

    public static bool Prefix_FillMainRect(Dialog_Trade __instance, Rect mainRect)
    {
        var grouped = Entries != null && _entriesFor == __instance && TweaksSettings.TradeListFilters;
        var rows = grouped ? Entries.Count : __instance.cachedTradeables.Count;
        if (TradeDrag.Dragging)
            ScrollWhileDragging(ref __instance.scrollPosition, mainRect, 6f + rows * RowHeight);

        if (!grouped)
            return true;

        DrawEntries(__instance, mainRect);
        return false;
    }

    // While an arrow is dragged, holding the mouse near or past the top or bottom of the list scrolls it, faster the
    // further out it is, so a drag can run on past the rows in view. The transfer dialogs' lists too (TransferDialog).
    public static void ScrollWhileDragging(ref Vector2 scrollPosition, Rect mainRect, float viewHeight)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        const float edge = 24f;
        var y = Event.current.mousePosition.y;
        float speed;
        if (y < mainRect.yMin + edge)
            speed = -Mathf.Min(300f + (mainRect.yMin + edge - y) * 15f, 2000f);
        else if (y > mainRect.yMax - edge)
            speed = Mathf.Min(300f + (y - (mainRect.yMax - edge)) * 15f, 2000f);
        else
            return;

        var max = Mathf.Max(0f, viewHeight - mainRect.height);
        scrollPosition.y = Mathf.Clamp(scrollPosition.y + speed * RealTime.realDeltaTime, 0f, max);
    }

    // Dialog_Trade.FillMainRect, drawing Entries
    private static void DrawEntries(Dialog_Trade dialog, Rect mainRect)
    {
        Text.Font = GameFont.Small;
        var entries = Entries;
        var viewRect = new Rect(0f, 0f, mainRect.width - 16f, 6f + entries.Count * RowHeight);
        Widgets.BeginScrollView(mainRect, ref dialog.scrollPosition, viewRect);
        var y = 6f;
        var top = dialog.scrollPosition.y - RowHeight;
        var bottom = dialog.scrollPosition.y + mainRect.height;
        var changed = false;
        var rebuild = false;
        for (var i = 0; i < entries.Count; i++)
        {
            if (y > top && y < bottom)
            {
                var entry = entries[i];
                var rect = new Rect(0f, y, viewRect.width, RowHeight);
                if (entry.IsHeader)
                {
                    DrawGroupHeader(rect, entry.Group, i, ref changed, ref rebuild);
                }
                else
                {
                    if (entry.InGroup)
                        rect.xMin += GroupIndent;
                    var before = entry.Row.CountToTransfer;
                    TradeUI.DrawTradeableRow(rect, entry.Row, i);
                    changed |= before != entry.Row.CountToTransfer;
                }
            }

            y += RowHeight;
        }

        Widgets.EndScrollView();
        if (changed)
            dialog.CountToTransferChanged();
        if (rebuild)
            RebuildEntries(dialog);
    }

    // A group's header, laid out as TradeUI.DrawTradeableRow lays out a row: the label, the colony's count, the arrows for
    // the whole group around its counts, and the trader's count
    private static void DrawGroupHeader(Rect rect, TradeGroup group, int index, ref bool changed, ref bool rebuild)
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(rect);
        DrawChangeTint(rect, group.Members);

        Text.Font = GameFont.Small;
        Widgets.BeginGroup(rect);
        var width = rect.width;
        int colony = 0, trader = 0, negative = 0, positive = 0;
        foreach (var member in group.Members)
        {
            colony += member.CountHeldBy(Transactor.Colony);
            trader += member.CountHeldBy(Transactor.Trader);
            if (member.CountToTransfer < 0)
                negative += member.CountToTransfer;
            else
                positive += member.CountToTransfer;
        }

        if (trader != 0)
        {
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(width - 75f + 5f, 0f, 65f, rect.height), trader.ToStringCached());
        }

        width -= 175f;
        changed |= DrawGroupArrows(new Rect(width - 240f, 0f, 240f, rect.height), group, negative, positive);
        width -= 240f;
        if (colony != 0)
        {
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(width - 175f + 5f, 0f, 65f, rect.height), colony.ToStringCached());
        }

        width -= 175f;
        var labelRect = new Rect(0f, 0f, width, rect.height);
        var expanded = Expanded.Contains(group.Def);
        GUI.DrawTexture(new Rect(4f, (rect.height - 18f) / 2f, 18f, 18f), expanded ? TexButton.Collapse : TexButton.Reveal);
        Widgets.DefIcon(new Rect(40f, (rect.height - 27f) / 2f, 27f, 27f), group.Def);
        Text.Anchor = TextAnchor.MiddleLeft;
        var label = "Ordo_Tweaks_TradeGroup".Translate(group.Def.LabelCap, group.Members.Count).Resolve();
        Widgets.Label(new Rect(80f, 0f, width - 80f, rect.height), label.Truncate(width - 80f));
        Text.Anchor = TextAnchor.UpperLeft;
        if (Mouse.IsOver(labelRect))
            Widgets.DrawHighlight(labelRect);
        TooltipHandler.TipRegion(labelRect, "Ordo_Tweaks_TradeGroupTip".Translate(group.Members.Count, group.Def.label));
        if (Widgets.ButtonInvisible(labelRect))
        {
            SetExpanded(group.Def, !expanded);
            (expanded ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
            rebuild = true;
        }

        GenUI.ResetLabelAlign();
        Widgets.EndGroup();
    }

    private static bool DrawGroupArrows(Rect rect, TradeGroup group, int negative, int positive) =>
        DrawGroupArrows(rect, group.Members, group, negative, positive);

    /// <summary>
    /// A group's counts between a left and a right arrow: the total set each way, both when some rows sell and others buy
    /// ("-2 +1"), where a net count would hide what's happening. An arrow moves every row in the group that way at once, as
    /// a row's double arrow does: first back to 0, for rows set the other way, then all the way. For the trade and the
    /// transfer dialogs' group headers.
    ///   dragKey: what a drag across the arrows presses once (the group)
    /// </summary>
    public static bool DrawGroupArrows(Rect rect, IReadOnlyList<Transferable> members, object dragKey, int negative, int positive)
    {
        rect = rect.Rounded();
        var countRect = new Rect(rect.center.x - 45f, rect.center.y - 12.5f, 90f, 25f).Rounded();
        var counts = negative != 0 && positive != 0 ? $"{negative} +{positive}"
            : negative != 0 ? negative.ToStringCached()
            : positive.ToStringCached();
        GUI.color = negative == 0 && positive == 0 ? TransferableUIUtility.ZeroCountColor : Color.white;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(countRect, counts);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;

        var changed = false;
        foreach (var side in new[] { -1, 1 })
        {
            if (!GroupMove(members, side, apply: false, out var label))
                continue;
            var buttonRect = side < 0
                ? new Rect(countRect.x - 60f, rect.y, 60f, rect.height)
                : new Rect(countRect.xMax, rect.y, 60f, rect.height);
            if (!TradeDrag.Button(buttonRect, label, dragKey, rect.center.x))
                continue;
            GroupMove(members, side, apply: true, out _);
            (side < 0 ? SoundDefOf.Tick_High : SoundDefOf.Tick_Low).PlayOneShotOnCamera();
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Moves every row of a group as far as it goes to one side, or to 0 if any row is set the other way, as a row's
    /// double arrow does.
    ///   side: -1 for the left arrow (towards the colony: buying, or selling less), 1 for the right (towards the trader)
    ///   apply: false only works out whether there's anything to do, and the arrow's label ("0", or "&lt;&lt;" or
    ///     "&gt;&gt;")
    /// </summary>
    public static bool GroupMove(TradeGroup group, int side, bool apply, out string label) =>
        GroupMove(group.Members, side, apply, out label);

    /// <summary>
    /// The same for any rows: a trade group's, or a transfer dialog's, where the count runs from 0 to what's there and the
    /// left arrow lowers it.
    /// </summary>
    public static bool GroupMove(IReadOnlyList<Transferable> members, int side, bool apply, out string label)
    {
        // As TransferableUIUtility: the left arrow raises the count when the positive direction is the source
        int LeftSign(Transferable t) => t.PositiveCountDirection == TransferablePositiveCountDirection.Source ? 1 : -1;
        bool Movable(Transferable t) => t.Interactive && t is not Tradeable { TraderWillTrade: false };

        var towardsZero = members.Any(t => Movable(t) && t.CountToTransfer * LeftSign(t) * -side < 0);
        label = towardsZero ? "0" : side < 0 ? "<<" : ">>";
        var any = false;
        foreach (var member in members)
        {
            if (!Movable(member))
                continue;
            var leftSign = LeftSign(member);
            int target;
            if (towardsZero)
            {
                if (member.CountToTransfer * leftSign * -side >= 0)
                    continue;
                target = 0;
            }
            else
            {
                target = side * leftSign < 0 ? member.GetMaximumToTransfer() : member.GetMinimumToTransfer();
            }

            if (target == member.CountToTransfer || !member.CanAdjustTo(target).Accepted)
                continue;
            any = true;
            if (apply)
                member.AdjustTo(target);
        }

        return any;
    }

    // --- The Filters button ---

    public static void Prefix_DoWindowContents(Rect inRect, out Rect __state) => __state = inRect;

    // Between Cancel and the gift and sellable items buttons, laid out as DoWindowContents lays them out
    public static void Postfix_DoWindowContents(Dialog_Trade __instance, Rect __state)
    {
        if (!TweaksSettings.TradeListFilters)
            return;

        var inRect = __state;
        var left = inRect.x + inRect.width / 2f + Dialog_Trade.AcceptButtonSize.x / 2f + 10f + Dialog_Trade.OtherBottomButtonSize.x + 10f;
        var right = inRect.xMax - 2f * Dialog_Trade.OtherBottomButtonSize.y - 4f - 10f;
        var width = Mathf.Min(140f, right - left);
        if (width < 70f)
            return;

        var rect = new Rect(left, inRect.yMax - 55f, width, Dialog_Trade.OtherBottomButtonSize.y);
        var active = ActiveFilterCount();
        var label = active == 0 ? "Ordo_Tweaks_TradeFilters".Translate() : "Ordo_Tweaks_TradeFiltersActive".Translate(active);
        if (Widgets.ButtonText(rect, label, true, true, active == 0 ? Color.white : ActiveFiltersColor))
            Find.WindowStack.Add(new FloatMenu(FilterOptions(__instance)));
        TooltipHandler.TipRegionByKey(rect, "Ordo_Tweaks_TradeFiltersTip");
    }

    public static int ActiveFilterCount() =>
        (ChangesOnly ? 1 : 0) + (Side != SideFilter.All ? 1 : 0) + (HideWontTrade ? 1 : 0) + (GroupVariants ? 1 : 0);

    private static List<FloatMenuOption> FilterOptions(Dialog_Trade dialog)
    {
        FloatMenuOption Option(string key, bool on, System.Action toggle) =>
            new(key.Translate(), () =>
            {
                toggle();
                dialog.CacheTradeables();
            }, on ? Widgets.CheckboxOnTex : Widgets.CheckboxOffTex, Color.white);

        return
        [
            Option("Ordo_Tweaks_TradeChangesOnly", ChangesOnly, () => ChangesOnly = !ChangesOnly),
            Option("Ordo_Tweaks_TradeShowAll", Side == SideFilter.All, () => Side = SideFilter.All),
            Option("Ordo_Tweaks_TradeShowColony", Side == SideFilter.Colony, () => Side = SideFilter.Colony),
            Option("Ordo_Tweaks_TradeShowTrader", Side == SideFilter.Trader, () => Side = SideFilter.Trader),
            Option("Ordo_Tweaks_TradeHideWontTrade", HideWontTrade, () => HideWontTrade = !HideWontTrade),
            Option("Ordo_Tweaks_TradeGroupVariants", GroupVariants, () => GroupVariants = !GroupVariants)
        ];
    }

    // --- Tints and totals ---

    public static void Prefix_DrawTradeableRow(Rect rect, Tradeable trad)
    {
        if (TweaksSettings.TradeHighlightChanges && !trad.IsCurrency && trad.CountToTransfer != 0)
            Widgets.DrawBoxSolid(rect, trad.ActionToDo == TradeAction.PlayerSells ? SellTint : BuyTint);
    }

    private static void DrawChangeTint(Rect rect, List<Tradeable> members)
    {
        if (!TweaksSettings.TradeHighlightChanges)
            return;
        bool sells = false, buys = false;
        foreach (var member in members)
        {
            switch (member.ActionToDo)
            {
                case TradeAction.PlayerSells: sells = true; break;
                case TradeAction.PlayerBuys: buys = true; break;
            }
        }

        if (sells || buys)
            Widgets.DrawBoxSolid(rect, sells && buys ? MixedTint : sells ? SellTint : BuyTint);
    }

    /// <summary>What the deal sells or buys: the items, their value in the trade's currency and their mass.</summary>
    public readonly record struct Totals(int Count, float Value)
    {
        public static Totals Of(TradeAction action)
        {
            int count = 0;
            float value = 0f;
            foreach (var tradeable in TradeSession.deal.AllTradeables)
            {
                if (tradeable.IsCurrency || tradeable.ActionToDo != action)
                    continue;
                count += Mathf.Abs(tradeable.CountToTransfer);
                value += action == TradeAction.PlayerSells ? tradeable.CurTotalCurrencyCostForDestination : tradeable.CurTotalCurrencyCostForSource;
            }

            return new Totals(count, value);
        }

        public static float MassOf(TradeAction action)
        {
            var mass = 0f;
            foreach (var tradeable in TradeSession.deal.AllTradeables)
            {
                if (!tradeable.IsCurrency && tradeable.ActionToDo == action && tradeable.AnyThing != null)
                    mass += tradeable.AnyThing.GetStatValue(StatDefOf.Mass) * Mathf.Abs(tradeable.CountToTransfer);
            }

            return mass;
        }
    }

    // In the currency row's price columns, which DrawTradeableRow leaves empty: what's sold under the colony's prices
    // (left of the arrows) and what's bought under the trader's (right of them)
    public static void Postfix_DrawTradeableRow(Rect rect, Tradeable trad)
    {
        // Labels and tooltips are only drawn on repaint, so the totals are only added up then
        if (!trad.IsCurrency || Event.current.type != EventType.Repaint || !TweaksSettings.TradeTotals || TradeSession.giftMode
            || TradeSession.deal == null)
            return;

        var sold = Totals.Of(TradeAction.PlayerSells);
        var bought = Totals.Of(TradeAction.PlayerBuys);
        var sellRect = new Rect(rect.x + rect.width - 175f - 240f - 100f, rect.y, 100f, rect.height);
        var buyRect = new Rect(rect.x + rect.width - 175f, rect.y, 100f, rect.height);
        DrawTotal(sellRect, sold, TradeAction.PlayerSells, "Ordo_Tweaks_TradeSold", "Ordo_Tweaks_TradeSoldTip", TextAnchor.MiddleLeft);
        DrawTotal(buyRect, bought, TradeAction.PlayerBuys, "Ordo_Tweaks_TradeBought", "Ordo_Tweaks_TradeBoughtTip", TextAnchor.MiddleRight);
    }

    private static void DrawTotal(Rect rect, Totals totals, TradeAction action, string labelKey, string tipKey, TextAnchor anchor)
    {
        if (totals.Count == 0)
            return;

        var value = FormatValue(totals.Value);
        var labelRect = new Rect(rect.x + 5f, rect.y, rect.width - 10f, rect.height);
        Text.Font = GameFont.Small;
        Text.Anchor = anchor;
        GUI.color = TotalsColor;
        Widgets.Label(labelRect, labelKey.Translate(value));
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        if (!Mouse.IsOver(rect))
            return;
        Widgets.DrawHighlight(rect);
        TooltipHandler.TipRegion(rect, new TipSignal(
            () => tipKey.Translate(totals.Count, value, Totals.MassOf(action).ToStringMass()).Resolve(),
            labelKey.GetHashCode()));
    }

    private static string FormatValue(float value) =>
        TradeSession.TradeCurrency == TradeCurrency.Silver ? value.ToStringMoney() : value.ToString("0");
}
