using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using Ordo.BillPolicies;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

public enum QueueGrouping
{
    None,
    Mine,
    Product,
    Policy,
}

// Groups in the bill queue. Nice Bill Tab still draws the queue card by card and knows nothing of them: a group's header
// is drawn as part of its first card, which gets taller by it, and a collapsed group's cards are 0 high. Dragging is Nice
// Bill Tab's too, up to the drop, which is done here.
// A section is a run of neighbouring bills that belong together. The queue's order is its priority, so bills of one kind
// that are apart make separate sections.
public static class QueueGroups
{
    public class Section
    {
        public string Key;
        public string Label;
        public BillGroup Group;
        public List<Bill> Bills = new();
        public bool Collapsed;

        // Every bill of a named group, those in another section too
        public List<Bill> Members => Group == null ? Bills : BillGroups.InOrder(Group);
    }

    // Where a dragged bill or group goes. For a bill, Joins says whether it takes Group (null: none) as its group
    public struct Drop
    {
        public Bill Anchor;
        public bool After;
        public bool Joins;
        public BillGroup Group;
        public bool OnHeader;
    }

    private const float HeaderHeight = 22f;
    private const float HeaderSpace = 24f;
    private const float BarHeight = 22f;
    private const float Indent = 10f;
    private const float Margin = 6f;
    // The top of a group's header, where dropping a bill puts it above the group
    private const float AboveHeader = 6f;

    private static readonly Color HeaderColor = new(0.2f, 0.21f, 0.17f);
    private static readonly Color HeaderOverColor = new(0.3f, 0.3f, 0.23f);
    private static readonly Color StripeColor = new(0.55f, 0.5f, 0.32f);
    private static readonly Color BlockedColor = new(1f, 0.52f, 0.42f);

    private static readonly Dictionary<Bill, Section> sectionOf = new();
    private static readonly Dictionary<Bill, Rect> headers = new();
    private static readonly HashSet<string> collapsedKinds = new();
    private static Section pressed;
    // The menu of a group's header, which gets no options for the bill under it
    private static Window headerMenu;

    private static BillThingsSettings Settings => BillThingsMod.Settings;

    private static bool Active => Settings.queueGroups && Drawer.CanDrag && BillGroups.Instance != null && TabBillsDrawer.LastSelTable != null;

    public static void SetGrouping(
        QueueGrouping grouping
    )
    {
        if (Settings.grouping == grouping)
            return;
        Settings.grouping = grouping;
        Settings.Write();
    }

    public static List<Section> Build(
        List<Bill> shown,
        Building_WorkTable bench,
        QueueGrouping grouping
    )
    {
        var sections = new List<Section>();
        if (grouping == QueueGrouping.Mine)
            BillGroups.Instance.Tidy(bench.BillStack);
        // While searching, a collapsed group would hide what was found
        var searching = shown.Count != bench.BillStack.Count;
        Section current = null;
        foreach (var bill in shown)
        {
            var (key, label, group) = KindOf(bill, grouping);
            if (key == null)
            {
                current = null;
                continue;
            }

            if (current == null || current.Key != key)
            {
                current = new Section { Key = key, Label = label, Group = group };
                current.Collapsed = !searching && (group?.collapsed ?? collapsedKinds.Contains(CollapseKey(bench, grouping, key)));
                sections.Add(current);
            }

            current.Bills.Add(bill);
        }

        // One bill needs no header to say what it is
        if (grouping != QueueGrouping.Mine)
            sections.RemoveAll(section => section.Bills.Count < 2);
        return sections;
    }

    private static (string key, string label, BillGroup group) KindOf(
        Bill bill,
        QueueGrouping grouping
    )
    {
        switch (grouping)
        {
            case QueueGrouping.Mine when BillGroups.Instance.Of(bill) is { } group:
                return ("group" + BillGroups.Instance.All.IndexOf(group), group.name, group);
            case QueueGrouping.Product when RecipeTypes.PathOf(bill.recipe) is { Count: > 0 } path:
                return (path[path.Count - 1].defName, RecipeTypes.Label(path), null);
            case QueueGrouping.Policy when CraftingPolicies.Instance?.PolicyOf(bill as Bill_Production) is { } policy:
                return ("policy" + policy.id, policy.label, null);
            default:
                return (null, null, null);
        }
    }

