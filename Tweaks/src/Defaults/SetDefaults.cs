using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.Tweaks;

/// <summary>
/// With 1trickPwnyta's Defaults: small settings that new things and new games start with can be set from the game, where they're
/// used, instead of in its settings: the temperature of a heater or cooler, a growing zone's plant, a mech group's work mode and
/// the medicine of each kind of patient. Work priorities and schedules have files of their own.
/// </summary>
[StaticConstructorOnStartup]
public static class SetDefaults
{
    // The names of PlaySettings' defaultCareFor fields and Defaults' own, with what the game's window calls them
    private static readonly string[] Patients =
    [
        "Colonist MedGroupColonists", "Prisoner MedGroupPrisoners", "Slave MedGroupSlaves", "Ghouls MedGroupGhouls", "TamedAnimal MedGroupTamedAnimals",
        "FriendlyFaction MedGroupFriendlyFaction", "NeutralFaction MedGroupNeutralFaction", "HostileFaction MedGroupHostileFaction",
        "NoFaction MedGroupNoFaction", "Wildlife MedGroupWildlife", "Entities MedGroupEntities"
    ];

    // The mark Defaults has on its own buttons of this kind
    private static readonly Texture2D SaveIcon = ModDefaults.Active ? ContentFinder<Texture2D>.Get("UI/Defaults_SaveCommand") : null;
    private static readonly Color IconColor = new(0.8f, 0.8f, 0.8f);

