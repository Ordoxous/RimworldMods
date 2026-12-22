using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.Tweaks;

/// <summary>
/// The trade dialog's additions (<see cref="TradeDialog"/>) in the one-way transfer windows: transport pod and shuttle
/// loading, caravan forming and splitting, the portal window, and other mods' windows built on
/// <see cref="TransferableOneWayWidget"/> (VFE Outposts, VQE Ancients' pneumatic tube). Each window has one widget per tab
/// (pawns, items, travel supplies), and everything here is per widget:
/// <list type="bullet">
/// <item>A "Filters" button right of the search box (<c>TradeListFilters</c>): only selected rows, and grouping the
/// variants of an item under a header with arrows for the whole group, as in the trade dialog. "Group variants" and the
/// open groups are the trade dialog's, so one choice holds in every window; "only selected" is per list and starts off.
/// Filters apply when the list is rebuilt (opening, searching, sorting, changing a filter).</item>
/// <item>A tint on selected rows (<c>TradeHighlightChanges</c>).</item>
/// <item>Totals (<c>TradeTotals</c>): right of the Filters button, how many are selected and their value and mass; and
/// each section title ("Colonists", "Animals") with how many of its rows are selected ("2/5").</item>
/// <item>Scrolling the list while an arrow is dragged near its top or bottom (<c>TradeDragAcrossRows</c>, with
/// <see cref="TradeDrag"/>).</item>
/// </list>
/// The rows are still drawn by the widget's own <c>DoRow</c>, which Giddy-Up and ReSplice Charmweavers transpile; only
/// the group headers are drawn here. With grouping on, the list itself (<c>FillMainRect</c>) is drawn here; no mod in the
/// author's list patches it.
/// </summary>
[StaticConstructorOnStartup]
public static class TransferDialog
{
    /// <summary>One line of a section's grouped list: an ungrouped row, a group's header, or a row in an open group.</summary>
    public readonly struct Entry(TransferableOneWay row, TransferGroup group)
    {
        public readonly TransferableOneWay Row = row;
        public readonly TransferGroup Group = group;
        public bool IsHeader => Row == null;
        public bool InGroup => Row != null && Group != null;
    }

    /// <summary>The rows of one item, each a different quality, hit points or material.</summary>
    public sealed class TransferGroup(ThingDef def, List<TransferableOneWay> members)
    {
        public readonly ThingDef Def = def;
        public readonly List<TransferableOneWay> Members = members;
    }

    /// <summary>A widget's own choices and grouped lists.</summary>
    public sealed class State
    {
        public bool ChangesOnly;

        // One grouped list per section, or null to draw the widget's own list
        public List<List<Entry>> Entries;
    }

    private static readonly ConditionalWeakTable<TransferableOneWayWidget, State> States = new();

    public static State StateOf(TransferableOneWayWidget widget) => States.GetValue(widget, _ => new State());

    private const float RowHeight = 30f;
    private const float GroupIndent = 20f;
    private const float FiltersX = 540f;
    private const float FiltersWidth = 110f;

    private static readonly Color SelectedTint = new(1f, 0.8f, 0.3f, 0.12f);
    private static readonly Color TotalsColor = new(0.8f, 0.8f, 0.8f);
    private static readonly Color ActiveFiltersColor = new(1f, 0.85f, 0.4f);

    // The widget whose list is being drawn, so its section titles get their counts
    private static TransferableOneWayWidget _drawing;

