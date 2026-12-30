using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Keeps chance out of a scenario run. Weather is clear and stays so, unless a game condition or the scenario itself changes it.
// The game's random numbers follow from the scenario's name and a seed: started again on every tick, since drawing a frame
// takes random numbers too, and how many frames pass between ticks is up to the computer.
// Not everything repeats: thing IDs and the clock go on from the scenarios before, and they decide on which tick a pawn thinks.
public static class SteadyGame
{
    private static readonly Action<ulong> SetState = AccessTools.MethodDelegate<Action<ulong>>(AccessTools.PropertySetter(typeof(Rand), "StateCompressed"));

    private static bool patched;
    private static bool running;
    private static int seed;
    private static int step;

    public static void Begin(
        string scenario,
        int number
    )
    {
        if (!patched)
        {
            var harmony = new Harmony("Ordo.BridgeTools.SteadyGame");
            harmony.Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.DoSingleTick)), prefix: new HarmonyMethod(typeof(SteadyGame), nameof(Prefix_DoSingleTick)) { priority = Priority.First });
            harmony.Patch(AccessTools.Method(typeof(WeatherDecider), nameof(WeatherDecider.WeatherDeciderTick)), prefix: new HarmonyMethod(typeof(SteadyGame), nameof(Prefix_WeatherDeciderTick)));
            patched = true;
        }

        ClearWeather();
        seed = Gen.HashCombineInt(GenText.StableStringHash(scenario), number);
        step = 0;
        running = true;
        Reseed();
    }

    public static void End()
    {
        if (!running)
        {
            return;
        }

        running = false;
        ClearWeather();
        SetState((uint)DateTime.Now.GetHashCode());
    }

    // Also after waiting for ticks, as frames may have been drawn since the last one
    public static void Reseed()
    {
        if (running)
        {
            SetState((uint)Gen.HashCombineInt(seed, ++step));
        }
    }

    // Not where the biome has no clear weather, such as in orbit
    private static void ClearWeather()
    {
        foreach (var map in Find.Maps)
        {
            if (map.weatherDecider.ClearWeatherAllowed && map.weatherDecider.ForcedWeather == null)
            {
                map.weatherManager.curWeather = WeatherDefOf.Clear;
                map.weatherManager.lastWeather = WeatherDefOf.Clear;
                map.weatherManager.ResetSkyTargetLerpCache();
            }
        }
    }

    public static void Prefix_DoSingleTick() => Reseed();

    public static bool Prefix_WeatherDeciderTick(
        WeatherDecider __instance
    ) => !running || __instance.ForcedWeather != null;
}
