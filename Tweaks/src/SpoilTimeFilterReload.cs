using System;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Perishable Spoil Time Filter keeps each filter's spoil-time range in a world component. Its postfixes on
/// <c>ThingFilter.CopyAllowancesFrom</c> and <c>ThingFilter.ExposeData</c> skip the work only when <c>Find.World</c> is null.
/// Loading a save from inside a game first runs <c>MemoryUtility.ClearAllMapsAndWorld</c>, which nulls every reference
/// field of the old world, its component list too, but leaves that world in place, and then constructs the new
/// <c>Game</c>. When a mod copies filters while the game is being constructed (Defaults does, for its default apparel
/// policies), the postfix finds the half-cleared world, <c>World.GetComponent</c> throws, the new game is never made, and
/// the load drops to the main menu. This skips those postfixes while the world has no component list or no spoil-time
/// component. Nothing is lost: the filters made then belong to a game the save replaces, and the old world is
/// discarded. Patched by name: Tweaks doesn't reference the mod.
/// </summary>
[StaticConstructorOnStartup]
public static class SpoilTimeFilterReload
{
    private const string PackageId = "SimplePhysics.PerishableSpoilTimeFilter";
    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    private static readonly Type WorldComponentType =
        Active ? AccessTools.TypeByName("PerishableSpoilTimeFilter.MyWorldComponent") : null;

    static SpoilTimeFilterReload()
    {
        if (!Active)
        {
            return;
        }

        if (WorldComponentType == null)
        {
            Log.Warning("[Tweaks] Perishable Spoil Time Filter's MyWorldComponent wasn't found; loading a save from inside a game may still fail.");
            return;
        }

        var harmony = new Harmony(typeof(SpoilTimeFilterReload).Namespace);
        var prefix = new HarmonyMethod(typeof(SpoilTimeFilterReload), nameof(Prefix_SkipWithoutWorld));
        harmony.TryPatch(
            AccessTools.Method("PerishableSpoilTimeFilter.HarmonyPatches:CopyAllowancesFrom_Postfix"),
            "PerishableSpoilTimeFilter.HarmonyPatches.CopyAllowancesFrom_Postfix",
            "loading a save from inside a game can fail and drop to the main menu",
            prefix: prefix
        );
        harmony.TryPatch(
            AccessTools.Method("PerishableSpoilTimeFilter.HarmonyPatches:ExposeData_Postfix"),
            "PerishableSpoilTimeFilter.HarmonyPatches.ExposeData_Postfix",
            "saving or loading a filter while the world is half cleared can throw",
            prefix: prefix
        );
    }

    /// <summary>True when the spoil-time postfixes can run: there's no world (they skip it themselves), or a whole one.</summary>
    public static bool WorldUsable()
    {
        var world = Find.World;
        return world == null || world.components != null && world.GetComponent(WorldComponentType) != null;
    }

    public static bool Prefix_SkipWithoutWorld() => !TweaksSettings.SpoilTimeFilterReload || WorldUsable();
}