    private static string CollapseKey(
        Building_WorkTable bench,
        QueueGrouping grouping,
        string key
    ) => bench.ThingID + "/" + grouping + "/" + key;

    // Brings bills of a kind together, at the first of them, keeping their order otherwise
    public static void Sort(
        Building_WorkTable bench,
        QueueGrouping grouping
    )
    {
        var bills = bench.BillStack.Bills;
        var kinds = bills.Select(bill => KindOf(bill, grouping).key).Distinct().ToList();
        var sorted = bills.OrderBy(bill => KindOf(bill, grouping).key is { } key ? kinds.IndexOf(key) : int.MaxValue).ToList();
        bills.Clear();
        bills.AddRange(sorted);
        TabBillsDrawer.shouldRefreshFilter = true;
    }

    private static void Rebuild(
        List<Bill> shown
    )
    {
        SetSections(Build(shown, TabBillsDrawer.LastSelTable, Settings.grouping));
    }

    public static void SetSections(
        List<Section> sections
    )
    {
        sectionOf.Clear();
        foreach (var section in sections)
        {
            foreach (var bill in section.Bills)
                sectionOf[bill] = section;
        }
    }

    // ---- The queue ----

    // __state: the menu that was open before, when this is a right click
    public static void DrawBillQueue_Prefix(
        List<Bill> filteredBills,
        ref float y,
        float width,
        out (bool rightClick, Window menu) __state
    )
    {
        __state = default;
        sectionOf.Clear();
        if (TabBillsDrawer.LastSelTable == null)
            return;
        var grouped = Active && filteredBills.Count > 0;
        var bar = new Rect(Margin, y + 2f, width - 4f - Margin * 2f, BarHeight - 4f);
        if (grouped)
            Rebuild(filteredBills);
        if (DefaultBills.Shown)
        {
            var size = grouped ? DefaultBillsUi.ButtonWidth : bar.width;
            DefaultBillsUi.DrawButton(bar.RightPartPixels(size), TabBillsDrawer.LastSelTable);
            bar.width -= size + 4f;
        }
        else if (!grouped)
            return;
        if (grouped)
            DrawBar(bar);
        y += BarHeight;
        if (filteredBills.Count == 0)
            return;
        var current = Event.current;
        if (current.type != EventType.mouseDown)
            return;
        if (current.button == 1)
            __state = (true, Find.WindowStack.FloatMenu);
        else if (grouped)
            pressed = filteredBills.Where(bill => headers.TryGetValue(bill, out var header) && header.Contains(current.mousePosition))
                .Select(bill => sectionOf.GetValueOrDefault(bill)).FirstOrDefault(section => section != null);
    }

    public static void DrawBillQueue_Postfix(
        List<Bill> filteredBills,
        float width,
        (bool rightClick, Window menu) __state
    )
    {
        // Nice Bill Tab made its menu for the card under the mouse; this makes it again with the options from here
        if (__state.rightClick && Find.WindowStack.FloatMenu is { } menu && menu != __state.menu && menu != headerMenu && ITab_Bills_FillTab_Patch.HoveredBill is { } bill
            && menu.GetType() == typeof(FloatMenu))
        {
            var options = menu.options.ToList();
            if (Active)
                options.AddRange(BillOptions(bill));
            if (DefaultBills.Shown)
            {
                var selected = SelectedBills(TabBillsDrawer.LastSelTable);
                options.AddRange(DefaultBillsUi.BillOptions(selected.Contains(bill) ? selected : [bill], TabBillsDrawer.LastSelTable));
            }

            Find.WindowStack.TryRemove(menu, false);
            Find.WindowStack.Add(new FloatMenu(options));
        }

        if (Active && Event.current.type == EventType.repaint && Drawer.IsDragging() && FindDrop(filteredBills, Event.current.mousePosition) is { } drop)
            DrawDrop(filteredBills, drop, width);
    }

