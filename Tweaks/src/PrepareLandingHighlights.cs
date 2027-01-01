using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Prepare Landing's filtered tiles stay highlighted on the world map after its window closes, to fly a gravship to one.
/// The mod clears them in <c>MainWindow.PostClose</c>, and the window also closes when the world map does (so on the way to
/// the pilot console), and with Escape, in its postfix on <c>World.WorldUpdate</c>, which forgets the filtered tiles too.
/// While either runs, during play, its two clearing methods are skipped. Its Clear Filtered Tiles buttons, a new filter and
/// loading a save still clear them.
/// </summary>
[StaticConstructorOnStartup]
public static class PrepareLandingHighlights
{
    public static readonly bool Active = ModsConfig.IsActive("m00nl1ght.unofficialupdates.preparelanding");

    // How many of the methods that close the window are running: Escape's closes it through PostClose
    private static int closing;

    static PrepareLandingHighlights()
    {
        if (!Active)
            return;

        const string lost = "Prepare Landing's highlighted tiles are cleared when its window closes";
        var harmony = new Harmony(typeof(PrepareLandingHighlights).Namespace);
        foreach (var name in new[] { "PrepareLanding.MainWindow:PostClose", "PrepareLanding.Patches.PatchWorldUpdate:WorldUpdatePostFix" })
        {
            harmony.TryPatch(AccessTools.Method(name), name, lost,
                prefix: new HarmonyMethod(typeof(PrepareLandingHighlights), nameof(Prefix_Closing)),
                finalizer: new HarmonyMethod(typeof(PrepareLandingHighlights), nameof(Finalizer_Closing)));
        }

        foreach (var name in new[] { "PrepareLanding.Core.Gui.World.TileHighlighter:RemoveAllTiles", "PrepareLanding.WorldTileFilter:ClearMatchingTiles" })
        {
            harmony.TryPatch(AccessTools.Method(name), name, lost,
                prefix: new HarmonyMethod(typeof(PrepareLandingHighlights), nameof(Prefix_Clear)));
        }
    }

    public static void Prefix_Closing() => closing++;

    public static void Finalizer_Closing() => closing--;

    public static bool Prefix_Clear() =>
        closing == 0 || Current.ProgramState != ProgramState.Playing || !TweaksSettings.PrepareLandingKeepHighlights;
}
