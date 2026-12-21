using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.DrugPolicyUi;

// The drug policy window's list, drawn in place of the game's: each group as one row of settings that apply to all its
// members, which open below it to be switched on and off, dragged into order or taken out; then every drug not in a group,
// drawn as the game draws it, with a button to put it in one.
[StaticConstructorOnStartup]
public static class PolicyWindow
{
    private enum RowKind
    {
        Group,
        Member,
        Section,
        Single
    }

    private readonly struct Row(
        RowKind kind,
        DrugGroup group = null,
        DrugPolicyEntry entry = null
    )
    {
        public readonly RowKind kind = kind;
        public readonly DrugGroup group = group;
        public readonly DrugPolicyEntry entry = entry;
    }

    // Column widths, the game's columns plus Tolerance
    public readonly struct Columns
    {
        public const float Handle = 24f;
        public const float Icon = 27f;
        public const float Check = 36f;

        public readonly float name;
        public readonly float inventory;
        public readonly float frequency;
        public readonly float mood;
        public readonly float joy;
        public readonly float tolerance;

        public Columns(
            float width
        )
        {
            var flexible = width - Handle - Icon - 3f * Check;
            name = flexible * 0.22f;
            inventory = flexible * 0.09f;
            frequency = flexible * 0.27f;
            mood = flexible * 0.13f;
            joy = flexible * 0.13f;
            tolerance = flexible * 0.16f;
        }

        public float NameX => Handle + Icon;
        public float InventoryX => NameX + name;
        public float AddictionX => InventoryX + inventory;
        public float JoyCheckX => AddictionX + Check;
        public float ScheduledX => JoyCheckX + Check;
        public float FrequencyX => ScheduledX + Check;
        public float MoodX => FrequencyX + frequency;
        public float JoyX => MoodX + mood;
        public float ToleranceX => JoyX + joy;
    }

    public const float RowHeight = 35f;
    private const float HeaderHeight = 36f;
    private const float ToolbarHeight = 30f;
    private const float MemberIndent = 12f;
    private const float SmallButton = 18f;

    private static readonly Texture2D IconForAddiction = ContentFinder<Texture2D>.Get("UI/Icons/DrugPolicy/Addiction");
    private static readonly Texture2D IconForJoy = ContentFinder<Texture2D>.Get("UI/Icons/DrugPolicy/Joy");
    private static readonly Texture2D IconScheduled = ContentFinder<Texture2D>.Get("UI/Icons/DrugPolicy/Schedule");

    private static readonly QuickSearchWidget search = new();
    private static readonly HashSet<string> expanded = new();
    private static readonly List<Row> rows = new();
    private static readonly Dictionary<DrugGroup, int> reorderGroups = new();

    // What the rows were built for
    private static DrugPolicy builtFor;
    private static int builtVersion = -1;
    private static bool rowsDirty = true;

    public static IReadOnlyList<(string kind, string label)> RowsForTest =>
        rows.Select(row => (row.kind.ToString(), row.kind == RowKind.Group ? row.group.id : row.entry?.drug.defName)).ToList();

    public static void MarkDirty() => rowsDirty = true;

    public static void SetExpanded(
        DrugGroup group,
        bool open
    )
    {
        if (open)
            expanded.Add(group.id);
        else
            expanded.Remove(group.id);
        rowsDirty = true;
    }

    // Dialog_ManageDrugPolicies.DoContentsRect
    public static bool DoContentsRect_Prefix(
        Dialog_ManageDrugPolicies __instance,
        Rect rect,
        ref Vector2 ___scrollPosition
    )
    {
        var policy = __instance.SelectedPolicy;
        if (policy == null)
            return true;
        Draw(policy, rect, ref ___scrollPosition);
        return false;
    }

    public static void Draw(
        DrugPolicy policy,
        Rect rect,
        ref Vector2 scrollPosition
    )
    {
        var header = new Rect(rect.x, rect.y - HeaderHeight, rect.width - 16f, HeaderHeight);
        DrawColumnLabels(header, new Columns(header.width));

        var toolbar = new Rect(rect.x, rect.yMax - ToolbarHeight, rect.width, ToolbarHeight);
        DrawToolbar(toolbar, policy);

        if (rowsDirty || builtFor != policy || builtVersion != DrugGroups.Version)
            BuildRows(policy);

        var area = rect;
        area.yMax = toolbar.y - 4f;
        Widgets.DrawMenuSection(area);
        var outRect = area.ContractedBy(1f);
        var viewRect = new Rect(0f, 0f, outRect.width, rows.Count * RowHeight);
        Widgets.AdjustRectsForScrollView(area, ref outRect, ref viewRect);
        Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);