    // Without bills, Nice Bill Tab's own layout starts with the recipes and draws no queue
    public static void DrawBarOverRecipes(
        ref float y,
        float width
    )
    {
        if (y > 0f || Drawer.SideBySideOn || !DefaultBills.Shown || TabBillsDrawer.LastSelTable == null)
            return;
        DefaultBillsUi.DrawButton(new Rect(Margin, y + 2f, width - 4f - Margin * 2f, BarHeight - 4f), TabBillsDrawer.LastSelTable);
        y += BarHeight;
    }

    private static void DrawDrop(
        List<Bill> shown,
        Drop drop,
        float width
    )
    {
        GUI.color = new Color(0.9f, 0.84f, 0.56f);
        if (drop.OnHeader && headers.TryGetValue(drop.Anchor, out var header))
            Widgets.DrawBox(header);
        else
        {
            var index = shown.IndexOf(drop.Anchor);
            var heights = Drawer.CardHeights();
            if (index >= 0 && index < heights.Count)
            {
                var line = heights[index].Item1 + (drop.After ? heights[index].Item2 : 0f) + Margin - 2f;
                GUI.DrawTexture(new Rect(Margin, line, width - 4f - Margin * 2f, 2f), BaseContent.WhiteTex);
            }
        }

        GUI.color = Color.white;
    }

    // ---- Cards ----

    // Before BillCards' prefix. __state: how much of the card's height is its group's header
    public static bool DrawBillPreview_Prefix(
        ref Rect recipePreviewRect,
        Bill bill,
        bool drawButtons,
        ref float __result,
        out float __state
    )
    {
        __state = 0f;
        if (drawButtons)
            headers.Remove(bill);
        if (!Active || !sectionOf.TryGetValue(bill, out var section))
            return true;
        // The copy under the mouse while dragging
        if (!drawButtons)
        {
            if (pressed == null)
                return true;
            DrawHeader(HeaderRect(recipePreviewRect), pressed, false);
            NiceBillTabTag.tagArea = Rect.zero;
            return false;
        }

        if (section.Bills[0] == bill)
        {
            var header = HeaderRect(recipePreviewRect);
            headers[bill] = header;
            DrawHeader(header, section, true);
            __state = HeaderSpace;
        }

        if (section.Collapsed)
        {
            __result = __state;
            __state = 0f;
            NiceBillTabTag.tagArea = Rect.zero;
            return false;
        }

        recipePreviewRect.y += __state;
        recipePreviewRect.xMin += Indent;
        return true;
    }

    public static void DrawBillPreview_Postfix(
        Rect recipePreviewRect,
        Bill bill,
        bool drawButtons,
        ref float __result,
        float __state
    )
    {
        __result += __state;
        // Both cards have shrunk the rect to what they drew
        if (drawButtons && Active && sectionOf.TryGetValue(bill, out var section) && !section.Collapsed)
            Widgets.DrawBoxSolid(new Rect(recipePreviewRect.x - Indent + 3f, recipePreviewRect.y - 1f, 3f, recipePreviewRect.height + 2f), StripeColor);
    }

    private static Rect HeaderRect(
        Rect card
    ) => new(card.x + Margin, card.y + Margin, card.width - Margin * 2f, HeaderHeight);

