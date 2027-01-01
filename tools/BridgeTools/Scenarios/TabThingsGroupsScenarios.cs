using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.TabGroups;
using RimWorld;
using Verse;
using Groups = Ordo.TabGroups.TabGroups;
using Patches = Ordo.TabGroups.Patches;

namespace Ordo.BridgeTools.Scenarios;

// Drawing the group buttons is checked by eye in a windowed profile; these check membership, hiding, what a click opens and
// the settings. Each scenario that changes the settings puts them back in a finally.
public static class TabThingsGroupsScenarios
{
    // Suites: "groups" for all of them, "setup" for the defs and patches, "bar" for what's shown, "open" for what a group opens, "settings" for moving
    // buttons between groups
    public static readonly List<Scenario> All = new()
    {
        new("groups_setup_groups_and_patches", "groups setup", GroupsAndPatches),
        new("groups_bar_members_hidden_hotkeys_kept", "groups bar", MembersHiddenHotkeysKept),
        new("groups_bar_group_hidden_when_no_member_shows", "groups bar", GroupHiddenWhenNoMemberShows),
        new("groups_bar_mechs_override_respected", "groups bar", MechsOverrideRespected, requiresMod: "ludeon.rimworld.biotech"),
        new("groups_open_click_always_lists", "groups open", ClickAlwaysOpensList),
        new("groups_open_menu_lists_members", "groups open", MenuListsMembers),
        new("groups_open_research_bar_shown", "groups open", ResearchBarShown),
        new("groups_open_shift_click_moves", "groups open settings", ShiftClickMoves),
        new("groups_open_search_long_groups", "groups open", SearchLongGroups),
        new("groups_settings_layout_copy_paste", "groups settings", LayoutCopyPaste),
        new("groups_settings_move_and_reset", "groups settings", MoveAndReset),
        new("groups_settings_hidden_and_late_buttons", "groups settings", HiddenAndLateButtons),
        new("groups_switched_off", "groups settings", SwitchedOff)
    };

    private static MainButtonDef Button(
        string defName
    ) => DefDatabase<MainButtonDef>.GetNamed(defName);

    private static MainButtonDef Colonists => Button("Ordo_TabGroup_Colonists");
    private static MainButtonDef Knowledge => Button("Ordo_TabGroup_Knowledge");
    private static MainButtonDef World => Button("Ordo_TabGroup_World");
    private static MainButtonDef Tools => Button("Ordo_TabGroup_Tools");

    private static string Names(
        IEnumerable<MainButtonDef> defs
    ) => string.Join(", ", defs.Select(def => def.defName));

    private static void RestoreSettings(
        Dictionary<string, string> saved
    )
    {
        TabGroupsMod.Settings.assignments = saved;
        // Assign saves at once, so the file is put back too
        TabGroupsMod.Settings.Write();
        Groups.Rebuild();
    }

    private static Task GroupsAndPatches(
        ScenarioContext context
    )
    {
        context.Check($"five groups loaded: {Names(Groups.Groups)}", Groups.Groups.Count() == 5);
        var other = Button("Ordo_TabGroup_Other");
        context.Check($"Other has no loaded members here, so it's hidden: {Names(Groups.Members(other))}", Groups.Members(other).Count > 0 || !other.Worker.Visible);
        context.Check($"Colonists holds Work, Schedule and Assign: {Names(Groups.Members(Colonists))}",
            new[] { "Work", "Schedule", "Assign" }.All(name => Groups.GroupFor(Button(name)) == Colonists));
        context.Check($"Knowledge holds Research: {Names(Groups.Members(Knowledge))}", Groups.GroupFor(Button("Research")) == Knowledge);
        context.Check($"World holds World, Quests and Factions, World first: {Names(Groups.Members(World))}",
            new[] { "World", "Quests", "Factions" }.All(name => Groups.GroupFor(Button(name)) == World) && Groups.Members(World)[0].defName == "World");
        context.Check($"Tools holds History: {Names(Groups.Members(Tools))}", Groups.GroupFor(Button("History")) == Tools);
        context.Check("Architect, Menu and Inspect stay on the bar",
            Groups.GroupFor(Button("Architect")) == null && Groups.GroupFor(Button("Menu")) == null && Groups.GroupFor(MainButtonDefOf.Inspect) == null);

        var getter = AccessTools.PropertyGetter(typeof(MainButtonWorker), nameof(MainButtonWorker.Visible));
        context.Check("MainButtonWorker.Visible has the mod's postfix",
            Harmony.GetPatchInfo(getter)?.Postfixes.Any(patch => patch.owner == TabGroupsMod.HarmonyId) == true);
        context.Check($"every worker override of Visible is patched: {string.Join(", ", Patches.Patched.Select(t => t.Name))}",
            Patches.Patched.Contains(typeof(MainButtonWorker)) && !Patches.Patched.Contains(typeof(MainButtonWorker_TabGroup)));
        return Task.CompletedTask;
    }

