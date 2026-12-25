using System;
using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Faction Territories redraws its territory map mode whenever a settlement, destroyed settlement, site or outpost is added
/// to or removed from the world (<c>WorldRefresh.Notify</c>, at most once per 60 ticks), and on its other world events.
/// The redraw (<c>FactionTerritoriesUtility.RequestRegenerateInternal</c>: clear the map mode's cache, then Map Mode
/// Framework's <c>RegenerateNow</c>, which rebuilds the current map mode's regions) runs inside a game tick even while the
/// colony map is shown and nothing of it can be seen. In the player's colony one took 333 ms.
/// - While the world isn't rendered, a prefix skips the redraw and remembers it (and whether any asked to clear the cache).
/// - A postfix on Map Mode Framework's per-frame <c>MapModeComponent.GameComponentUpdate</c> runs it once when the world is
///   shown again, before anything is drawn.
/// - Gameplay doesn't read the map mode: territory ownership (incidents, caravans, incursions) comes from
///   <c>TerritoryOwnershipCache</c>, which Faction Territories marks dirty before asking for the redraw and rebuilds on the
///   next question, as before.
/// - Calls from another thread go through: the original queues them for the main thread itself.
/// </summary>
[StaticConstructorOnStartup]
public static class FactionTerritoriesDeferredRedraw
{
    private const string RegenerateName = "FactionTerritories.FactionTerritoriesUtility:RequestRegenerateInternal";
    private const string MapModeUpdateName = "MapModeFramework.MapModeComponent:GameComponentUpdate";

    private static readonly Action<bool> Regenerate;

    // A redraw was asked for while the world wasn't shown, and whether any of those asks cleared the cache
    private static bool pending;
    private static bool pendingClear;

    // Running the deferred redraw, which the prefix lets through
    private static bool running;

    static FactionTerritoriesDeferredRedraw()
    {
        if (!ModsConfig.IsActive("jaeger972.factionterritories"))
        {
            return;
        }

        var regenerate = AccessTools.Method(RegenerateName);
        var update = AccessTools.Method(MapModeUpdateName);
        if (regenerate == null || update == null)
        {
            Log.Warning($"[Tweaks] Couldn't find {(regenerate == null ? RegenerateName : MapModeUpdateName)}; Faction Territories redraws its map mode during play as before.");
            return;
        }

        Regenerate = AccessTools.MethodDelegate<Action<bool>>(regenerate);
        var harmony = new Harmony(typeof(FactionTerritoriesDeferredRedraw).Namespace);
        // The postfix first: without it, a skipped redraw would never run
        if (harmony.TryPatch(update, MapModeUpdateName, "Faction Territories' redraw isn't deferred while the world map is closed",
                postfix: new HarmonyMethod(typeof(FactionTerritoriesDeferredRedraw), nameof(Postfix_MapModeUpdate))))
        {
            harmony.TryPatch(regenerate, RegenerateName, "Faction Territories redraws its map mode during play while the world map is closed",
                prefix: new HarmonyMethod(typeof(FactionTerritoriesDeferredRedraw), nameof(Prefix_Regenerate)));
        }
    }

    public static bool Prefix_Regenerate(
        bool clearCache
    )
    {
        if (running || !UnityData.IsInMainThread || WorldRendererUtility.WorldRendered)
        {
            return true;
        }

        pending = true;
        pendingClear |= clearCache;
        return false;
    }

    public static void Postfix_MapModeUpdate()
    {
        if (!pending || !WorldRendererUtility.WorldRendered)
        {
            return;
        }

        var clear = pendingClear;
        pending = false;
        pendingClear = false;
        running = true;
        try
        {
            Regenerate(clear);
        }
        finally
        {
            running = false;
        }
    }

    /// <summary>Whether a redraw is waiting for the world to be shown. For scenarios.</summary>
    public static bool Pending => pending;
}
