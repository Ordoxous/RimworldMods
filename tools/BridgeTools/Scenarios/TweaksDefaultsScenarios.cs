using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Defaults.Schedule;
using Ordo.Tweaks;
using RimWorld;
using UnityEngine;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.BridgeTools.Scenarios;

// SetDefaults: 1trickPwnyta's Defaults set from the game. Each scenario puts what it changes back.
public static partial class TweaksScenarios
{
    private const string DefaultsId = "defaults.1trickPwnyta";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task WithDefaults(
        Func<Task> run
    )
    {
        var restore = new List<Action>();
        var work = Settings.Get<Dictionary<WorkTypeDef, int>>(Settings.WORK_PRIORITIES_BASIC);
        var workWas = work.ToList();
        restore.Add(() =>
        {
            work.Clear();
            work.AddRange(workWas.ToDictionary(pair => pair.Key, pair => pair.Value));
        });
        var schedules = Settings.Get<List<Schedule>>(Settings.SCHEDULES);
        var schedulesWas = schedules.ToList();
        restore.Add(() =>
        {
            schedules.Clear();
            schedules.AddRange(schedulesWas);
        });
        KeepValue<bool>(Settings.WORK_PRIORITIES_ADVANCED_MODE, restore);
        KeepValue<float>(Settings.TARGET_TEMP_HEATER, restore);
        KeepValue<float>(Settings.TARGET_TEMP_COOLER, restore);
        var plant = Settings.Get<ThingDef>(Settings.PLANT_TYPE);
        restore.Add(() => Settings.Set(Settings.PLANT_TYPE, plant));
        foreach (var key in new[] { Settings.MECH_WORK_MODE_FIRST, Settings.MECH_WORK_MODE_SECOND, Settings.MECH_WORK_MODE_ADDITIONAL })
        {
            var mode = Settings.Get<MechWorkModeDef>(key);
            restore.Add(() => Settings.Set(key, mode));
        }

        foreach (var (name, _) in SetDefaults.ShownPatients())
            KeepValue<MedicalCareCategory>("DefaultCareFor" + name, restore);
        try
        {
            await WithSetting("SetDefaults", "true", run);
        }
        finally
        {
            foreach (var action in restore)
                action();
            Defaults.DefaultsMod.SaveSettings();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void KeepValue<T>(
        string key,
        List<Action> restore
    ) where T : struct
    {
        var was = Settings.GetValue<T>(key);
        restore.Add(() => Settings.SetValue(key, was));
    }

    private static Task DefaultsWork(
        ScenarioContext context
    ) => WithDefaults(async () =>
    {
        var columns = DefDatabase<PawnTableDef>.GetNamed("Work").columns.Select(column => column.defName).ToList();
        context.Check($"the work tab has the column, after Defaults' own: {string.Join(" ", columns.Where(name => name.Contains("Work") && !name.StartsWith("WorkPriority_")))}",
            columns.IndexOf("Ordo_Tweaks_WorkDefaults") == columns.IndexOf("RecalculateWorkPriorities") + 1 && columns.Contains("Ordo_Tweaks_WorkDefaults"));

        var pawn = context.Colonist(0, 0);
        context.Keep(() => Find.PlaySettings.useWorkPriorities);
        Find.PlaySettings.useWorkPriorities = true;
        var defaults = Settings.Get<Dictionary<WorkTypeDef, int>>(Settings.WORK_PRIORITIES_BASIC);
        Settings.SetValue(Settings.WORK_PRIORITIES_ADVANCED_MODE, false);
        WorkDefaults.Save(WorkDefaults.Changes(pawn));
        context.Check("saved, nothing differs", WorkDefaults.Changes(pawn).Count == 0);

        var able = WorkTypeDefsUtility.WorkTypeDefsInPriorityOrder.Where(work => work.visible && !pawn.WorkTypeIsDisabled(work)).Take(2).ToList();
        pawn.workSettings.SetPriority(able[0], pawn.workSettings.GetPriority(able[0]) == 2 ? 3 : 2);
        pawn.workSettings.SetPriority(able[1], pawn.workSettings.GetPriority(able[1]) == 0 ? 4 : 0);
        var changes = WorkDefaults.Changes(pawn);
        context.Check($"two jobs differ: {WorkDefaults.Describe(changes)}", changes.Count == 2);
        PawnColumnWorker_WorkDefaults.Ask(pawn);
        var question = Find.WindowStack.Windows.OfType<Dialog_MessageBox>().FirstOrDefault();
        context.Check("the click asks first", question != null && defaults[able[0]] != pawn.workSettings.GetPriority(able[0]));
        question?.buttonAAction();
        question?.Close(false);
        context.Check("and saves once confirmed", WorkDefaults.Changes(pawn).Count == 0 && defaults[able[1]] == pawn.workSettings.GetPriority(able[1]));

        // Only on or off: a default of 2 stays 2 for work that's on
        Find.PlaySettings.useWorkPriorities = false;
        context.Check($"without manual priorities, work that's on doesn't differ: {WorkDefaults.Describe(WorkDefaults.Changes(pawn))}", WorkDefaults.Changes(pawn).Count == 0);
        Settings.SetValue(Settings.WORK_PRIORITIES_ADVANCED_MODE, true);
        PawnColumnWorker_WorkDefaults.Ask(pawn);
        context.Check("nothing is asked in the advanced mode", !Find.WindowStack.Windows.OfType<Dialog_MessageBox>().Any());
        await Task.CompletedTask;
    });

    private static Task DefaultsSchedules(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var pawn = context.Colonist(0, 0);
        for (var hour = 0; hour < 24; hour++)
            pawn.timetable.SetAssignment(hour, hour < 8 ? TimeAssignmentDefOf.Sleep : TimeAssignmentDefOf.Anything);
        var before = ScheduleDefaults.All(pawn).Count;
        ScheduleDefaults.SaveNew(pawn);
        var all = ScheduleDefaults.All(pawn);
        context.Check($"a new one is added: {string.Join(", ", all.Select(each => each.Name))}", all.Count == before + 1 && all.Last().Same && all.Select(each => each.Name).Distinct().Count() == all.Count);

        pawn.timetable.SetAssignment(22, TimeAssignmentDefOf.Sleep);
        pawn.timetable.SetAssignment(23, TimeAssignmentDefOf.Sleep);
        var last = ScheduleDefaults.All(pawn).Last();
        context.Check($"hours in a row are one line: {last.Differences}", !last.Same && !last.Differences.Contains('\n') && last.Differences.Contains("22") && last.Differences.Contains("24"));
        var options = ScheduleDefaults.SaveOptions(pawn);
        context.Check($"the menu has each and a new one: {string.Join(", ", options.Select(option => option.Label))}", options.Count == before + 2);
        options[before].action();
        context.Check("updating adds none", ScheduleDefaults.All(pawn).Count == before + 1 && ScheduleDefaults.All(pawn).Last().Same);
        return Task.CompletedTask;
    });

    private static Command_Action SetButton(
        ISelectable selected
    ) => selected.GetGizmos().OfType<Command_Action>().FirstOrDefault(command => command.icon != null && command.icon == ContentFinder<Texture2D>.Get("UI/Defaults_SaveCommand") &&
                                                                             command.defaultLabel.StartsWith("Ordo_Tweaks_Defaults_Set".Translate("").ToString().Substring(0, 14)));

    private static Task DefaultsButtons(
        ScenarioContext context
    ) => WithDefaults(async () =>
    {
        var heater = context.Build(ThingDef.Named("Heater"), 0, 0);
        var temperature = heater.TryGetComp<CompTempControl>();
        temperature.TargetTemperature = Settings.GetValue<float>(Settings.TARGET_TEMP_HEATER);
        context.Check("a heater at the default has the button, disabled", SetButton(heater) is { Disabled: true });
        temperature.TargetTemperature = 13f;
        var cooler = Settings.GetValue<float>(Settings.TARGET_TEMP_COOLER);
        SetButton(heater)?.action();
        context.Check($"it sets the heaters' default only: {Settings.GetValue<float>(Settings.TARGET_TEMP_HEATER)}",
            Mathf.Abs(Settings.GetValue<float>(Settings.TARGET_TEMP_HEATER) - 13f) < 0.01f && Mathf.Abs(Settings.GetValue<float>(Settings.TARGET_TEMP_COOLER) - cooler) < 0.01f);
        var next = context.Build(ThingDef.Named("Heater"), 3, 0).TryGetComp<CompTempControl>();
        context.Check($"a new heater starts with it: {next.TargetTemperature}", Mathf.Abs(next.TargetTemperature - 13f) < 0.01f);

        var zone = new Zone_Growing(context.Map.zoneManager);
        context.Map.zoneManager.RegisterZone(zone);
        zone.AddCell(context.Cell(0, 4));
        var plants = DefDatabase<ThingDef>.AllDefs.Where(def => def.plant is { Sowable: true }).ToList();
        var other = plants.First(plant => SetDefaults.CanBeDefault(plant) && plant != Settings.Get<ThingDef>(Settings.PLANT_TYPE));
        zone.SetPlantDefToGrow(other);
        // The game's own plant button throws for a zone that isn't selected
        Find.Selector.ClearSelection();
        Find.Selector.Select(zone);
        SetButton(zone)?.action();
        context.Check($"a growing zone sets the plant: {Settings.Get<ThingDef>(Settings.PLANT_TYPE)}", Settings.Get<ThingDef>(Settings.PLANT_TYPE) == other);
        zone.SetPlantDefToGrow(ThingDef.Named("Plant_Devilstrand"));
        context.Check($"not one that needs research: {SetButton(zone)?.disabledReason}", SetButton(zone) is { Disabled: true });

        await WithSetting("SetDefaults", "false", () =>
        {
            context.Check("no buttons with the setting off", SetButton(heater) == null && SetButton(zone) == null);
            return Task.CompletedTask;
        });
    });

    private static Task DefaultsMechGroups(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var mechanitor = context.Mechanitor(0, 0);
        context.ControlledMech("Mech_Lifter", mechanitor, 2, 0);
        var group = mechanitor.mechanitor.controlGroups[0];
        var mode = DefDatabase<MechWorkModeDef>.AllDefs.First(def => def != Settings.Get<MechWorkModeDef>(Settings.MECH_WORK_MODE_FIRST));
        var second = Settings.Get<MechWorkModeDef>(Settings.MECH_WORK_MODE_SECOND);
        group.SetWorkMode(mode);
        FloatMenuOption Ours() => MechanitorControlGroupGizmo.GetWorkModeOptions(group).FirstOrDefault(option => option.Label.Contains("default"));
        context.Check($"the group's menu offers it: {Ours()?.Label}", Ours() != null);
        Ours()?.action();
        context.Check("it's the first group's default, not the second's",
            Settings.Get<MechWorkModeDef>(Settings.MECH_WORK_MODE_FIRST) == mode && Settings.Get<MechWorkModeDef>(Settings.MECH_WORK_MODE_SECOND) == second);
        context.Check("and isn't offered again", Ours() == null);
        return Task.CompletedTask;
    });

