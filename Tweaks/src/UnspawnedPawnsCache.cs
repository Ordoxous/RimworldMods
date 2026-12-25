using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// <c>MapPawns.AllPawnsUnspawned</c> (and through it <c>AllPawns</c>, which prisoners, colonists, factions and many mods'
/// checks read) walks every thing holder on the map and collects every thing they hold, items included, to keep the pawns.
/// In the player's colony it was asked about 250 times a second at about 0.1 ms each, a sixth of each tick.
/// - A prefix answers from a per-map copy of the last result, refilled when stale: after any thing holder or pawn is added
///   to or removed from a container (<c>ThingOwner.NotifyAdded</c>/<c>NotifyRemoved</c>) or spawns or despawns
///   (<c>ListerThings.Add</c>/<c>Remove</c>), and in any case after 60 ticks, or a second while paused, for whatever changes
///   without those (a map component or passing ship holding pawns, a container that doesn't notify).
/// - Pawns that died since are left out on each answer, as the original does.
/// - The answer goes into the same list the original fills, so callers see what they did before.
/// - Main thread only, as the original asserts.
/// </summary>
[StaticConstructorOnStartup]
public static class UnspawnedPawnsCache
{
    private const int MaxAgeTicks = 60;
    private const float MaxAgeSeconds = 1f;

    private sealed class Entry
    {
        public readonly List<Pawn> Pawns = new();
        public int Version = -1;
        public int Tick;
        public float Time;
    }

    private static readonly ConditionalWeakTable<MapPawns, Entry> Entries = new();
    private static readonly AccessTools.FieldRef<MapPawns, List<Pawn>> Result = AccessTools.FieldRefAccess<MapPawns, List<Pawn>>("allPawnsUnspawnedResult");

    // Bumped by every change that can move a pawn in or out of a container
    private static int version;

    // Set while the original runs, so the postfix knows to store its result
    private static Entry filling;

    static UnspawnedPawnsCache()
    {
        var harmony = new Harmony(typeof(UnspawnedPawnsCache).Namespace);
        const string lost = "pawn lists aren't cached";
        // The invalidations first: without them the cache would answer stale
        var ok = harmony.TryPatch(AccessTools.Method(typeof(ThingOwner), "NotifyAdded"), "ThingOwner.NotifyAdded", lost,
                     postfix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Postfix_Changed)))
                 & harmony.TryPatch(AccessTools.Method(typeof(ThingOwner), "NotifyRemoved"), "ThingOwner.NotifyRemoved", lost,
                     postfix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Postfix_Changed)))
                 & harmony.TryPatch(AccessTools.Method(typeof(ListerThings), nameof(ListerThings.Add)), "ListerThings.Add", lost,
                     postfix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Postfix_ListerChanged)))
                 & harmony.TryPatch(AccessTools.Method(typeof(ListerThings), nameof(ListerThings.Remove)), "ListerThings.Remove", lost,
                     postfix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Postfix_ListerChanged)));
        if (ok && Result != null)
        {
            harmony.TryPatch(AccessTools.PropertyGetter(typeof(MapPawns), nameof(MapPawns.AllPawnsUnspawned)), "MapPawns.AllPawnsUnspawned", lost,
                prefix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Prefix_AllPawnsUnspawned)),
                postfix: new HarmonyMethod(typeof(UnspawnedPawnsCache), nameof(Postfix_AllPawnsUnspawned)));
        }
    }

    public static void Postfix_Changed(
        Thing item
    )
    {
        if (item is IThingHolder)
        {
            version++;
        }
    }

    public static void Postfix_ListerChanged(
        Thing t
    )
    {
        if (t is IThingHolder)
        {
            version++;
        }
    }

    public static bool Prefix_AllPawnsUnspawned(
        MapPawns __instance,
        ref List<Pawn> __result
    )
    {
        filling = null;
        if (!UnityData.IsInMainThread || !TweaksSettings.CacheUnspawnedPawns)
        {
            return true;
        }

        var entry = Entries.GetOrCreateValue(__instance);
        if (!Fresh(entry))
        {
            filling = entry;
            return true;
        }

        var result = Result(__instance);
        result.Clear();
        foreach (var pawn in entry.Pawns)
        {
            if (!pawn.Dead)
            {
                result.Add(pawn);
            }
        }

        __result = result;
        return false;
    }

    public static void Postfix_AllPawnsUnspawned(
        List<Pawn> __result
    )
    {
        var entry = filling;
        if (entry == null)
        {
            return;
        }

        filling = null;
        entry.Pawns.Clear();
        entry.Pawns.AddRange(__result);
        entry.Version = version;
        entry.Tick = Find.TickManager?.TicksGame ?? 0;
        entry.Time = Time.realtimeSinceStartup;
    }

    private static bool Fresh(
        Entry entry
    )
    {
        if (entry.Version != version)
        {
            return false;
        }

        var tickManager = Find.TickManager;
        return tickManager is { Paused: false }
            ? tickManager.TicksGame - entry.Tick is >= 0 and < MaxAgeTicks
            : Time.realtimeSinceStartup - entry.Time < MaxAgeSeconds;
    }

    /// <summary>Drops every cached answer. For scenarios.</summary>
    public static void Clear() => version++;
}
