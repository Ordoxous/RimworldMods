using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Verse;

namespace Ordo.AllowedThings;

public sealed class FilterPreset : IExposable
{
    // What storages that follow it are saved with, so it can be renamed
    public string Id = NewId();
    public string Name = "";
    public FilterSnapshot Snapshot = new();

    private static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 12);

    public void ExposeData()
    {
        Scribe_Values.Look(ref Id, "id");
        Scribe_Values.Look(ref Name, "name", "");
        Scribe_Deep.Look(ref Snapshot, "filter");
        Snapshot ??= new FilterSnapshot();
        Id ??= NewId();
    }
}

/// <summary>
/// The player's saved filters, for every save. In a file of their own beside the mod settings, which are written on every
/// small change.
/// </summary>
public static class Presets
{
    private static List<FilterPreset> all;

    private static string FilePath => Path.Combine(GenFilePaths.ConfigFolderPath, "AllowedThings_Presets.xml");

    public static IEnumerable<FilterPreset> All => (all ??= Read(FilePath)).OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase);

    public static FilterPreset Named(
        string name
    ) => All.FirstOrDefault(preset => string.Equals(preset.Name, name, StringComparison.CurrentCultureIgnoreCase));

    public static FilterPreset WithId(
        string id
    ) => id == null ? null : All.FirstOrDefault(preset => preset.Id == id);

    // Replaces the one of that name, for the storages that follow it too
    public static FilterPreset Save(
        string name,
        FilterSnapshot snapshot
    )
    {
        var preset = Named(name);
        if (preset == null)
            all.Add(preset = new FilterPreset());
        preset.Name = name;
        Replace(preset, snapshot);
        return preset;
    }

    public static void Replace(
        FilterPreset preset,
        FilterSnapshot snapshot
    )
    {
        preset.Snapshot = snapshot;
        Write(FilePath, all);
        Following.Sync(preset);
    }

    public static void Rename(
        FilterPreset preset,
        string name
    )
    {
        preset.Name = name;
        Write(FilePath, all);
    }

    public static void Delete(
        FilterPreset preset
    )
    {
        all.Remove(preset);
        Following.Forget(preset);
        Write(FilePath, all);
    }

    public static void Write(
        string path,
        List<FilterPreset> presets
    )
    {
        try
        {
            SafeSaver.Save(path, "AllowedThingsPresets", () => Scribe_Collections.Look(ref presets, "presets", LookMode.Deep));
        }
        catch (Exception e)
        {
            Scribe.ForceStop();
            Log.Error($"[AllowedThings] Could not save the presets to {path}: {e}");
        }
    }

    public static List<FilterPreset> Read(
        string path
    )
    {
        List<FilterPreset> presets = null;
        if (!File.Exists(path))
            return new List<FilterPreset>();

        try
        {
            Scribe.loader.InitLoading(path);
            Scribe_Collections.Look(ref presets, "presets", LookMode.Deep);
            Scribe.loader.FinalizeLoading();
        }
        catch (Exception e)
        {
            Scribe.ForceStop();
            // The next save would overwrite it
            var kept = path + ".broken";
            File.Copy(path, kept, true);
            Log.Error($"[AllowedThings] Could not read the presets. The file was kept as {kept}: {e}");
            return new List<FilterPreset>();
        }

        return presets?.Where(preset => preset != null).ToList() ?? new List<FilterPreset>();
    }
}