    // Off at once, with the moved buttons kept
    private static Task SwitchedOff(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var was = TabGroupsMod.Settings.groups;
        var work = Button("Work");
        try
        {
            TabGroupsMod.SetGroups(true);
            TabGroupsMod.Assign(work, Tools);
            TabGroupsMod.SetGroups(false);
            context.Check("off, Work is on the bar", work.Worker.Visible && Groups.GroupFor(work) == null);
            context.Check("and no group is", Groups.Groups.All(group => !group.Worker.Visible));
            TabGroupsMod.SetGroups(true);
            context.Check("on again, Work is in the group it was moved to", Groups.GroupFor(work) == Tools && !work.Worker.Visible);
        }
        finally
        {
            TabGroupsMod.SetGroups(was);
            RestoreSettings(saved);
        }
        return Task.CompletedTask;
    }

    private static Task MembersHiddenHotkeysKept(
        ScenarioContext context
    )
    {
        var work = Button("Work");
        context.Check("Work is hidden from the bar", !work.Worker.Visible);
        context.Check("but would show if it weren't grouped", Groups.WouldShow(work));
        context.Check("Architect is still shown", Button("Architect").Worker.Visible);
        context.Check("the Colonists group is shown", Colonists.Worker.Visible && !Colonists.Worker.Disabled);

        // MainButtonsRoot checks the hotkey of every button in this list, visible or not
        var all = Find.MainButtonsRoot.allButtonsInOrder;
        context.Check("hidden Work is still in the bar's hotkey list", all.Contains(work));
        context.Check("so are the groups", all.Contains(Colonists) && all.Contains(Tools));

        var shown = all.Where(def => def.Worker.Visible).ToList();
        context.Check($"the bar shows: {Names(shown)}", !shown.Contains(work) && shown.Contains(Colonists) && shown.Contains(Button("Menu")));
        return Task.CompletedTask;
    }

    private static Task GroupHiddenWhenNoMemberShows(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        try
        {
            foreach (var member in Groups.Members(Tools).ToList())
                TabGroupsMod.Assign(member, null);
            context.Check($"Tools is empty: {Names(Groups.Members(Tools))}", Groups.Members(Tools).Count == 0);
            context.Check("so it's hidden", !Tools.Worker.Visible);
            context.Check("and History is back on the bar", Button("History").Worker.Visible);
        }
        finally
        {
            RestoreSettings(saved);
        }
        context.Check("restored, Tools is shown again", Tools.Worker.Visible);
        return Task.CompletedTask;
    }

    // Biotech's Mechs worker overrides Visible without calling base: hidden while the colony has no mechs
    private static Task MechsOverrideRespected(
        ScenarioContext context
    )
    {
        var mechs = Button("Mechs");
        context.Check("Mechs is in Colonists", Groups.GroupFor(mechs) == Colonists);
        context.Check($"its worker's override is patched: {mechs.Worker.GetType().Name}", Patches.Patched.Contains(typeof(MainButtonWorker_ToggleMechTab)));
        context.Check("without mechs it wouldn't show, so the group leaves it out",
            !Groups.WouldShow(mechs) && !Groups.ShownMembers(Colonists).Contains(mechs));
        context.Check("and it stays off the bar", !mechs.Worker.Visible);
        return Task.CompletedTask;
    }

    private static void CloseMenus()
    {
        foreach (var menu in Find.WindowStack.Windows.OfType<FloatMenu>().ToList())
            Find.WindowStack.TryRemove(menu, false);
    }

