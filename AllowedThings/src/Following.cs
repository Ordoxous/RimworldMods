using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// Storages that follow a preset: when it's changed, they change with it. The preset's id is saved inside the storage's own
/// settings, only for those that follow one. The game skips what it doesn't know there, so the mod can still be removed.
/// </summary>
public static class Following
{
    private const string SaveLabel = "Ordo_AllowedThings_preset";

    private static readonly ConditionalWeakTable<StorageSettings, string> Ids = new();

    public static void Patch(
        Harmony harmony
    )
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(StorageSettings), nameof(StorageSettings.ExposeData)),
            "StorageSettings.ExposeData",
            "storages stop following their preset when a game is loaded",
            postfix: new HarmonyMethod(typeof(Following), nameof(Postfix_Expose))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(StorageSettings), nameof(StorageSettings.CopyFrom)),
            "StorageSettings.CopyFrom",
            "a copy of a storage doesn't follow its preset",
            postfix: new HarmonyMethod(typeof(Following), nameof(Postfix_Copy))
        );
    }

    // Null too when the preset is gone, or is on another computer
    public static FilterPreset PresetOf(
        StorageSettings settings
    ) => settings == null ? null : Presets.WithId(IdOf(settings));

    public static void Follow(
        StorageSettings settings,
        FilterPreset preset
    )
    {
        SetId(settings, preset.Id);
        ApplyTo(settings, preset.Snapshot);
    }

    public static void Stop(
        StorageSettings settings
    ) => SetId(settings, null);

    public static List<Storage> Followers(
        FilterPreset preset
    ) => Current.ProgramState != ProgramState.Playing
        ? new List<Storage>()
        : Storage.On(Find.Maps).Where(storage => IdOf(storage.Settings) == preset.Id).ToList();

    public static void Sync(
        FilterPreset preset
    )
    {
        foreach (var storage in Followers(preset))
            ApplyTo(storage.Settings, preset.Snapshot);
    }

    public static void Forget(
        FilterPreset preset
    )
    {
        foreach (var storage in Followers(preset))
            Stop(storage.Settings);
    }

    // Can be undone in the storage's own panel
    public static void ApplyTo(
        StorageSettings settings,
        FilterSnapshot snapshot
    ) => FilterMenu.Apply(FilterModel.For(settings), snapshot);

    private static string IdOf(
        StorageSettings settings
    ) => Ids.TryGetValue(settings, out var id) ? id : null;

    private static void SetId(
        StorageSettings settings,
        string id
    )
    {
        Ids.Remove(settings);
        if (id != null)
            Ids.Add(settings, id);
    }

    public static void Postfix_Expose(
        StorageSettings __instance
    )
    {
        var id = IdOf(__instance);
        Scribe_Values.Look(ref id, SaveLabel);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            SetId(__instance, id);
    }

    // The copy and paste buttons, linking shelves, and building what a blueprint planned
    public static void Postfix_Copy(
        StorageSettings __instance,
        StorageSettings other
    ) => SetId(__instance, IdOf(other));
}
