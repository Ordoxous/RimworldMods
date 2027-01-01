using System;
using System.IO;
using Verse;

namespace Ordo;

// Compiled into every mod whose About.xml has incompatibleWith (see Directory.Build.targets), as a mod made of others has.
// Internal, so each mod has its own copy and no mod depends on another's.
internal static class OldSettings
{
    private static readonly string ModName = typeof(OldSettings).Assembly.GetName().Name;

    // A part's settings from when it was a mod of its own, copied at the first start. Call it before GetSettings. The old
    // file stays as it is.
    public static void Bring(
        ModContentPack content,
        string oldMod,
        string modClass
    )
    {
        var file = LoadedModManager.GetSettingsFilename(content.FolderName, modClass);
        var old = LoadedModManager.GetSettingsFilename(oldMod, modClass);
        if (File.Exists(file) || !File.Exists(old))
            return;
        try
        {
            File.Copy(old, file);
            Log.Message($"[{ModName}] Brought the settings of {oldMod} over.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"[{ModName}] Couldn't bring the settings of {oldMod} over: {e.Message}");
        }
    }
}