    // A click never opens a tab by itself: it lists the members, the same every time, and the label stays the group's
    private static Task ClickAlwaysOpensList(
        ScenarioContext context
    )
    {
        var tabs = Find.MainTabsRoot;
        tabs.EscapeCurrentTab(false);
        CloseMenus();
        try
        {
            Colonists.Worker.InterfaceTryActivate();
            var menu = Find.WindowStack.WindowOfType<FloatMenu>();
            var first = menu?.options.Select(option => option.Label).ToList() ?? new List<string>();
            context.Check($"clicking Colonists lists its members: [{string.Join(" | ", first)}]",
                first.Count == Groups.ShownMembers(Colonists).Count && first.Count > 0);
            context.Check($"and opens no tab: {tabs.OpenTab?.defName}", tabs.OpenTab == null);

            menu.options.First(option => option.Label.StartsWith("Schedule")).action();
            CloseMenus();
            context.Check($"choosing Schedule opens it: {tabs.OpenTab?.defName}", tabs.OpenTab == Button("Schedule"));
            context.Check("the group knows its member is open, for the highlight",
                ((MainButtonWorker_TabGroup)Colonists.Worker).OpenMember() == Button("Schedule"));

            Colonists.Worker.InterfaceTryActivate();
            var again = Find.WindowStack.WindowOfType<FloatMenu>()?.options.Select(option => option.Label.StripTags()).ToList() ?? new List<string>();
            context.Check($"clicking again lists the same members, not Schedule alone: [{string.Join(" | ", again)}]",
                again.SequenceEqual(first.Select(label => label.StripTags())));
            context.Check($"and leaves Schedule open: {tabs.OpenTab?.defName}", tabs.OpenTab == Button("Schedule"));
        }
        finally
        {
            CloseMenus();
            tabs.EscapeCurrentTab(false);
        }
        return Task.CompletedTask;
    }

    // The World menu: its main tab first, and choosing one opens it
    private static Task MenuListsMembers(
        ScenarioContext context
    )
    {
        var tabs = Find.MainTabsRoot;
        tabs.EscapeCurrentTab(false);
        CloseMenus();
        ((MainButtonWorker_TabGroup)World.Worker).OpenMenu();
        var menu = Find.WindowStack.WindowOfType<FloatMenu>();
        try
        {
            var labels = menu?.options.Select(option => option.Label).ToList() ?? new List<string>();
            context.Check($"the World menu lists World first, then Quests: [{string.Join(" | ", labels)}]",
                labels.Count == Groups.ShownMembers(World).Count && labels[0].StartsWith("World") && labels.Any(label => label.StartsWith("Quests")));
            menu?.options.FirstOrDefault(option => option.Label.StartsWith("Quests"))?.action();
            context.Check($"choosing Quests opens it: {tabs.OpenTab?.defName}", tabs.OpenTab == Button("Quests"));
        }
        finally
        {
            CloseMenus();
            tabs.EscapeCurrentTab(false);
        }
        return Task.CompletedTask;
    }

    private static Task ResearchBarShown(
        ScenarioContext context
    )
    {
        var research = Button("Research");
        context.Check($"Knowledge shows Research's progress bar: {Knowledge.Worker.ButtonBarPercent} vs {research.Worker.ButtonBarPercent}",
            Knowledge.Worker.ButtonBarPercent == research.Worker.ButtonBarPercent);
        return Task.CompletedTask;
    }

    // Shift-clicking a member offers to move it: onto the bar or into any other group, under a title naming it. The
    // shift itself is only read in a real click, so the move menu is opened and chosen from directly.
    private static Task ShiftClickMoves(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var schedule = Button("Schedule");
        CloseMenus();
        try
        {
            var labels = MainButtonWorker_TabGroup.MoveOptions(schedule).Select(option => option.Label).ToList();
            var expected = new List<string> { "Ordo_TabGroups_None".Translate().ToString() };
            expected.AddRange(Groups.Groups.Where(group => group != Colonists).Select(group => group.LabelCap.ToString()));
            context.Check($"Schedule can go onto the bar or into any group but Colonists: [{string.Join(" | ", labels)}]", labels.SequenceEqual(expected));

            MainButtonWorker_TabGroup.OpenMoveMenu(schedule);
            var menu = Find.WindowStack.WindowOfType<FloatMenu>();
            var title = "Ordo_TabGroups_MoveTitle".Translate(schedule.LabelCap).ToString();
            context.Check($"the move menu is titled \"{title}\": \"{menu?.title}\"", menu?.title == title);
            menu?.options.FirstOrDefault(option => option.Label == Knowledge.LabelCap.ToString())?.action();
            context.Check($"choosing Knowledge moves Schedule there: {Names(Groups.Members(Knowledge))}", Groups.GroupFor(schedule) == Knowledge);
            context.Check("and saves it", TabGroupsMod.Settings.assignments.TryGetValue("Schedule", out var group) && group == Knowledge.defName);

            var architectLabels = MainButtonWorker_TabGroup.MoveOptions(Button("Architect")).Select(option => option.Label).ToList();
            context.Check($"a button on the bar isn't offered the bar: [{string.Join(" | ", architectLabels)}]", !architectLabels.Contains(expected[0]));
        }
        finally
        {
            CloseMenus();
            RestoreSettings(saved);
        }
        return Task.CompletedTask;
    }