    private static Task DefaultsMedicine(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        context.Keep(() => Find.PlaySettings.defaultCareForColonist);
        context.Keep(() => Find.PlaySettings.defaultCareForWildlife);
        SetDefaults.SaveMedicine();
        context.Check("saved, nothing differs", SetDefaults.MedicineChanges().Count == 0);
        var was = Find.PlaySettings.defaultCareForWildlife;
        Find.PlaySettings.defaultCareForWildlife = was == MedicalCareCategory.NoCare ? MedicalCareCategory.NoMeds : MedicalCareCategory.NoCare;
        var changes = SetDefaults.MedicineChanges();
        context.Check($"one kind of patient differs: {string.Join(", ", changes.Select(change => change.Label))}", changes.Count == 1 && changes[0].Default == was);
        SetDefaults.ResetMedicine();
        context.Check("reset, it's back", Find.PlaySettings.defaultCareForWildlife == was && SetDefaults.MedicineChanges().Count == 0);
        return Task.CompletedTask;
    });

    private static Task DefaultsDraw(
        ScenarioContext context
    ) => WithDefaults(async () =>
    {
        var errors = ScenarioRunner.LoggedErrorCount();
        var pawn = context.Colonist(0, 0);
        ScheduleDefaults.SaveNew(pawn);
        pawn.timetable.SetAssignment(12, TimeAssignmentDefOf.Joy);
        try
        {
            foreach (var tab in new[] { "Work", "Schedule" })
            {
                Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed(tab), false);
                await context.Frames(10);
                await context.Screenshot("tweaks_defaults_" + tab.ToLowerInvariant());
            }

            Find.WindowStack.Add(new FloatMenu(ScheduleDefaults.SaveOptions(pawn)));
            await context.Frames(5);
            await context.Screenshot("tweaks_defaults_schedule_menu");
            Find.WindowStack.TryRemove(typeof(FloatMenu), false);
            Find.MainTabsRoot.EscapeCurrentTab(false);

            var medicine = new Dialog_MedicalDefaults();
            Find.WindowStack.Add(medicine);
            await context.Frames(5);
            await context.Screenshot("tweaks_defaults_medicine");
            medicine.Close(false);

            var heater = context.Build(ThingDef.Named("Heater"), 3, 0);
            heater.TryGetComp<CompTempControl>().TargetTemperature = 13f;
            Stage.Select(heater);
            await context.Frames(5);
            await context.Screenshot("tweaks_defaults_heater");
            context.Check("all drew", ScenarioRunner.LoggedErrorCount() == errors);
        }
        finally
        {
            Find.WindowStack.TryRemove(typeof(FloatMenu), false);
            Find.WindowStack.TryRemove(typeof(Dialog_MedicalDefaults), false);
            Find.MainTabsRoot.EscapeCurrentTab(false);
            Find.Selector.ClearSelection();
        }
    });
}