    static TransferDialog()
    {
        var harmony = new Harmony(typeof(TransferDialog).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableOneWayWidget), nameof(TransferableOneWayWidget.CacheTransferables)),
            "TransferableOneWayWidget.CacheTransferables",
            "the transfer windows' filters and groups don't apply",
            postfix: new HarmonyMethod(Postfix_CacheTransferables)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableOneWayWidget), nameof(TransferableOneWayWidget.FillMainRect)),
            "TransferableOneWayWidget.FillMainRect",
            "the transfer windows' groups and section counts aren't drawn, and their lists don't scroll while dragging",
            prefix: new HarmonyMethod(Prefix_FillMainRect),
            finalizer: new HarmonyMethod(Finalizer_FillMainRect)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableOneWayWidget), nameof(TransferableOneWayWidget.OnGUI), [typeof(Rect), typeof(bool).MakeByRefType()]),
            "TransferableOneWayWidget.OnGUI",
            "the transfer windows have no Filters button or totals",
            postfix: new HarmonyMethod(Postfix_OnGUI)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableOneWayWidget), nameof(TransferableOneWayWidget.DoRow)),
            "TransferableOneWayWidget.DoRow",
            "selected transfer rows aren't tinted",
            prefix: new HarmonyMethod(Prefix_DoRow)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Widgets), nameof(Widgets.ListSeparator), [typeof(float).MakeByRefType(), typeof(float), typeof(string)]),
            "Widgets.ListSeparator",
            "the transfer windows' section titles don't show how many are selected",
            prefix: new HarmonyMethod(Prefix_ListSeparator)
        );
    }

    // --- Filters and groups ---

    public static void Postfix_CacheTransferables(TransferableOneWayWidget __instance)
    {
        var state = StateOf(__instance);
        state.Entries = null;
        if (!TweaksSettings.TradeListFilters)
            return;

        if (state.ChangesOnly)
        {
            foreach (var section in __instance.sections)
                section.cachedTransferables.RemoveAll(t => t.CountToTransfer == 0);
        }

        if (TradeDialog.GroupVariants)
            RebuildEntries(__instance, state);
    }

    private static void RebuildEntries(TransferableOneWayWidget widget, State state) =>
        state.Entries = widget.sections.Select(section => BuildEntries(section.cachedTransferables)).ToList();

    /// <summary>
    /// A section's list with the rows of one item folded under a header, where there are two or more of them, as the trade
    /// dialog's (<see cref="TradeDialog.BuildEntries"/>). Pawns aren't grouped.
    /// </summary>
    public static List<Entry> BuildEntries(List<TransferableOneWay> rows)
    {
        var groups = new Dictionary<ThingDef, TransferGroup>();
        foreach (var row in rows)
        {
            if (!Groupable(row))
                continue;
            if (!groups.TryGetValue(row.ThingDef, out var group))
                groups[row.ThingDef] = group = new TransferGroup(row.ThingDef, []);
            group.Members.Add(row);
        }

        var entries = new List<Entry>(rows.Count);
        var placed = new HashSet<TransferGroup>();
        foreach (var row in rows)
        {
            if (!Groupable(row) || groups[row.ThingDef] is not { Members.Count: > 1 } group)
            {
                entries.Add(new Entry(row, null));
                continue;
            }

            if (!placed.Add(group))
                continue;
            entries.Add(new Entry(null, group));
            if (TradeDialog.IsExpanded(group.Def))
                entries.AddRange(group.Members.Select(member => new Entry(member, group)));
        }

        return entries;
    }

    private static bool Groupable(TransferableOneWay row) =>
        row.HasAnyThing && row.ThingDef != null && row.AnyThing is not Pawn;

    // --- The list ---

    public static bool Prefix_FillMainRect(TransferableOneWayWidget __instance, Rect mainRect, ref bool anythingChanged)
    {
        _drawing = __instance;
        var state = StateOf(__instance);
        var grouped = TweaksSettings.TradeListFilters && state.Entries != null && state.Entries.Count == __instance.sections.Count
                      && __instance.AnyTransferable;
        if (TradeDrag.Dragging)
            TradeDialog.ScrollWhileDragging(ref __instance.scrollPosition, mainRect, ViewHeight(__instance, grouped ? state : null));

        if (!grouped)
            return true;

        anythingChanged = DrawEntries(__instance, state, mainRect);
        return false;
    }

    public static void Finalizer_FillMainRect() => _drawing = null;

    // The list's height as FillMainRect works it out: a row each, and a title's height for each section with a title
    private static float ViewHeight(TransferableOneWayWidget widget, State grouped)
    {
        var height = 6f;
        for (var i = 0; i < widget.sections.Count; i++)
        {
            height += (grouped?.Entries[i].Count ?? widget.sections[i].cachedTransferables.Count) * RowHeight;
            if (widget.sections[i].title != null)
                height += RowHeight;
        }

        return height;
    }

    // TransferableOneWayWidget.FillMainRect, drawing each section's entries
    private static bool DrawEntries(TransferableOneWayWidget widget, State state, Rect mainRect)
    {
        Text.Font = GameFont.Small;
        var availableMass = widget.availableMassGetter?.Invoke() ?? float.MaxValue;
        var viewRect = new Rect(0f, 0f, mainRect.width - 16f, ViewHeight(widget, state));
        Widgets.BeginScrollView(mainRect, ref widget.scrollPosition, viewRect);
        var curY = 6f;
        var top = widget.scrollPosition.y - RowHeight;
        var bottom = widget.scrollPosition.y + mainRect.height;
        var changed = false;
        var rebuild = false;
        for (var j = 0; j < widget.sections.Count; j++)
        {
            var section = widget.sections[j];
            if (!section.cachedTransferables.Any())
                continue;
            if (section.title != null)
            {
                Widgets.ListSeparator(ref curY, viewRect.width, section.title);
                curY += 5f;
            }

            var entries = state.Entries[j];
            for (var k = 0; k < entries.Count; k++)
            {
                if (curY > top && curY < bottom)
                {
                    var entry = entries[k];
                    var rect = new Rect(0f, curY, viewRect.width, RowHeight);
                    if (entry.IsHeader)
                    {
                        DrawGroupHeader(widget, rect, entry.Group, k, ref changed, ref rebuild);
                    }
                    else
                    {
                        if (entry.InGroup)
                            rect.xMin += GroupIndent;
                        var before = entry.Row.CountToTransfer;
                        widget.DoRow(rect, entry.Row, k, availableMass);
                        changed |= before != entry.Row.CountToTransfer;
                    }
                }

                curY += RowHeight;
            }
        }

        Widgets.EndScrollView();
        if (rebuild)
            RebuildEntries(widget, state);
        return changed;
    }

    // A group's header, laid out as DoRow lays out a row: the label, the count there is (in the widget's count column), and
    // the arrows for the whole group
    private static void DrawGroupHeader(TransferableOneWayWidget widget, Rect rect, TransferGroup group, int index, ref bool changed,
        ref bool rebuild)
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(rect);
        if (TweaksSettings.TradeHighlightChanges && group.Members.Any(member => member.CountToTransfer > 0))
            Widgets.DrawBoxSolid(rect, SelectedTint);

        Text.Font = GameFont.Small;
        Widgets.BeginGroup(rect);
        var width = rect.width;
        int count = 0, selected = 0;
        foreach (var member in group.Members)
        {
            count += member.MaxCount;
            selected += member.CountToTransfer;
        }

        if (!widget.readOnly)
            changed |= TradeDialog.DrawGroupArrows(new Rect(width - 240f, 0f, 240f, rect.height), group.Members, group, 0, selected);

        // DoRow's columns are the arrows (240), the numbers columns, then the count (75): TotalNumbersColumnsWidths is all
        // of them
        var countX = width - widget.TotalNumbersColumnsWidths;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(countX + 5f, 0f, 65f, rect.height), count.ToStringCached());

        var labelWidth = Mathf.Max(0f, countX);
        var labelRect = new Rect(0f, 0f, labelWidth, rect.height);
        var expanded = TradeDialog.IsExpanded(group.Def);
        GUI.DrawTexture(new Rect(4f, (rect.height - 18f) / 2f, 18f, 18f), expanded ? TexButton.Collapse : TexButton.Reveal);
        Widgets.DefIcon(new Rect(40f, (rect.height - 27f) / 2f, 27f, 27f), group.Def);
        var label = "Ordo_Tweaks_TradeGroup".Translate(group.Def.LabelCap, group.Members.Count).Resolve();
        Widgets.Label(new Rect(80f, 0f, labelWidth - 80f, rect.height), label.Truncate(labelWidth - 80f));
        Text.Anchor = TextAnchor.UpperLeft;
        if (Mouse.IsOver(labelRect))
            Widgets.DrawHighlight(labelRect);
        TooltipHandler.TipRegion(labelRect, "Ordo_Tweaks_TransferGroupTip".Translate(group.Members.Count, group.Def.label));
        if (Widgets.ButtonInvisible(labelRect))
        {
            TradeDialog.SetExpanded(group.Def, !expanded);
            (expanded ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
            rebuild = true;
        }

        GenUI.ResetLabelAlign();
        Widgets.EndGroup();
    }

    // --- The Filters button and totals ---

    // Right of the sorters and the search box, which TransferableUIUtility puts at (0, 0) and (360, 0), 530 wide together.
    // Other mods' windows can put a source and a destination label top right (VFE Outposts): then only what fits left of
    // them is drawn.
    public static void Postfix_OnGUI(TransferableOneWayWidget __instance, Rect inRect)
    {
        var labels = !__instance.sourceLabel.NullOrEmpty() || !__instance.destinationLabel.NullOrEmpty();
        var right = labels ? inRect.xMax - 515f : inRect.xMax;
        var x = inRect.x + FiltersX;
        if (TweaksSettings.TradeListFilters && x + FiltersWidth <= right)
        {
            DrawFiltersButton(__instance, new Rect(x, inRect.y, FiltersWidth, 27f));
            x += FiltersWidth + 10f;
        }

        if (TweaksSettings.TradeTotals && Event.current.type == EventType.Repaint && right - x >= 150f)
            DrawTotals(__instance, new Rect(x, inRect.y, right - x, 27f));
    }

    private static void DrawFiltersButton(TransferableOneWayWidget widget, Rect rect)
    {
        var state = StateOf(widget);
        var active = (state.ChangesOnly ? 1 : 0) + (TradeDialog.GroupVariants ? 1 : 0);
        var label = active == 0 ? "Ordo_Tweaks_TradeFilters".Translate() : "Ordo_Tweaks_TradeFiltersActive".Translate(active);
        if (Widgets.ButtonText(rect, label, true, true, active == 0 ? Color.white : ActiveFiltersColor))
            Find.WindowStack.Add(new FloatMenu(FilterOptions(widget, state)));
        TooltipHandler.TipRegionByKey(rect, "Ordo_Tweaks_TransferFiltersTip");
    }

    private static List<FloatMenuOption> FilterOptions(TransferableOneWayWidget widget, State state)
    {
        FloatMenuOption Option(string key, bool on, System.Action toggle) =>
            new(key.Translate(), () =>
            {
                toggle();
                widget.CacheTransferables();
            }, on ? Widgets.CheckboxOnTex : Widgets.CheckboxOffTex, Color.white);

        return
        [
            Option("Ordo_Tweaks_TransferChangesOnly", state.ChangesOnly, () => state.ChangesOnly = !state.ChangesOnly),
            Option("Ordo_Tweaks_TradeGroupVariants", TradeDialog.GroupVariants, () => TradeDialog.GroupVariants = !TradeDialog.GroupVariants)
        ];
    }

    /// <summary>What a widget's list has selected: how many, their market value and their mass. Searching doesn't change it.</summary>
    public readonly record struct Totals(int Count, float Value, float Mass)
    {
        public static Totals Of(TransferableOneWayWidget widget)
        {
            int count = 0;
            float value = 0f, mass = 0f;
            foreach (var section in widget.sections)
            {
                foreach (var row in section.transferables)
                {
                    if (row.CountToTransfer <= 0 || !row.HasAnyThing)
                        continue;
                    count += row.CountToTransfer;
                    value += row.AnyThing.MarketValue * row.CountToTransfer;
                    mass += row.AnyThing.GetStatValue(StatDefOf.Mass) * row.CountToTransfer;
                }
            }

            return new Totals(count, value, mass);
        }
    }

    private static void DrawTotals(TransferableOneWayWidget widget, Rect rect)
    {
        var totals = Totals.Of(widget);
        if (totals.Count == 0)
            return;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TotalsColor;
        Widgets.Label(rect, "Ordo_Tweaks_TransferTotals".Translate(totals.Count, totals.Value.ToStringMoney(), totals.Mass.ToStringMass()));
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    // A section's title gets how many of its rows are selected, out of how many there are: "Colonists (2/5)"
    public static void Prefix_ListSeparator(ref string label)
    {
        if (_drawing != null && label != null && TweaksSettings.TradeTotals)
            label = SectionTitle(_drawing, label);
    }

    /// <summary>A section's title with how many of its rows are selected, or the title as it is if no section has it.</summary>
    public static string SectionTitle(TransferableOneWayWidget widget, string title)
    {
        foreach (var section in widget.sections)
        {
            if (section.title != title)
                continue;
            int selected = 0, total = 0;
            foreach (var row in section.transferables)
            {
                selected += row.CountToTransfer;
                total += row.MaxCount;
            }

            return "Ordo_Tweaks_TransferSectionCount".Translate(title, selected, total);
        }

        return title;
    }

    // --- Tints ---

    public static void Prefix_DoRow(Rect rect, TransferableOneWay trad)
    {
        if (TweaksSettings.TradeHighlightChanges && trad.CountToTransfer > 0)
            Widgets.DrawBoxSolid(rect, SelectedTint);
    }
}