    // A group with more than ten members shown gets a search box: typing filters the list, Enter's pick is the first
    // match, and no match leaves the list empty. A short group keeps the plain menu.
    private static Task SearchLongGroups(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var tabs = Find.MainTabsRoot;
        tabs.EscapeCurrentTab(false);
        CloseMenus();
        // Core's buttons alone are too few for a search box
        var extra = new MainButtonDef
        {
            defName = "Ordo_TabGroupsTest_ExtraButton",
            label = "extra button",
            buttonVisible = true,
            order = 998,
            workerClass = typeof(MainButtonWorker_ToggleTab)
        };
        var remove = AccessTools.Method(typeof(DefDatabase<MainButtonDef>), "Remove");
        try
        {
            ((MainButtonWorker_TabGroup)World.Worker).OpenMenu();
            var plain = Find.WindowStack.WindowOfType<FloatMenu>();
            context.Check($"World, with {Groups.ShownMembers(World).Count} members, has the plain menu: {plain?.GetType().Name}", plain != null && plain is not SearchableFloatMenu);
            CloseMenus();

            // Every button but Menu into Tools, so it's long enough
            DefDatabase<MainButtonDef>.Add(extra);
            foreach (var button in Groups.Groupable.Where(button => button.defName != "Menu").ToList())
                TabGroupsMod.Assign(button, Tools);
            var shown = Groups.ShownMembers(Tools).Count;
            if (shown <= MainButtonWorker_TabGroup.SearchFrom)
            {
                context.Fail($"only {shown} buttons would show in Tools, not more than {MainButtonWorker_TabGroup.SearchFrom}");
                return Task.CompletedTask;
            }

            ((MainButtonWorker_TabGroup)Tools.Worker).OpenMenu();
            var menu = Find.WindowStack.WindowOfType<SearchableFloatMenu>();
            context.Check($"Tools, with {shown} members, has the searchable menu", menu != null);
            if (menu == null)
                return Task.CompletedTask;

            context.Check($"with no search, all {shown} are listed: {menu.Shown.Count}", menu.Shown.Count == shown);
            context.Check("its search box is the window's, which stops hotkeys while focused", menu.CommonSearchWidget != null);
            menu.Filter = "sched";
            var matches = menu.Shown.Select(option => option.Label.StripTags()).ToList();
            context.Check($"\"sched\" leaves Schedule alone: [{string.Join(" | ", matches)}]", matches.Count == 1 && matches[0].StartsWith("Schedule"));
            menu.FirstMatch?.action();
            context.Check($"Enter's pick opens Schedule: {tabs.OpenTab?.defName}", tabs.OpenTab == Button("Schedule"));

            menu.Filter = "zzzz";
            context.Check($"no match leaves the list empty: {menu.Shown.Count}", menu.Shown.Count == 0 && menu.FirstMatch == null);
            menu.Filter = "";
            context.Check($"clearing the search lists all {shown} again: {menu.Shown.Count}", menu.Shown.Count == shown);
        }
        finally
        {
            CloseMenus();
            tabs.EscapeCurrentTab(false);
            if (DefDatabase<MainButtonDef>.GetNamedSilentFail(extra.defName) != null)
                remove.Invoke(null, new object[] { extra });
            RestoreSettings(saved);
        }
        return Task.CompletedTask;
    }