    static SetDefaults()
    {
        if (!ModDefaults.Active)
            return;
        var harmony = new Harmony(typeof(SetDefaults).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(CompTempControl), nameof(CompTempControl.CompGetGizmosExtra)),
            "CompTempControl.CompGetGizmosExtra",
            "heaters and coolers have no button to set the default temperature",
            postfix: new HarmonyMethod(typeof(SetDefaults), nameof(Postfix_TemperatureGizmos))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Zone_Growing), nameof(Zone_Growing.GetGizmos)),
            "Zone_Growing.GetGizmos",
            "growing zones have no button to set the default plant",
            postfix: new HarmonyMethod(typeof(SetDefaults), nameof(Postfix_GrowingGizmos))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(MechanitorControlGroupGizmo), nameof(MechanitorControlGroupGizmo.GetWorkModeOptions)),
            "MechanitorControlGroupGizmo.GetWorkModeOptions",
            "a mech group's work mode can't be made the default",
            postfix: new HarmonyMethod(typeof(SetDefaults), nameof(Postfix_WorkModeOptions))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_MedicalDefaults), nameof(Dialog_MedicalDefaults.DoWindowContents)),
            "Dialog_MedicalDefaults.DoWindowContents",
            "the medicine settings can't be made the default for new games",
            postfix: new HarmonyMethod(typeof(SetDefaults), nameof(Postfix_MedicineWindow))
        );
    }

    // ---- Heaters and coolers. Defaults itself makes the game's reset button go to its default. ----

    public static IEnumerable<Gizmo> Postfix_TemperatureGizmos(
        IEnumerable<Gizmo> result,
        CompTempControl __instance
    )
    {
        foreach (var gizmo in result)
            yield return gizmo;
        if (TweaksSettings.SetDefaults && ModDefaults.CanSet(ModDefaults.Misc) && __instance.parent is Building_Heater or Building_Cooler)
            yield return TemperatureCommand(__instance);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Command TemperatureCommand(
        CompTempControl comp
    )
    {
        var key = comp.parent is Building_Heater ? Settings.TARGET_TEMP_HEATER : Settings.TARGET_TEMP_COOLER;
        var kind = (comp.parent is Building_Heater ? "Ordo_Tweaks_Defaults_Heaters" : "Ordo_Tweaks_Defaults_Coolers").Translate().ToString();
        var now = comp.TargetTemperature;
        var was = Settings.GetValue<float>(key);
        // With the temperature in the label, so those set differently aren't merged into one button
        return Button(now.ToStringTemperature("F0"), kind, was.ToStringTemperature("F0"), Mathf.Abs(now - was) < 0.05f, null, () => SetTemperature(key, now));
    }

    // Selecting ten coolers does this ten times, and each save writes the whole settings file
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetTemperature(
        string key,
        float temperature
    )
    {
        if (Mathf.Abs(Settings.GetValue<float>(key) - temperature) < 0.05f)
            return;
        Settings.SetValue(key, temperature);
        ModDefaults.Save();
    }

    // ---- Growing zones ----

    public static IEnumerable<Gizmo> Postfix_GrowingGizmos(
        IEnumerable<Gizmo> result,
        Zone_Growing __instance
    )
    {
        foreach (var gizmo in result)
            yield return gizmo;
        if (TweaksSettings.SetDefaults && ModDefaults.CanSet(ModDefaults.Misc) && __instance.GetPlantDefToGrow() is { } plant)
            yield return PlantCommand(plant);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Command PlantCommand(
        ThingDef plant
    )
    {
        var was = Settings.Get<ThingDef>(Settings.PLANT_TYPE);
        return Button(plant.LabelCap, "Ordo_Tweaks_Defaults_GrowingZones".Translate(), was?.label ?? "None".Translate(), was == plant,
            CanBeDefault(plant) ? null : "Ordo_Tweaks_Defaults_PlantNotFromStart".Translate().ToString(), () => SetPlant(plant));
    }

    // The plants Defaults offers: any zone can grow them from the start of a game
    public static bool CanBeDefault(
        ThingDef plant
    ) => plant.plant.sowTags.Contains("Ground") && !plant.plant.RequiresPollution &&
         (plant.plant.sowResearchPrerequisites == null || plant.plant.sowResearchPrerequisites.Any(project => project.defName == "RR_Agriculture"));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetPlant(
        ThingDef plant
    )
    {
        if (Settings.Get<ThingDef>(Settings.PLANT_TYPE) == plant)
            return;
        Settings.Set(Settings.PLANT_TYPE, plant);
        ModDefaults.Save();
    }

    private static Command Button(
        string value,
        string kind,
        string was,
        bool same,
        string cannot,
        Action set
    )
    {
        var command = new Command_Action
        {
            defaultLabel = "Ordo_Tweaks_Defaults_Set".Translate(value),
            defaultDesc = "Ordo_Tweaks_Defaults_SetDesc".Translate(kind, value, was),
            icon = SaveIcon,
            defaultIconColor = IconColor,
            action = set
        };
        if (same)
            command.Disable("Ordo_Tweaks_Defaults_Already".Translate());
        else if (cannot != null)
            command.Disable(cannot);
        return command;
    }

    // ---- Mech groups: the menu of the group's button, and of the work mode column in the mechs tab ----

    public static IEnumerable<FloatMenuOption> Postfix_WorkModeOptions(
        IEnumerable<FloatMenuOption> result,
        MechanitorControlGroup controlGroup
    )
    {
        foreach (var option in result)
            yield return option;
        if (TweaksSettings.SetDefaults && ModDefaults.CanSet(ModDefaults.Misc) && WorkModeOption(controlGroup) is { } ours)
            yield return ours;
    }

    // Defaults has one for the first group, one for the second and one for all others
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FloatMenuOption WorkModeOption(
        MechanitorControlGroup group
    )
    {
        var key = group.Index switch
        {
            1 => Settings.MECH_WORK_MODE_FIRST,
            2 => Settings.MECH_WORK_MODE_SECOND,
            _ => Settings.MECH_WORK_MODE_ADDITIONAL
        };
        var was = Settings.Get<MechWorkModeDef>(key);
        var mode = group.WorkMode;
        if (was == mode)
            return null;
        var label = group.Index <= 2 ? "Ordo_Tweaks_Defaults_MechGroup".Translate(mode.LabelCap, group.Index) : "Ordo_Tweaks_Defaults_MechOtherGroups".Translate(mode.LabelCap);
        return new FloatMenuOption(label, () => SetWorkMode(key, mode))
        {
            tooltip = "Ordo_Tweaks_Defaults_MechTip".Translate(was?.LabelCap ?? "None".Translate())
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetWorkMode(
        string key,
        MechWorkModeDef mode
    )
    {
        Settings.Set(key, mode);
        ModDefaults.Save();
    }

    // ---- Medicine: two icons beside the title of the game's window ----

    public static void Postfix_MedicineWindow(
        Rect inRect
    )
    {
        if (!TweaksSettings.SetDefaults || !ModDefaults.On(ModDefaults.Medicine))
            return;
        var changes = MedicineChanges();
        // Left of the window's close button
        var icon = new Rect(inRect.xMax - 24f - 24f, inRect.y + 4f, 24f, 24f);
        if (ModDefaults.CanSet(ModDefaults.Medicine) &&
            MedicineIcon(icon, TexButton.Save, "Ordo_Tweaks_Defaults_MedicineSet", changes, false))
        {
            SaveMedicine();
            Messages.Message("Ordo_Tweaks_Defaults_MedicineSaved".Translate(), MessageTypeDefOf.PositiveEvent, false);
        }

        icon.x -= 28f;
        if (ModDefaults.CanLoad(ModDefaults.Medicine) && MedicineIcon(icon, TexButton.HotReloadDefs, "Ordo_Tweaks_Defaults_MedicineReset", changes, true))
            ResetMedicine();
    }

    private static bool MedicineIcon(
        Rect rect,
        Texture2D texture,
        string tip,
        List<(string Label, MedicalCareCategory Now, MedicalCareCategory Default)> changes,
        bool toDefault
    )
    {
        if (Mouse.IsOver(rect))
        {
            var lines = changes.Select(change => toDefault
                ? "Ordo_Tweaks_Defaults_Change".Translate(change.Label, change.Now.GetLabel(), change.Default.GetLabel()).ToString()
                : "Ordo_Tweaks_Defaults_Change".Translate(change.Label, change.Default.GetLabel(), change.Now.GetLabel()).ToString());
            TooltipHandler.TipRegion(rect, tip.Translate() + "\n\n" + (changes.Count == 0 ? "Ordo_Tweaks_Defaults_Already".Translate().ToString() : string.Join("\n", lines)));
        }

        return Widgets.ButtonImage(rect, texture, changes.Count > 0 ? Color.white : Color.gray) && changes.Count > 0;
    }

    // Defaults has no setting for those of a DLC that isn't loaded
    public static IEnumerable<(string Name, string Label)> ShownPatients()
    {
        foreach (var patient in Patients)
        {
            var parts = patient.Split(' ');
            if (parts[0] == "Slave" && !ModsConfig.IdeologyActive || parts[0] is "Ghouls" or "Entities" && !ModsConfig.AnomalyActive)
                continue;
            yield return (parts[0], parts[1].Translate());
        }
    }

    private static AccessTools.FieldRef<PlaySettings, MedicalCareCategory> Care(
        string patient
    ) => AccessTools.FieldRefAccess<PlaySettings, MedicalCareCategory>("defaultCareFor" + patient);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<(string Label, MedicalCareCategory Now, MedicalCareCategory Default)> MedicineChanges()
    {
        var changes = new List<(string, MedicalCareCategory, MedicalCareCategory)>();
        foreach (var (name, label) in ShownPatients())
        {
            var now = Care(name)(Find.PlaySettings);
            var known = Settings.GetValue<MedicalCareCategory>("DefaultCareFor" + name);
            if (now != known)
                changes.Add((label, now, known));
        }

        return changes;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SaveMedicine()
    {
        foreach (var (name, _) in ShownPatients())
            Settings.SetValue("DefaultCareFor" + name, Care(name)(Find.PlaySettings));
        ModDefaults.Save();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ResetMedicine()
    {
        foreach (var (name, _) in ShownPatients())
            Care(name)(Find.PlaySettings) = Settings.GetValue<MedicalCareCategory>("DefaultCareFor" + name);
    }
}