    private static void DrawHeader(
        Rect rect,
        Section section,
        bool live
    )
    {
        var over = live && Mouse.IsOver(rect);
        Widgets.DrawBoxSolid(rect, over ? HeaderOverColor : HeaderColor);
        GUI.DrawTexture(new Rect(rect.x + 3f, rect.y + 3f, 16f, 16f), section.Collapsed ? TexButton.Reveal : TexButton.Collapse);
        var right = rect.xMax - 4f;
        if (over)
        {
            var suspended = section.Bills.All(bill => bill.suspended);
            var button = new Rect(right - 18f, rect.y + 2f, 18f, 18f);
            TooltipHandler.TipRegion(button, (suspended ? "Ordo_BillThings_ResumeAll" : "Ordo_BillThings_SuspendAll").Translate());
            if (Widgets.ButtonImage(button, suspended ? Drawer.PlayIcon : Drawer.PauseIcon, Color.white, GenUI.SubtleMouseoverColor))
                SuspendAll(section, !suspended);
            right = button.x - 6f;
        }

        var bench = TabBillsDrawer.LastSelTable;
        var count = section.Bills.Count;
        var summary = count == 1 ? "Ordo_BillThings_GroupCountOne".Translate().ToString() : "Ordo_BillThings_GroupCount".Translate(count).ToString();
        var blocked = bench.Spawned ? section.Bills.Count(bill => BillState.Of(bill, bench).Kind == BillStateKind.Blocked) : 0;
        if (blocked > 0)
            summary += ", " + "Ordo_BillThings_GroupBlocked".Translate(blocked).Colorize(BlockedColor);
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight, false))
        {
            var width = Text.CalcSize(summary).x + 2f;
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Widgets.Label(new Rect(right - width, rect.y, width, rect.height), summary);
            right -= width + 6f;
        }

        GUI.color = Color.white;
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, false))
        {
            var name = new Rect(rect.x + 22f, rect.y, right - rect.x - 22f, rect.height);
            // It shortens a text with less than 13 to spare
            Widgets.Label(name, Text.ClampTextWithEllipsis(new Rect(name.x, name.y, name.width + 13f, name.height), section.Label));
        }

        if (!live)
            return;
        TooltipHandler.TipRegion(rect, (section.Group != null ? "Ordo_BillThings_GroupTip" : "Ordo_BillThings_GroupTipAuto").Translate(section.Label));
        var current = Event.current;
        if (over && current.type == EventType.mouseDown && current.button == 1)
        {
            current.Use();
            headerMenu = new FloatMenu(HeaderOptions(section));
            Find.WindowStack.Add(headerMenu);
        }
        else if (Widgets.ButtonInvisible(rect))
        {
            SetCollapsed(section, !section.Collapsed);
            (section.Collapsed ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
        }
    }

    private static void SetCollapsed(
        Section section,
        bool collapsed
    )
    {
        section.Collapsed = collapsed;
        if (section.Group != null)
        {
            section.Group.collapsed = collapsed;
            return;
        }

        var key = CollapseKey(TabBillsDrawer.LastSelTable, Settings.grouping, section.Key);
        if (collapsed)
            collapsedKinds.Add(key);
        else
            collapsedKinds.Remove(key);
    }

    // Opens the group a bill is in, so that it can be scrolled to
    public static void Reveal(
        Bill bill
    )
    {
        if (Active && sectionOf.TryGetValue(bill, out var section) && section.Collapsed)
            SetCollapsed(section, false);
    }

    private static void SuspendAll(
        Section section,
        bool suspend
    )
    {
        foreach (var bill in section.Members)
            bill.suspended = suspend;
        SoundDefOf.Click.PlayOneShotOnCamera();
    }

    // ---- Dropping ----

    public static bool HandleBillDrop_Prefix(
        List<Bill> filteredBills,
        Vector2 mousePosition
    )
    {
        if (!Active)
            return true;
        if (FindDrop(filteredBills, mousePosition) is { } drop)
        {
            Apply(TabBillsDrawer.LastSelTable.BillStack, filteredBills[Drawer.DraggedIndex()], pressed, drop);
            TabBillsDrawer.shouldRefreshFilter = true;
            // The cards are drawn next, in this same event
            Rebuild(filteredBills);
        }

        return false;
    }

    private static Drop? FindDrop(
        List<Bill> shown,
        Vector2 mouse
    )
    {
        var dragged = Drawer.DraggedIndex();
        var heights = Drawer.CardHeights();
        if (dragged < 0 || dragged >= shown.Count || heights.Count != shown.Count)
            return null;
        var over = -1;
        for (var i = 0; i < heights.Count && over < 0; i++)
        {
            if (mouse.y >= heights[i].Item1 && mouse.y < heights[i].Item1 + heights[i].Item2)
                over = i;
        }

        if (over < 0)
            over = mouse.y < heights[0].Item1 ? -1 : shown.Count;
        float? inHeader = over >= 0 && over < shown.Count && headers.TryGetValue(shown[over], out var header) && mouse.y < header.yMax ? mouse.y - header.y : null;
        return FindDrop(shown, dragged, pressed, over, inHeader, Settings.grouping);
    }

    // over: the card under the mouse, -1 above them all or shown.Count below. inHeader: how far down that card's group
    // header the mouse is, null when it's not on one.
    public static Drop? FindDrop(
        List<Bill> shown,
        int dragged,
        Section group,
        int over,
        float? inHeader,
        QueueGrouping grouping
    )
    {
        var mine = grouping == QueueGrouping.Mine;
        var bill = shown[dragged];
        if (over < 0 || over >= shown.Count)
        {
            var end = over < 0 ? shown[0] : shown[shown.Count - 1];
            // Already there, but it can still leave the group it's at the end of
            if (group == null ? end == bill && (!mine || BillGroups.Instance.Of(bill) == null) : group.Members.Contains(end))
                return null;
            return new Drop { Anchor = end, After = over >= 0, Joins = mine && group == null };
        }

        var target = shown[over];
        var section = sectionOf.GetValueOrDefault(target);
        var after = over > dragged;
        if (group != null)
        {
            // Groups go around each other, not into each other
            if (section == group || group.Members.Contains(target))
                return null;
            return new Drop { Anchor = section == null ? target : after ? section.Bills[section.Bills.Count - 1] : section.Bills[0], After = after };
        }

        if (mine && inHeader is { } depth && section != null)
        {
            if (depth < AboveHeader)
                return new Drop { Anchor = section.Bills[0], Joins = true };
            return section.Bills.Contains(bill) ? null : new Drop
            {
                Anchor = section.Collapsed ? section.Bills[section.Bills.Count - 1] : section.Bills[0],
                After = section.Collapsed,
                Joins = true,
                Group = section.Group,
                OnHeader = true,
            };
        }

        if (target == bill)
            return null;
        if (section is { Collapsed: true })
            return new Drop { Anchor = after ? section.Bills[section.Bills.Count - 1] : section.Bills[0], After = after };
        return new Drop { Anchor = target, After = after, Joins = mine, Group = section?.Group };
    }

    public static void Apply(
        BillStack stack,
        Bill bill,
        Section group,
        Drop drop
    )
    {
        BillGroups.Move(stack, group == null ? [bill] : group.Members, drop.Anchor, drop.After);
        if (drop.Joins)
            BillGroups.Instance.Join(drop.Group, bill);
    }

    // ---- Menus ----

    private static void DrawBar(
        Rect rect
    )
    {
        Widgets.DrawBoxSolid(rect, new Color(0.14f, 0.15f, 0.13f));
        Widgets.DrawHighlightIfMouseover(rect);
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, new Color(0.75f, 0.75f, 0.75f)))
            Widgets.Label(new Rect(rect.x + 6f, rect.y, rect.width - 24f, rect.height), Name(Settings.grouping));
        GUI.DrawTexture(new Rect(rect.xMax - 16f, rect.y + 3f, 12f, 12f), TexButton.Collapse);
        TooltipHandler.TipRegion(rect, "Ordo_BillThings_GroupingTip".Translate());
        if (Widgets.ButtonInvisible(rect))
            Find.WindowStack.Add(new FloatMenu(BarOptions()));
    }

    private static string Name(
        QueueGrouping grouping
    ) => ("Ordo_BillThings_Grouping_" + grouping).Translate();

    private static List<FloatMenuOption> BarOptions()
    {
        var bench = TabBillsDrawer.LastSelTable;
        var options = new List<FloatMenuOption>();
        foreach (var grouping in new[] { QueueGrouping.Mine, QueueGrouping.Product, QueueGrouping.Policy, QueueGrouping.None })
        {
            options.Add(grouping == Settings.grouping
                ? new FloatMenuOption(Name(grouping), () => { }, Widgets.CheckboxOnTex, Color.white)
                : new FloatMenuOption(Name(grouping), () => SetGrouping(grouping)));
        }

        var selected = SelectedBills(bench);
        if (selected.Count > 0)
            options.Add(new FloatMenuOption("Ordo_BillThings_NewGroupFromSelected".Translate(selected.Count), () => MakeGroup(selected)));
        AddPaste(options, bench);
        if (Settings.grouping is QueueGrouping.Product or QueueGrouping.Policy)
            options.Add(new FloatMenuOption("Ordo_BillThings_SortQueue".Translate(), () => Sort(bench, Settings.grouping)));
        var sections = sectionOf.Values.Distinct().ToList();
        if (sections.Any(section => !section.Collapsed))
            options.Add(new FloatMenuOption("Ordo_BillThings_CollapseAll".Translate(), () => sections.ForEach(section => SetCollapsed(section, true))));
        if (sections.Any(section => section.Collapsed))
            options.Add(new FloatMenuOption("Ordo_BillThings_ExpandAll".Translate(), () => sections.ForEach(section => SetCollapsed(section, false))));
        return options;
    }

    private static List<Bill> SelectedBills(
        Building_WorkTable bench
    )
    {
        var selected = new List<Bill>();
        foreach (var selection in TabBillsDrawer.Selections)
        {
            if (selection.SelectedBill is { } bill && bench.BillStack.Bills.Contains(bill) && !selected.Contains(bill))
                selected.Add(bill);
        }

        return selected;
    }

    private static void MakeGroup(
        List<Bill> bills
    )
    {
        SetGrouping(QueueGrouping.Mine);
        var group = BillGroups.Instance.Make("Ordo_BillThings_NewGroupName".Translate(), bills);
        TabBillsDrawer.shouldRefreshFilter = true;
        Find.WindowStack.Add(new Dialog_RenameBillGroup(group));
    }

    private static void AddPaste(
        List<FloatMenuOption> options,
        Building_WorkTable bench
    )
    {
        if (BillGroups.CopiedName is not { } name)
            return;
        var count = BillGroups.CopiedFor(bench).Count;
        options.Add(count == 0
            ? new FloatMenuOption("Ordo_BillThings_PasteGroupNone".Translate(name), null)
            : new FloatMenuOption("Ordo_BillThings_PasteGroup".Translate(name, count), () =>
            {
                SetGrouping(QueueGrouping.Mine);
                BillGroups.Instance.Paste(bench);
                TabBillsDrawer.shouldRefreshFilter = true;
                if (count < BillGroups.CopiedCount)
                    Messages.Message("Ordo_BillThings_PasteSkipped".Translate(BillGroups.CopiedCount - count), MessageTypeDefOf.NeutralEvent, false);
            }));
    }

    private static List<FloatMenuOption> BillOptions(
        Bill bill
    )
    {
        var groups = BillGroups.Instance;
        var selected = SelectedBills(TabBillsDrawer.LastSelTable);
        var several = selected.Count > 1 && selected.Contains(bill);
        var bills = several ? selected : [bill];
        var options = new List<FloatMenuOption>
        {
            several
                ? new FloatMenuOption("Ordo_BillThings_NewGroupFromSelected".Translate(selected.Count), () => MakeGroup(bills))
                : new FloatMenuOption("Ordo_BillThings_NewGroup".Translate(), () => MakeGroup(bills)),
        };
        var own = groups.Of(bill);
        foreach (var group in groups.On(bill.billStack).Where(group => group != own))
        {
            options.Add(new FloatMenuOption("Ordo_BillThings_AddToGroup".Translate(group.name), () =>
            {
                SetGrouping(QueueGrouping.Mine);
                foreach (var added in bills)
                    groups.Add(group, added);
                TabBillsDrawer.shouldRefreshFilter = true;
            }));
        }

        if (own != null)
        {
            options.Add(new FloatMenuOption("Ordo_BillThings_LeaveGroup".Translate(own.name), () =>
            {
                groups.Leave(bill);
                TabBillsDrawer.shouldRefreshFilter = true;
            }));
        }

        AddPaste(options, TabBillsDrawer.LastSelTable);
        return options;
    }

    private static List<FloatMenuOption> HeaderOptions(
        Section section
    )
    {
        var groups = BillGroups.Instance;
        var group = section.Group;
        var bills = section.Members;
        var options = new List<FloatMenuOption>
        {
            group != null
                ? new FloatMenuOption("Ordo_BillThings_RenameGroup".Translate(), () => Find.WindowStack.Add(new Dialog_RenameBillGroup(group)))
                : new FloatMenuOption("Ordo_BillThings_KeepAsGroup".Translate(), () =>
                {
                    groups.Make(section.Label, bills);
                    SetGrouping(QueueGrouping.Mine);
                }),
        };
        if (bills.Any(bill => !bill.suspended))
            options.Add(new FloatMenuOption("Ordo_BillThings_SuspendAll".Translate(), () => SuspendAll(section, true)));
        if (bills.Any(bill => bill.suspended))
            options.Add(new FloatMenuOption("Ordo_BillThings_ResumeAll".Translate(), () => SuspendAll(section, false)));
        options.Add(new FloatMenuOption("Ordo_BillThings_CopyGroup".Translate(), () =>
        {
            BillGroups.Copy(section.Label, bills);
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }));
        AddPaste(options, TabBillsDrawer.LastSelTable);
        options.Add(new FloatMenuOption("Ordo_BillThings_GroupPolicy".Translate(), () => Find.WindowStack.Add(new FloatMenu(PolicyOptions(bills)))));
        if (group != null)
        {
            if (section.Bills.Count < bills.Count)
            {
                options.Add(new FloatMenuOption("Ordo_BillThings_GatherGroup".Translate(), () =>
                {
                    groups.Gather(group);
                    TabBillsDrawer.shouldRefreshFilter = true;
                }));
            }

            options.Add(new FloatMenuOption("Ordo_BillThings_Ungroup".Translate(), () => groups.Ungroup(group)));
        }

        options.Add(new FloatMenuOption("Ordo_BillThings_DeleteGroup".Translate(), () => Find.WindowStack.Add(
            Dialog_MessageBox.CreateConfirmation("Ordo_BillThings_DeleteGroupConfirm".Translate(section.Label, bills.Count), () => DeleteAll(bills), true))));
        return options;
    }

    private static List<FloatMenuOption> PolicyOptions(
        List<Bill> bills
    )
    {
        var policies = CraftingPolicies.Instance;
        var options = new List<FloatMenuOption> { new("Ordo_BillThings_NoPolicyOption".Translate(), () => Give(null)) };
        options.AddRange(policies.All.OrderBy(policy => policy.label).Select(policy => new FloatMenuOption(policy.label, () => Give(policy))));
        return options;

        void Give(
            CraftingPolicy policy
        )
        {
            foreach (var bill in bills.OfType<Bill_Production>())
                policies.Assign(bill, policy);
        }
    }

    private static void DeleteAll(
        List<Bill> bills
    )
    {
        if (TabBillsDrawer.Selections.Any(selection => bills.Contains(selection.SelectedBill)))
            TabBillsDrawer.SelectBill(null);
        foreach (var bill in bills.Where(bill => !bill.deleted))
            bill.billStack.Delete(bill);
        TabBillsDrawer.shouldRefreshFilter = true;
    }
}