    // A layout copied as text and pasted back gives the same groups; text that isn't a layout is refused and changes
    // nothing; a layout naming a button that isn't loaded is kept, as saved settings keep it
    private static Task LayoutCopyPaste(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var work = Button("Work");
        var architect = Button("Architect");
        try
        {
            TabGroupsMod.Settings.assignments.Clear();
            TabGroupsMod.Assign(work, null);
            TabGroupsMod.Assign(architect, Tools);
            var layout = TabGroupsMod.ExportLayout();
            var expected = $"TabGroups1:Architect={Tools.defName};Work=";
            context.Check($"the layout reads {expected}: {layout}", layout == expected);

            TabGroupsMod.Settings.assignments.Clear();
            Groups.Rebuild();
            context.Check("cleared, Work is back in Colonists", Groups.GroupFor(work) == Colonists);
            context.Check("pasting it back, with spaces around it, is accepted", TabGroupsMod.ImportLayout($"  {layout}\n"));
            context.Check("Work is on the bar and Architect in Tools again", Groups.GroupFor(work) == null && Groups.GroupFor(architect) == Tools);

            foreach (var bad in new[] { "", "hello", "TabGroups1:Work", "TabGroups1:=Tools" })
                context.Check($"\"{bad}\" isn't a layout", !TabGroupsMod.ImportLayout(bad));
            context.Check("and refusing them changed nothing", Groups.GroupFor(work) == null && Groups.GroupFor(architect) == Tools);

            context.Check("a layout with a button that isn't loaded is accepted", TabGroupsMod.ImportLayout($"TabGroups1:NotLoaded={Tools.defName};Work="));
            context.Check("its loaded buttons apply and the other is kept",
                Groups.GroupFor(work) == null && Groups.GroupFor(architect) == null && TabGroupsMod.Settings.assignments.ContainsKey("NotLoaded"));
        }
        finally
        {
            RestoreSettings(saved);
        }
        return Task.CompletedTask;
    }

    private static Task MoveAndReset(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var work = Button("Work");
        var architect = Button("Architect");
        try
        {
            TabGroupsMod.Assign(work, null);
            context.Check("Work moved onto the bar", Groups.GroupFor(work) == null && work.Worker.Visible);
            context.Check("the choice is saved as on the bar", TabGroupsMod.Settings.assignments.TryGetValue("Work", out var none) && none == "");

            TabGroupsMod.Assign(work, Knowledge);
            context.Check($"Work moved into Knowledge: {Names(Groups.Members(Knowledge))}", Groups.GroupFor(work) == Knowledge && !work.Worker.Visible);

            TabGroupsMod.Assign(architect, Tools);
            context.Check("Architect, on the bar by default, moved into Tools", Groups.GroupFor(architect) == Tools && !architect.Worker.Visible);

            TabGroupsMod.Assign(work, Colonists);
            context.Check("moving Work back to its default forgets the choice",
                Groups.GroupFor(work) == Colonists && !TabGroupsMod.Settings.assignments.ContainsKey("Work"));
        }
        finally
        {
            RestoreSettings(saved);
        }
        context.Check("restored, Architect is back on the bar", Groups.GroupFor(architect) == null && architect.Worker.Visible);
        return Task.CompletedTask;
    }

    // A button moved into a group stays there while its mod has it hidden, as Animation Manager is until a game loads,
    // and one a mod adds from code after startup, as Character Editor does, joins the group it was moved to
    private static Task HiddenAndLateButtons(
        ScenarioContext context
    )
    {
        var saved = new Dictionary<string, string>(TabGroupsMod.Settings.assignments);
        var architect = Button("Architect");
        var late = new MainButtonDef
        {
            defName = "Ordo_TabGroupsTest_LateButton",
            label = "late button",
            buttonVisible = true,
            order = 999,
            workerClass = typeof(MainButtonWorker_ToggleTab)
        };
        var remove = AccessTools.Method(typeof(DefDatabase<MainButtonDef>), "Remove");
        try
        {
            architect.buttonVisible = false;
            TabGroupsMod.Assign(architect, Tools);
            context.Check("Architect, hidden by its def, still goes into Tools", Groups.GroupFor(architect) == Tools);
            context.Check("but isn't in its menu while hidden", !Groups.ShownMembers(Tools).Contains(architect));
            architect.buttonVisible = true;
            context.Check("shown again, it's in Tools' menu and off the bar",
                Groups.ShownMembers(Tools).Contains(architect) && !architect.Worker.Visible);
            context.Check("the settings list it", Groups.Groupable.Contains(architect));

            TabGroupsMod.Settings.assignments[late.defName] = Tools.defName;
            Groups.Rebuild();
            DefDatabase<MainButtonDef>.Add(late);
            context.Check($"a button added later joins Tools: {Names(Groups.Members(Tools))}", Groups.GroupFor(late) == Tools);
        }
        finally
        {
            architect.buttonVisible = true;
            if (DefDatabase<MainButtonDef>.GetNamedSilentFail(late.defName) != null)
                remove.Invoke(null, new object[] { late });
            RestoreSettings(saved);
        }
        context.Check("restored, Architect is back on the bar", Groups.GroupFor(architect) == null && architect.Worker.Visible);
        return Task.CompletedTask;
    }
}
