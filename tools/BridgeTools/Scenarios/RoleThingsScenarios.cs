using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.RoleThings;
using RimWorld;
using Verse;
using Patches = Ordo.RoleThings.Patches;

namespace Ordo.BridgeTools.Scenarios;

// Each scenario gives the player's ideoligion the roles it needs, active and open to any gender, and takes them away again
public static class RoleThingsScenarios
{
    // Suites: "setup", "needs" for the skills a role uses, "rank" for the order, "window" for the role window and the ritual, "tab" for the
    // Roles tab
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, "Ordo.RoleThings")),
        new("setup_patches", "setup", PatchesApplied),
        new("needs_read_from_role", "needs", NeedsReadFromRole),
        new("rank_skill_passion_and_work", "rank", SkillPassionAndWork),
        new("rank_blocked_and_incapable", "rank", BlockedAndIncapable),
        new("rank_holder", "rank", Holder),
        new("rank_vse_passions", "rank", VsePassions, requiresMod: "vanillaexpanded.skills"),
        new("window_opens_on_best_role", "window", OpensOnBestRole),
        new("window_assign_opens_ritual", "window", AssignOpensRitual),
        new("window_role_names", "window", RoleNames),
        new("ritual_choice_goes_back", "window", ChoiceGoesBack),
        new("tab_on_its_own", "tab", TabOnItsOwn),
        new("window_draws", "window", Draws, needsWindow: true),
        new("ritual_draws_other_level", "window", DrawsOtherLevel, requiresMod: "telardo.MultiFloors", needsWindow: true)
    };

    private sealed class Roles : IDisposable
    {
        private readonly Ideo ideo = Faction.OfPlayer.ideos.PrimaryIdeo;
        private readonly List<Precept> removed;
        private readonly List<Precept_Role> added = new();

        public Roles(
            params string[] defNames
        )
        {
            removed = ideo.RolesListForReading.Cast<Precept>().ToList();
            foreach (var precept in removed)
                ideo.RemovePrecept(precept);
            foreach (var name in defNames)
            {
                var role = (Precept_Role)PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.GetNamed(name));
                ideo.AddPrecept(role, init: true);
                role.active = true;
                role.restrictToSupremeGender = false;
                added.Add(role);
            }
            RoleRanking.ClearCache();
        }

        public Precept_Role this[
            string defName
        ] => added.First(role => role.def.defName == defName);

        public void Dispose()
        {
            foreach (var role in added)
            {
                foreach (var pawn in role.ChosenPawns().Where(pawn => pawn != null).ToList())
                    role.Unassign(pawn, false);
                ideo.RemovePrecept(role);
            }
            foreach (var precept in removed)
                ideo.AddPrecept(precept);
            RoleRanking.ClearCache();
        }
    }

    private const string Production = "IdeoRole_ProductionSpecialist";
    private const string Moralist = "IdeoRole_Moralist";
    private const string Leader = "IdeoRole_Leader";
    private const string Medical = "IdeoRole_MedicalSpecialist";

    private static WorkTypeDef Work(
        string defName
    ) => DefDatabase<WorkTypeDef>.GetNamed(defName);

    private static Pawn WithSkill(
        Pawn pawn,
        SkillDef skill,
        int level,
        Passion passion = Passion.None
    )
    {
        var record = pawn.skills.GetSkill(skill);
        record.Level = level;
        record.passion = passion;
        return pawn;
    }

    private static RoleRanking Fresh(
        Precept_Role role
    )
    {
        RoleRanking.ClearCache();
        return RoleRanking.For(role);
    }

    private static string Order(
        RoleRanking ranking
    ) => string.Join(", ", ranking.Ratings.Select(rating => $"{rating.Pawn.LabelShort} {rating.Score:0.0} {rating.Blocked}"));

    private static Task PatchesApplied(
        ScenarioContext context
    )
    {
        foreach (var method in new[]
        {
            AccessTools.Method(typeof(SocialCardUtility), nameof(SocialCardUtility.DrawPawnRoleSelection)),
            AccessTools.Method(typeof(Dialog_BeginRitual), "DrawRoleSelection"),
            AccessTools.Method(typeof(PawnRoleSelectionWidgetBase<RitualRole>), "DrawPawnPortraitInternal"),
            AccessTools.Method(typeof(PawnRitualRoleSelectionWidget), "ExtraTipContents")
        })
            context.Check($"{method.Name} is patched", Harmony.GetPatchInfo(method)?.Owners.Contains("Ordo.RoleThings") == true);
        return Task.CompletedTask;
    }

    private static Task NeedsReadFromRole(
        ScenarioContext context
    )
    {
        var names = DefDatabase<PreceptDef>.AllDefs.Where(def => typeof(Precept_Role).IsAssignableFrom(def.preceptClass)).Select(def => def.defName).ToArray();
        using var roles = new Roles(names);
        foreach (var name in names)
            RoleNeeds.SkillsFor(roles[name]);

        void Uses(
            string role,
            params SkillDef[] skills
        )
        {
            var found = RoleNeeds.SkillsFor(roles[role]);
            context.Check($"{role} uses {string.Join(", ", skills.Select(s => s.defName))}: {string.Join(", ", found.Select(s => s.defName))}",
                found.Count == skills.Length && skills.All(found.Contains));
        }

        Uses(Production, SkillDefOf.Crafting, SkillDefOf.Construction);
        Uses(Medical, SkillDefOf.Medicine);
        Uses(Moralist, SkillDefOf.Social);
        Uses(Leader, SkillDefOf.Social);
        return Task.CompletedTask;
    }

    private static Task SkillPassionAndWork(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production);
        var crafting = Work("Crafting");
        var plain = WithSkill(context.Worker(-2, 0, crafting), SkillDefOf.Crafting, 14);
        var cook = WithSkill(WithSkill(context.Worker(0, 0, crafting, Work("Cooking")), SkillDefOf.Crafting, 14), SkillDefOf.Cooking, 15);
        var keen = WithSkill(context.Worker(2, 0, crafting), SkillDefOf.Crafting, 10, Passion.Major);
        var builder = WithSkill(context.Worker(4, 0, crafting), SkillDefOf.Construction, 11);

        var ranking = Fresh(roles[Production]);
        var order = ranking.Ratings.Select(rating => rating.Pawn).Where(new[] { plain, cook, keen, builder }.Contains).ToList();
        context.Check($"14, 14 less a cook's work, 10 with a major passion, then 11 in construction: {Order(ranking)}",
            order.SequenceEqual(new[] { plain, cook, keen, builder }));
        context.Check("the first is marked best, and only that one", ranking.Of(plain).Best && ranking.Ratings.Count(rating => rating.Best) == 1);
        context.Check("the cook would stop cooking", ranking.Of(cook).Stops.Contains(Work("Cooking")) && ranking.Of(plain).Stops.Count == 0);
        context.Check("the builder is rated by construction", ranking.Of(builder).Skill.def == SkillDefOf.Construction && ranking.Of(builder).Level == 11);
        return Task.CompletedTask;
    }

    private static Task BlockedAndIncapable(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Moralist);
        var able = WithSkill(context.Worker(-2, 0), SkillDefOf.Social, 2);
        var unskilled = WithSkill(WithSkill(context.Worker(0, 0), SkillDefOf.Crafting, 3, Passion.Major), SkillDefOf.Construction, 3);
        var antisocial = context.Worker(2, 0);
        TestColonist.MakeIncapable(antisocial, WorkTags.Social);

        var production = Fresh(roles[Production]);
        context.Check($"under the required skill they're blocked, with the reason, and last: {Order(production)}",
            production.Of(unskilled).Blocked == roles[Production].GetFirstUnmetRequirement(unskilled)?.GetLabelCap(roles[Production])
            && !production.Of(unskilled).CanAssign && production.Ratings[^1].Pawn == unskilled);

        var moralist = Fresh(roles[Moralist]);
        var rating = moralist.Of(antisocial);
        context.Check($"incapable of social work is said, but allowed as in the game: {rating.Incapable}", rating.Incapable != null && rating.CanAssign);
        context.Check($"and comes after social 2: {Order(moralist)}",
            moralist.Ratings.IndexOf(rating) > moralist.Ratings.IndexOf(moralist.Of(able)) && !rating.Best);
        return Task.CompletedTask;
    }

    private static Task Holder(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Medical);
        var pawn = context.Worker(0, 0);
        roles[Medical].Assign(pawn, false);
        var medical = Fresh(roles[Medical]).Of(pawn);
        context.Check("the holder is shown as such and can't be given it again", medical.Holds && !medical.CanAssign);
        var production = Fresh(roles[Production]).Of(pawn);
        context.Check("for another role, theirs is shown", production.CurrentRole == roles[Medical] && production.CanAssign);
        return Task.CompletedTask;
    }

    private static Task VsePassions(
        ScenarioContext context
    )
    {
        // No lambdas over its types: they'd be static fields, which dev mode reads without the mod too
        var extra = 0;
        foreach (var def in VSE.Passions.PassionManager.Passions)
        {
            if (def.index <= (int)Passion.Major)
                continue;

            extra++;
            var bonus = Passions.Bonus((Passion)def.index);
            context.Check($"{def.defName} learns at {def.learnRateFactor}, worth {bonus}", bonus > 0f == def.learnRateFactor > 0.35f);
        }
        context.Check("Vanilla Skills Expanded adds passions", extra > 0);
        return Task.CompletedTask;
    }

    private static Task OpensOnBestRole(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Medical, Leader);
        var doctor = WithSkill(context.Worker(0, 0), SkillDefOf.Medicine, 16);
        var window = new Window_Roles(doctor);
        context.Check($"a doctor's window opens on the medical specialist: {window.Panel.Selected?.def.defName}", window.Panel.Selected == roles[Medical]);
        context.Check("every role is listed once", RolesPanel.Roles(doctor).Count(role => role.ideo == doctor.Ideo) == 3);
        roles[Production].Assign(doctor, false);
        RoleRanking.ClearCache();
        context.Check("a holder's window opens on their role", new Window_Roles(doctor).Panel.Selected == roles[Production]);
        return Task.CompletedTask;
    }

    private static Task AssignOpensRitual(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Moralist);
        var pawn = context.Worker(0, 0);
        var window = new Window_Roles(pawn);
        Find.WindowStack.Add(window);
        try
        {
            context.Check("without a ritual spot nothing opens", !RoleChange.Begin(pawn, roles[Production], window) && Find.WindowStack.IsOpen(window));
            context.Build(ThingDef.Named("RitualSpot"), 3, 3);
            context.Check("with one, the ritual's window opens and the role window closes",
                RoleChange.Begin(pawn, roles[Production], window) && !Find.WindowStack.IsOpen(window));

            var dialog = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            context.Check("for this role and colonist", dialog?.assignments.RoleChangeSelection == roles[Production]
                && dialog.assignments.FirstAssignedPawn("role_changer") == pawn);
            context.Check("whose portrait is rated for it", dialog != null && Patches.RatingFor(dialog.participantsDrawer, pawn)?.Pawn == pawn);

            context.Keep(() => RoleThingsMod.Settings.portraitLevels);
            RoleThingsMod.Settings.portraitLevels = false;
            context.Check("unless that's off", Patches.RatingFor(dialog?.participantsDrawer, pawn) == null);
        }
        finally
        {
            Close();
        }
        return Task.CompletedTask;
    }

    private static Task TabOnItsOwn(
        ScenarioContext context
    )
    {
        var button = DefDatabase<MainButtonDef>.GetNamed("Ordo_Roles");
        using (new Roles())
            context.Check("without roles there's no tab", !button.Worker.Visible);

        using var roles = new Roles(Production, Medical);
        context.Check("with some there is", button.Worker.Visible);
        context.Keep(() => RoleThingsMod.Settings.rolesTab);
        RoleThingsMod.Settings.rolesTab = false;
        context.Check("unless it's switched off", !button.Worker.Visible);
        RoleThingsMod.Settings.rolesTab = true;

        var doctor = WithSkill(context.Worker(0, 0), SkillDefOf.Medicine, 16);
        context.Build(ThingDef.Named("RitualSpot"), 3, 3);
        try
        {
            Find.Selector.ClearSelection();
            button.Worker.Activate();
            var tab = Find.WindowStack.WindowOfType<MainTabWindow_Roles>();
            context.Check("the button opens the tab with nobody selected, on a role", Find.MainTabsRoot.OpenTab == button && tab?.Panel.Selected != null);
            tab.Panel.Select(roles[Production]);
            Find.MainTabsRoot.EscapeCurrentTab(false);
            button.Worker.Activate();
            context.Check("opened again it's on the same role", tab.Panel.Selected == roles[Production]);
            Find.MainTabsRoot.EscapeCurrentTab(false);

            Stage.Select(doctor);
            button.Worker.Activate();
            context.Check("with a doctor selected it's on the medical specialist", tab.Panel.Selected == roles[Medical]);
            tab.Panel.Choose(doctor, roles[Medical]);
            var dialog = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            context.Check("Assign closes the tab and opens the ritual for the role", !Find.WindowStack.IsOpen(tab)
                && dialog?.assignments.RoleChangeSelection == roles[Medical] && dialog.assignments.FirstAssignedPawn("role_changer") == doctor);
            Close();

            roles[Medical].Assign(doctor, false);
            RoleRanking.ClearCache();
            button.Worker.Activate();
            tab.Panel.Choose(doctor, null);
            dialog = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            context.Check("Remove opens it to take the role away", dialog != null && dialog.assignments.RoleChangeSelection == null
                && dialog.assignments.FirstAssignedPawn("role_changer") == doctor);
        }
        finally
        {
            Close();
        }
        return Task.CompletedTask;
    }

    private static Task RoleNames(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Moralist);
        roles[Moralist].SetName("Fixer");
        context.Check($"the ideoligion's name, then the kind: {RolesPanel.Label(roles[Moralist])}", RolesPanel.Label(roles[Moralist]) == "Fixer (moral guide)");
        roles[Moralist].SetName("Moral guide");
        context.Check($"once when they're the same: {RolesPanel.Label(roles[Moralist])}", RolesPanel.Label(roles[Moralist]) == "Moral guide");
        return Task.CompletedTask;
    }

    private static Task ChoiceGoesBack(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Moralist);
        var first = context.Worker(0, 0);
        var second = context.Worker(2, 0);
        context.Build(ThingDef.Named("RitualSpot"), 3, 3);
        try
        {
            RoleChange.Begin(first, roles[Production]);
            var dialog = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            var target = dialog.target;

            var window = new Window_Roles(first, dialog);
            Find.WindowStack.Add(window);
            context.Check("opens on the role the ritual has", window.Panel.Selected == roles[Production]);
            window.Panel.Choose(first, roles[Moralist]);
            context.Check("another role for the same colonist goes into the open window, with a confirmation",
                Find.WindowStack.IsOpen(dialog) && !Find.WindowStack.IsOpen(window)
                && dialog.assignments.RoleChangeSelection == roles[Moralist] && dialog.confirmText.Contains(first.LabelShort));

            window = new Window_Roles(first, dialog);
            Find.WindowStack.Add(window);
            window.Panel.Choose(second, roles[Production]);
            var next = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            context.Check("another colonist replaces the first, in one ritual window at the same place",
                !Find.WindowStack.IsOpen(dialog) && !Find.WindowStack.IsOpen(window) && next != null
                && next.assignments.FirstAssignedPawn("role_changer") == second && next.assignments.RoleChangeSelection == roles[Production]
                && next.target == target);
        }
        finally
        {
            Close();
        }
        return Task.CompletedTask;
    }

    // MultiFloors marks a colonist on another level in the portrait's top left corner, where the level for the role goes too
    private static async Task DrawsOtherLevel(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production);
        using var level = new UpperLevel(context);
        var below = context.Worker(0, 0);
        var above = WithSkill(context.Worker(2, 0), SkillDefOf.Crafting, 14);
        level.MoveHere(above, context.Cell(9, 9));
        context.Build(ThingDef.Named("RitualSpot"), 3, 3);
        try
        {
            RoleChange.Begin(below, roles[Production]);
            var dialog = Find.WindowStack.WindowOfType<Dialog_BeginRitual>();
            context.Check("the colonist upstairs is in the ritual's window", dialog?.assignments.AllCandidatePawns.Contains(above) == true);
            await context.Frames(5);
            await context.Screenshot("rolethings_ritual_level");
        }
        finally
        {
            Close();
        }
    }

    private static void Close()
    {
        foreach (var window in Find.WindowStack.Windows.Where(window => window is Window_Roles or MainTabWindow_Roles or Dialog_BeginRitual).ToList())
            Find.WindowStack.TryRemove(window, false);
    }

    private static async Task Draws(
        ScenarioContext context
    )
    {
        using var roles = new Roles(Production, Medical, Moralist, Leader, "IdeoRole_PlantSpecialist");
        var crafting = Work("Crafting");
        var smith = WithSkill(context.Worker(-4, 0, crafting), SkillDefOf.Crafting, 15, Passion.Major);
        WithSkill(context.Worker(-2, 0, crafting, Work("Cooking"), Work("Growing")), SkillDefOf.Crafting, 11, Passion.Minor);
        WithSkill(WithSkill(context.Worker(0, 0), SkillDefOf.Crafting, 2), SkillDefOf.Construction, 4);
        roles[Moralist].Assign(WithSkill(context.Worker(2, 0), SkillDefOf.Social, 12), false);
        context.Build(ThingDef.Named("RitualSpot"), 3, 3);
        try
        {
            var window = new Window_Roles(smith);
            window.Panel.Select(roles[Production]);
            Find.WindowStack.Add(window);
            await context.Frames(5);
            await context.Screenshot("rolethings_window");

            RoleChange.Begin(smith, roles[Production], window);
            await context.Frames(5);
            await context.Screenshot("rolethings_ritual");

            Find.WindowStack.Add(new Window_Roles(smith, Find.WindowStack.WindowOfType<Dialog_BeginRitual>()));
            await context.Frames(5);
            await context.Screenshot("rolethings_ritual_window");
            Close();

            Find.Selector.ClearSelection();
            Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Ordo_Roles"));
            Find.WindowStack.WindowOfType<MainTabWindow_Roles>().Panel.Select(roles[Moralist]);
            await context.Frames(5);
            await context.Screenshot("rolethings_tab");
            Close();

            Stage.Select(smith);
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect);
            InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Social));
            await context.Frames(5);
            await context.Screenshot("rolethings_social");
        }
        finally
        {
            Close();
        }
    }
}
