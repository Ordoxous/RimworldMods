using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Ordo.TabGroups;

// A group's button: always shows the group's name, and a click (left or right) lists its members. Members are hidden
// from the bar by the Visible postfix but keep their hotkeys, since MainButtonsRoot checks every button's hotkey whether
// it's visible or not.
public class MainButtonWorker_TabGroup : MainButtonWorker
{
    public override bool Visible => base.Visible && TabGroups.Members(def).Any(TabGroups.WouldShow);

    public override bool Disabled => TabGroups.ShownMembers(def).All(member => member.Worker.Disabled);

    // Research's progress bar, when Research is in the group
    public override float ButtonBarPercent =>
        TabGroups.ShownMembers(def).Select(member => member.Worker.ButtonBarPercent).DefaultIfEmpty(0f).Max();

    public override void Activate() => OpenMenu();

    public override void InterfaceTryActivate() => OpenMenu();

    // The member whose tab is open, or World while the world is shown, since it isn't a tab window
    public MainButtonDef OpenMember()
    {
        var open = Find.MainTabsRoot.OpenTab;
        if (open != null && TabGroups.GroupFor(open) == def)
            return open;
        if (WorldRendererUtility.WorldSelected && TabGroups.GroupFor(MainButtonDefOf.World) == def)
            return MainButtonDefOf.World;
        return null;
    }

    // A group with more members than this gets a search box on its menu
    public const int SearchFrom = 10;

    public void OpenMenu()
    {
        var open = OpenMember();
        var options = TabGroups.ShownMembers(def)
            .Select(member =>
            {
                var label = member.LabelCap.ToString();
                if (member.hotKey != null && member.hotKey.MainKey != KeyCode.None)
                    label += $" ({member.hotKey.MainKeyLabel})";
                if (member == open)
                    label = label.Colorize(ColorLibrary.Yellow);
                // Shift-click moves the member instead of opening it
                var option = new FloatMenuOption(label, () =>
                {
                    if (Event.current is { shift: true })
                        OpenMoveMenu(member);
                    else
                        member.Worker.InterfaceTryActivate();
                }, member.Icon, Color.white);
                if (member.Worker.Disabled)
                    option.Disabled = true;
                return option;
            })
            .ToList();
        if (options.Count == 0)
            return;
        Find.WindowStack.Add(options.Count > SearchFrom ? new SearchableFloatMenu(options) : new FloatMenu(options));
    }

    // Where a member can go from its group's menu: back onto the bar, or into any other group
    public static List<FloatMenuOption> MoveOptions(
        MainButtonDef member
    )
    {
        var current = TabGroups.GroupFor(member);
        var options = new List<FloatMenuOption>();
        if (current != null)
            options.Add(new FloatMenuOption("Ordo_TabGroups_None".Translate(), () => TabGroupsMod.Assign(member, null)));
        options.AddRange(TabGroups.Groups
            .Where(group => group != current)
            .Select(group => new FloatMenuOption(group.LabelCap, () => TabGroupsMod.Assign(member, group))));
        return options;
    }

    public static void OpenMoveMenu(
        MainButtonDef member
    )
    {
        var options = MoveOptions(member);
        if (options.Count > 0)
            Find.WindowStack.Add(new FloatMenu(options, "Ordo_TabGroups_MoveTitle".Translate(member.LabelCap), false));
    }

    public override void DoButton(
        Rect rect
    )
    {
        if (Disabled)
        {
            Widgets.DrawAtlas(rect, Widgets.ButtonSubtleAtlas);
            if (Event.current.type == EventType.mouseDown && Mouse.IsOver(rect))
                Event.current.Use();
            return;
        }

        // Right-click too, so it doesn't fall through to MainTabsRoot, which would open the Architect tab
        if (Event.current.type == EventType.mouseDown && Event.current.button == 1 && Mouse.IsOver(rect))
        {
            Event.current.Use();
            OpenMenu();
        }

        Text.Font = GameFont.Small;
        var label = def.LabelCap.ToString();
        if (def.LabelCapWidth > rect.width - 2f)
            label = def.ShortenedLabelCap;
        var textLeftMargin = def.LabelCapWidth > 0.85f * rect.width - 1f ? 2f : -1f;
        if (Widgets.ButtonTextSubtle(rect, label, ButtonBarPercent, textLeftMargin, SoundDefOf.Mouseover_Category, highlight: OpenMember() != null))
            OpenMenu();

        if (Find.MainTabsRoot.OpenTab != def && !Find.WindowStack.NonImmediateDialogWindowOpen)
            UIHighlighter.HighlightOpportunity(rect, def.cachedHighlightTagClosed);
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, Tooltip());
    }

    private string Tooltip()
    {
        var tip = new StringBuilder();
        tip.AppendLine(def.LabelCap.Colorize(ColorLibrary.Yellow));
        if (!def.description.NullOrEmpty())
            tip.AppendLine(def.description);
        tip.AppendLine();
        tip.AppendLine("Ordo_TabGroups_Contains".Translate());
        foreach (var member in TabGroups.ShownMembers(def))
        {
            var line = "  " + member.LabelCap;
            if (member.hotKey != null && member.hotKey.MainKey != KeyCode.None)
                line += $" ({member.hotKey.MainKeyLabel})";
            tip.AppendLine(line);
        }
        tip.AppendLine();
        tip.AppendLine("Ordo_TabGroups_ShiftToMove".Translate().Colorize(ColorLibrary.Grey));
        return tip.ToString().TrimEnd();
    }
}