        var columns = new Columns(viewRect.width);
        var top = scrollPosition.y - RowHeight;
        var bottom = scrollPosition.y + outRect.height;
        DrugGroup reorderingGroup = null;
        List<ThingDef> reorderingShown = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var rowRect = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);

            // Each group's members are one reorderable group, registered in every repaint whether or not they're on screen
            if (row.kind == RowKind.Member)
            {
                if (row.group != reorderingGroup)
                {
                    reorderingGroup = row.group;
                    reorderingShown = rows.Where(other => other.kind == RowKind.Member && other.group == row.group).Select(other => other.entry.drug).ToList();
                    var group = row.group;
                    var shown = reorderingShown;
                    if (Event.current.type == EventType.Repaint)
                    {
                        reorderGroups[group] = ReorderableWidget.NewGroup((from, to) => Reorder(group, shown, from, to), ReorderableDirection.Vertical,
                            new Rect(0f, rowRect.y, viewRect.width, shown.Count * RowHeight));
                    }
                }

                var handle = new Rect(rowRect.x + MemberIndent, rowRect.y, Columns.Handle, rowRect.height);
                if (reorderGroups.TryGetValue(row.group, out var id) && (Event.current.type != EventType.MouseDown || Mouse.IsOver(handle)))
                    ReorderableWidget.Reorderable(id, rowRect);
            }
            else
            {
                reorderingGroup = null;
            }

            if (rowRect.yMax < top || rowRect.y > bottom)
                continue;
            switch (row.kind)
            {
                case RowKind.Group:
                    DrawGroupRow(rowRect, columns, policy, row.group);
                    break;
                case RowKind.Member:
                    DrawMemberRow(rowRect, columns, policy, row.group, row.entry);
                    break;
                case RowKind.Section:
                    DrawSection(rowRect);
                    break;
                case RowKind.Single:
                    DrawSingleRow(rowRect, columns, row.entry, i);
                    break;
            }
        }

        Widgets.EndScrollView();
    }

    public static void BuildRows(
        DrugPolicy policy
    )
    {
        rows.Clear();
        builtFor = policy;
        builtVersion = DrugGroups.Version;
        rowsDirty = false;
        var filter = search.filter;
        var entries = PolicyGroups.Entries(policy);

        foreach (var group in DrugGroups.All)
        {
            var present = group.members.Where(entries.ContainsKey).ToList();
            if (present.Count == 0 && !group.Custom)
                continue;
            var groupMatches = !filter.Active || filter.Matches(group.label);
            var matching = groupMatches ? present : present.Where(drug => filter.Matches(drug)).ToList();
            if (!groupMatches && matching.Count == 0)
                continue;
            rows.Add(new Row(RowKind.Group, group));
            if (expanded.Contains(group.id) || (filter.Active && !groupMatches))
            {
                foreach (var drug in matching)
                    rows.Add(new Row(RowKind.Member, group, entries[drug]));
            }
        }

        var singles = new List<Row>();
        for (var i = 0; i < policy.Count; i++)
        {
            var entry = policy[i];
            if (entry?.drug != null && DrugGroups.GroupOf(entry.drug) == null && (!filter.Active || filter.Matches(entry.drug)))
                singles.Add(new Row(RowKind.Single, entry: entry));
        }

        if (singles.Count > 0 && rows.Count > 0)
            rows.Add(new Row(RowKind.Section));
        rows.AddRange(singles);
        search.noResultsMatched = filter.Active && rows.Count == 0;
    }

    public static void Reorder(
        DrugGroup group,
        List<ThingDef> shown,
        int from,
        int to
    )
    {
        var order = new List<ThingDef>(shown);
        var drug = order[from];
        order.RemoveAt(from);
        order.Insert(from < to ? to - 1 : to, drug);
        // Members hidden by the search keep their places: the shown ones take the slots the shown ones had
        var slots = group.members.Select((member, index) => (member, index)).Where(pair => shown.Contains(pair.member)).Select(pair => pair.index).ToList();
        var members = new List<ThingDef>(group.members);
        for (var i = 0; i < slots.Count; i++)
            members[slots[i]] = order[i];
        DrugGroups.Reorder(group, members);
    }

    private static void DrawColumnLabels(
        Rect rect,
        Columns columns
    )
    {
        using (new TextBlock(TextAnchor.LowerCenter))
        {
            Label(new Rect(rect.x + 4f, rect.y, columns.NameX + columns.name - 4f, rect.height), "DrugColumnLabel", "DrugNameColumnDesc");
            Label(new Rect(rect.x + columns.InventoryX, rect.y, columns.inventory, rect.height), "TakeToInventoryColumnLabel",
                "Ordo_DrugPolicyUi_TakeToInventoryDesc");
            Icon(rect.x + columns.AddictionX, IconForAddiction, "DrugUsageTipForAddiction");
            Icon(rect.x + columns.JoyCheckX, IconForJoy, "DrugUsageTipForJoy");
            Icon(rect.x + columns.ScheduledX, IconScheduled, "DrugUsageTipScheduled");
            Label(new Rect(rect.x + columns.FrequencyX, rect.y, columns.frequency, rect.height), "FrequencyColumnLabel", "Ordo_DrugPolicyUi_FrequencyDesc");
            Label(new Rect(rect.x + columns.MoodX, rect.y, columns.mood, rect.height), "MoodThresholdColumnLabel", "MoodThresholdColumnDesc");
            Label(new Rect(rect.x + columns.JoyX, rect.y, columns.joy, rect.height), "JoyThresholdColumnLabel", "JoyThresholdColumnDesc");
            Label(new Rect(rect.x + columns.ToleranceX, rect.y, columns.tolerance, rect.height), "Ordo_DrugPolicyUi_ToleranceColumn",
                "Ordo_DrugPolicyUi_ToleranceDesc");
        }

        return;

        void Label(
            Rect labelRect,
            string key,
            string tip
        )
        {
            Widgets.Label(labelRect, key.Translate());
            TooltipHandler.TipRegionByKey(labelRect, tip);
        }

        void Icon(
            float x,
            Texture2D texture,
            string tip
        )
        {
            var iconRect = new Rect(x, rect.yMax - 24f, 24f, 24f);
            GUI.DrawTexture(iconRect, texture);
            TooltipHandler.TipRegionByKey(iconRect, tip);
        }
    }

    private static void DrawToolbar(
        Rect rect,
        DrugPolicy policy
    )
    {
        var searchRect = new Rect(rect.x, rect.y + (rect.height - QuickSearchWidget.WidgetHeight) / 2f, 220f, QuickSearchWidget.WidgetHeight);
        search.OnGUI(searchRect, MarkDirty);

        var anyClosed = DrugGroups.All.Any(group => !expanded.Contains(group.id));
        var toggleRect = new Rect(searchRect.xMax + 10f, rect.y, 130f, rect.height);
        if (Widgets.ButtonText(toggleRect, (anyClosed ? "Ordo_DrugPolicyUi_ExpandAll" : "Ordo_DrugPolicyUi_CollapseAll").Translate()))
        {
            foreach (var group in DrugGroups.All)
                SetExpanded(group, anyClosed);
        }

        var newRect = new Rect(toggleRect.xMax + 10f, rect.y, 130f, rect.height);
        TooltipHandler.TipRegionByKey(newRect, "Ordo_DrugPolicyUi_NewGroupDesc");
        if (Widgets.ButtonText(newRect, "Ordo_DrugPolicyUi_NewGroup".Translate()))
            NewGroup(null);
    }

    // Makes a group, optionally with a first member, and opens it to be named
    private static void NewGroup(
        ThingDef firstMember
    )
    {
        var group = DrugGroups.Create("Ordo_DrugPolicyUi_NewGroupLabel".Translate(), firstMember);
        SetExpanded(group, true);
        Find.WindowStack.Add(new Dialog_RenameDrugGroup(group));
    }

    private static void DrawGroupRow(
        Rect rect,
        Columns columns,
        DrugPolicy policy,
        DrugGroup group
    )
    {
        var settings = PolicyGroups.For(policy, group);
        var before = settings.State;
        Widgets.DrawLightHighlight(rect);

        var open = expanded.Contains(group.id);
        var toggle = new Rect(rect.x, rect.y, columns.NameX + columns.name, rect.height);
        GUI.DrawTexture(new Rect(rect.x + (Columns.Handle - SmallButton) / 2f, rect.y + (rect.height - SmallButton) / 2f, SmallButton, SmallButton),
            open ? TexButton.Collapse : TexButton.Reveal);
        var lead = group.members.FirstOrDefault();
        if (lead != null)
            Widgets.ThingIcon(new Rect(rect.x + Columns.Handle + 2f, rect.y + (rect.height - Columns.Icon + 4f) / 2f, Columns.Icon - 4f, Columns.Icon - 4f), lead);

        var hovered = Mouse.IsOver(rect);
        var buttonsWidth = hovered ? 2f * (SmallButton + 4f) : 0f;
        var nameRect = new Rect(rect.x + columns.NameX, rect.y, columns.name - buttonsWidth, rect.height);
        using (new TextBlock(TextAnchor.MiddleLeft))
            Widgets.LabelEllipses(nameRect.ContractedBy(4f, 0f), $"{group.LabelCap} {$"({group.members.Count})".Colorize(ColoredText.SubtleGrayColor)}");

        if (hovered)
        {
            var renameRect = new Rect(nameRect.xMax, rect.y + (rect.height - SmallButton) / 2f, SmallButton, SmallButton);
            var deleteRect = new Rect(renameRect.xMax + 4f, renameRect.y, SmallButton, SmallButton);
            TooltipHandler.TipRegionByKey(renameRect, "Ordo_DrugPolicyUi_RenameGroup");
            TooltipHandler.TipRegionByKey(deleteRect, group.Custom ? "Ordo_DrugPolicyUi_DeleteGroup" : "Ordo_DrugPolicyUi_DeleteReadyGroup");
            if (Widgets.ButtonImage(renameRect, TexUI.RenameTex))
                Find.WindowStack.Add(new Dialog_RenameDrugGroup(group));
            else if (Widgets.ButtonImage(deleteRect, TexButton.Delete))
                ConfirmDelete(group);
        }

        var clickRect = toggle;
        clickRect.xMax = nameRect.xMax;
        if (Mouse.IsOver(clickRect))
            TooltipHandler.TipRegion(clickRect, () => GroupTip(group, settings), group.id.GetHashCode());
        if (Widgets.ButtonInvisible(clickRect))
        {
            SetExpanded(group, !open);
            (open ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
        }

        Widgets.TextFieldNumeric(new Rect(rect.x + columns.InventoryX, rect.y, columns.inventory, rect.height).ContractedBy(4f), ref settings.takeToInventory,
            ref settings.takeToInventoryBuffer, 0f, lead == null ? 0f : PawnUtility.GetMaxAllowedToPickUp(lead));
        if (group.AnyAddictive)
            Widgets.Checkbox(rect.x + columns.AddictionX, rect.y + 2f, ref settings.allowedForAddiction, 24f, paintable: true);
        if (group.AnyForJoy)
            Widgets.Checkbox(rect.x + columns.JoyCheckX, rect.y + 2f, ref settings.allowedForJoy, 24f, paintable: true);
        Widgets.Checkbox(rect.x + columns.ScheduledX, rect.y + 2f, ref settings.allowScheduled, 24f, paintable: true);
        if (settings.allowScheduled)
            DrawScheduleSliders(rect, columns, settings);
        if (group.AnyBuildsTolerance && (settings.allowScheduled || settings.allowedForJoy))
        {
            settings.onlyIfToleranceBelow = Widgets.HorizontalSlider(new Rect(rect.x + columns.ToleranceX, rect.y + 2f, columns.tolerance, rect.height).ContractedBy(4f),
                settings.onlyIfToleranceBelow, 0.01f, 1f, true, ThresholdLabel(settings.onlyIfToleranceBelow));
        }

        if (!settings.State.Equals(before))
            PolicyGroups.Sync(policy, group);
    }

    private static void DrawScheduleSliders(
        Rect rect,
        Columns columns,
        GroupSettings settings
    )
    {
        settings.daysFrequency = Widgets.FrequencyHorizontalSlider(new Rect(rect.x + columns.FrequencyX, rect.y + 2f, columns.frequency, rect.height).ContractedBy(4f),
            settings.daysFrequency, 0.1f, 25f, true);
        settings.onlyIfMoodBelow = Widgets.HorizontalSlider(new Rect(rect.x + columns.MoodX, rect.y + 2f, columns.mood, rect.height).ContractedBy(4f),
            settings.onlyIfMoodBelow, 0.01f, 1f, true, ThresholdLabel(settings.onlyIfMoodBelow));
        settings.onlyIfJoyBelow = Widgets.HorizontalSlider(new Rect(rect.x + columns.JoyX, rect.y + 2f, columns.joy, rect.height).ContractedBy(4f),
            settings.onlyIfJoyBelow, 0.01f, 1f, true, ThresholdLabel(settings.onlyIfJoyBelow));
    }

    private static string ThresholdLabel(
        float value
    ) => value < 1f ? value.ToStringPercent() : "NoDrugUseRequirement".Translate().ToString();

    private static string GroupTip(
        DrugGroup group,
        GroupSettings settings
    )
    {
        var members = group.members.Select(drug => "  - " + (settings.Enabled(drug)
            ? drug.LabelCap.ToString()
            : $"{drug.LabelCap} ({"Ordo_DrugPolicyUi_Off".Translate()})".Colorize(ColoredText.SubtleGrayColor)));
        return "Ordo_DrugPolicyUi_GroupTip".Translate(group.LabelCap, string.Join("\n", members));
    }

    private static void ConfirmDelete(
        DrugGroup group
    )
    {
        var text = (group.Custom ? "Ordo_DrugPolicyUi_DeleteGroupConfirm" : "Ordo_DrugPolicyUi_DeleteReadyGroupConfirm").Translate(group.LabelCap);
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () => DrugGroups.Delete(group), destructive: true));
    }

    private static void DrawMemberRow(
        Rect rect,
        Columns columns,
        DrugPolicy policy,
        DrugGroup group,
        DrugPolicyEntry entry
    )
    {
        var settings = PolicyGroups.For(policy, group);
        var drug = entry.drug;
        var enabled = settings.Enabled(drug);
        var x = rect.x + MemberIndent;

        var handle = new Rect(x, rect.y, Columns.Handle, rect.height);
        if (Mouse.IsOver(handle))
            Widgets.DrawHighlight(handle);
        GUI.DrawTexture(new Rect(handle.x + (handle.width - SmallButton) / 2f, handle.y + (handle.height - SmallButton) / 2f, SmallButton, SmallButton),
            TexButton.DragHash);
        TooltipHandler.TipRegionByKey(handle, "Ordo_DrugPolicyUi_DragTip");

        using (new TextBlock(enabled ? Color.white : Color.gray))
        {
            Widgets.ThingIcon(new Rect(x + Columns.Handle + 2f, rect.y + (rect.height - Columns.Icon + 4f) / 2f, Columns.Icon - 4f, Columns.Icon - 4f), drug);
            var label = drug.LabelCap.ToString();
            var nameRect = new Rect(rect.x + columns.NameX + MemberIndent, rect.y, columns.name - MemberIndent, rect.height);
            using (new TextBlock(TextAnchor.MiddleLeft))
                Widgets.LabelEllipses(nameRect.ContractedBy(4f, 0f), label);
            var infoX = Mathf.Min(nameRect.x + 4f + Text.CalcSize(label).x + 4f, nameRect.xMax - 16f);
            Widgets.InfoCardButton(new Rect(infoX, rect.y + (rect.height - 16f) / 2f, 16f, 16f), drug);
        }

        var wasEnabled = enabled;
        Widgets.Checkbox(rect.x + columns.ScheduledX, rect.y + 2f, ref enabled, 24f, paintable: true);
        TooltipHandler.TipRegionByKey(new Rect(rect.x + columns.ScheduledX, rect.y, 24f, rect.height), "Ordo_DrugPolicyUi_MemberEnabledTip");
        if (enabled != wasEnabled)
        {
            settings.SetEnabled(drug, enabled);
            PolicyGroups.Sync(policy, group);
        }

        using (new TextBlock(TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
        {
            var note = enabled ? "Ordo_DrugPolicyUi_UsesGroupSettings" : "Ordo_DrugPolicyUi_MemberOff";
            Widgets.Label(new Rect(rect.x + columns.FrequencyX + 4f, rect.y, columns.frequency + columns.mood, rect.height), note.Translate());
        }

        var removeRect = new Rect(rect.xMax - SmallButton - 6f, rect.y + (rect.height - SmallButton) / 2f, SmallButton, SmallButton);
        TooltipHandler.TipRegionByKey(removeRect, "Ordo_DrugPolicyUi_RemoveMember");
        if (Widgets.ButtonImage(removeRect, TexButton.Delete, Color.gray))
            DrugGroups.Remove(drug);
    }

    private static void DrawSection(
        Rect rect
    )
    {
        Widgets.DrawLineHorizontal(rect.x, rect.y + 4f, rect.width, Widgets.SeparatorLineColor);
        using (new TextBlock(TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
            Widgets.Label(new Rect(rect.x + Columns.Handle + 4f, rect.y + 4f, rect.width, rect.height - 4f), "Ordo_DrugPolicyUi_Ungrouped".Translate());
    }

    // As Dialog_ManageDrugPolicies.DoEntryRow, in these columns, with a button to add the drug to a group
    private static void DrawSingleRow(
        Rect rect,
        Columns columns,
        DrugPolicyEntry entry,
        int index
    )
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(rect);
        var drug = entry.drug;

        var addRect = new Rect(rect.x + (Columns.Handle - SmallButton) / 2f, rect.y + (rect.height - SmallButton) / 2f, SmallButton, SmallButton);
        TooltipHandler.TipRegionByKey(addRect, "Ordo_DrugPolicyUi_AddToGroup");
        if (Widgets.ButtonImage(addRect, TexButton.Plus, Color.gray))
            Find.WindowStack.Add(new FloatMenu(AddToGroupOptions(drug)));

        Widgets.ThingIcon(new Rect(rect.x + Columns.Handle + 2f, rect.y + (rect.height - Columns.Icon + 4f) / 2f, Columns.Icon - 4f, Columns.Icon - 4f), drug);
        var label = drug.LabelCap.ToString();
        var nameRect = new Rect(rect.x + columns.NameX, rect.y, columns.name, rect.height);
        using (new TextBlock(TextAnchor.MiddleLeft))
            Widgets.LabelEllipses(nameRect.ContractedBy(4f, 0f), label);
        Widgets.InfoCardButton(new Rect(Mathf.Min(nameRect.x + 4f + Text.CalcSize(label).x + 4f, nameRect.xMax - 16f), rect.y + (rect.height - 16f) / 2f, 16f, 16f),
            drug);

        Widgets.TextFieldNumeric(new Rect(rect.x + columns.InventoryX, rect.y, columns.inventory, rect.height).ContractedBy(4f), ref entry.takeToInventory,
            ref entry.takeToInventoryTempBuffer, 0f, PawnUtility.GetMaxAllowedToPickUp(drug));
        if (drug.IsAddictiveDrug)
            Widgets.Checkbox(rect.x + columns.AddictionX, rect.y + 2f, ref entry.allowedForAddiction, 24f, paintable: true);
        if (drug.IsPleasureDrug)
            Widgets.Checkbox(rect.x + columns.JoyCheckX, rect.y + 2f, ref entry.allowedForJoy, 24f, paintable: true);
        Widgets.Checkbox(rect.x + columns.ScheduledX, rect.y + 2f, ref entry.allowScheduled, 24f, paintable: true);
        if (entry.allowScheduled)
        {
            entry.daysFrequency = Widgets.FrequencyHorizontalSlider(new Rect(rect.x + columns.FrequencyX, rect.y + 2f, columns.frequency, rect.height).ContractedBy(4f),
                entry.daysFrequency, 0.1f, 25f, true);
            entry.onlyIfMoodBelow = Widgets.HorizontalSlider(new Rect(rect.x + columns.MoodX, rect.y + 2f, columns.mood, rect.height).ContractedBy(4f),
                entry.onlyIfMoodBelow, 0.01f, 1f, true, ThresholdLabel(entry.onlyIfMoodBelow));
            entry.onlyIfJoyBelow = Widgets.HorizontalSlider(new Rect(rect.x + columns.JoyX, rect.y + 2f, columns.joy, rect.height).ContractedBy(4f),
                entry.onlyIfJoyBelow, 0.01f, 1f, true, ThresholdLabel(entry.onlyIfJoyBelow));
        }
    }

    public static List<FloatMenuOption> AddToGroupOptions(
        ThingDef drug
    )
    {
        // Only groups this game shows: a ready-made group with none of its drugs loaded stays out of the way
        var options = DrugGroups.All
            .Where(group => group.members.Count > 0 || group.Custom)
            .Select(group => new FloatMenuOption(group.LabelCap, () =>
            {
                DrugGroups.Add(group, drug);
                SetExpanded(group, true);
            }, group.members.FirstOrDefault()))
            .ToList();
        options.Add(new FloatMenuOption("Ordo_DrugPolicyUi_NewGroupWith".Translate(drug.label), () => NewGroup(drug)));
        return options;
    }
}

public class Dialog_RenameDrugGroup(
    DrugGroup group
) : Dialog_Rename<DrugGroup>(group);
