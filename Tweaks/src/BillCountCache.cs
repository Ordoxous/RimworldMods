using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Reuses a bill's "Do until you have X" count for a quarter of a second when the count is asked for outside a game tick,
/// which is the bill tab and the bill dialog drawing their "54/60" labels. Those redraw every frame, and a bill tab like
/// Nice Bill Tab asks for each bill's count several times a frame. During a tick, where pawns decide whether to work a
/// bill, a count is reused for <see cref="MaxAgeTicks"/> of game time: with MultiFloors, an idle pawn's work search counts
/// every bill on every level, and those counts were about 60% of the search (up to 570 ms) in the author's colony.
/// - A count is cheap in vanilla, but mods add to it. Better Workbench Management counts every extra product a bill's
///   "count additional items" filter allows, one full count each (60 for a meal bill that counts every meal), and the MultiFloors
///   fork's BillsAcrossLevels counts each level again. Four such meal bills took the bill tab from 72 to 12 FPS.
/// - Every cached count is dropped when any bill finishes an item (<c>Bill.Notify_IterationCompleted</c>), so a bill
///   can't make more than its target because of a stale count, even one counting another bill's products. Products used up elsewhere are seen up to <see cref="MaxAgeTicks"/> late, so a bill can restart
///   that much later than vanilla's would.
/// - A cached count is dropped when the bill's own counting options change (equipped, tainted, hit points, quality,
///   stuff, stockpile), so the bill dialog shows the new count at once.
/// - It covers every counter's <c>CountProducts</c>, vanilla and modded. Only the outermost call is cached: a counter
///   calling its base, or the fork counting another level, goes straight through.
/// - On a cache answer the original and the patches inside it are skipped. Better Workbench Management's postfix and
///   the fork's are skipped too, and a last postfix puts the cached count back, so another mod's postfix that adds
///   to the count can't add twice.
/// </summary>
[StaticConstructorOnStartup]
public static class BillCountCache
{
    private const float MaxAgeSeconds = 0.25f;

    // How long a count asked for during a tick is reused, in game ticks (about 20 in-game seconds). A bill's own count is
    // dropped when it finishes an item, so it can't overshoot its target; products used up are seen up to this late
    private const int MaxAgeTicks = 1250;

    private const string BetterWorkbenchesCounter = "ImprovedWorkbenches.RecipeWorkerCounter_CountProducts_Detour";

    // The MultiFloors fork's cross-level bill count, found by name: Tweaks may run with the Workshop MultiFloors or none
    private const string LevelsBillsType = "MultiFloors.Ordo.BillsAcrossLevels";
    private static readonly Func<bool> LevelsBillsOn = LevelsBillsSetting();

    private sealed class Entry
    {
        public int Count;
        public float Time;
        public int Tick;
        public CountOptions Options;
    }

    // What a bill counts by. A change here changes the count, so a cached count with other options isn't used
    private readonly struct CountOptions
    {
        private readonly bool equipped;
        private readonly bool tainted;
        private readonly bool stuff;
        private readonly bool acrossLevels;
        private readonly FloatRange hp;
        private readonly QualityRange quality;
        private readonly ISlotGroup group;

        public CountOptions(
            Bill_Production bill
        )
        {
            equipped = bill.includeEquipped;
            tainted = bill.includeTainted;
            stuff = bill.limitToAllowedStuff;
            acrossLevels = LevelsBillsOn();
            hp = bill.hpRange;
            quality = bill.qualityRange;
            group = bill.GetIncludeSlotGroup();
        }

        public bool SameAs(
            in CountOptions other
        ) => equipped == other.equipped && tainted == other.tainted && stuff == other.stuff && acrossLevels == other.acrossLevels
             && hp.min == other.hp.min && hp.max == other.hp.max && quality.min == other.quality.min && quality.max == other.quality.max
             && group == other.group;
    }

    private static readonly ConditionalWeakTable<Bill_Production, Entry> Counts = new();

    // CountProducts calls in progress on this thread, so only the outermost one is cached
    [ThreadStatic] private static int depth;

    // The outermost call in progress was answered from the cache, or will store what it counts
    [ThreadStatic] private static bool answered;
    [ThreadStatic] private static bool storing;
    [ThreadStatic] private static int answer;

    // Inside TickManager.DoSingleTick, where a count's age is game time
    private static int ticking;

    // Whether the fork counts bills across levels, read from its settings; always false without the fork
    private static Func<bool> LevelsBillsSetting()
    {
        // The patch mod over the Workshop MultiFloors has the same switches in a class of its own
        var settings = AccessTools.Field(GenTypes.GetTypeInAnyAssembly("MultiFloors.Ordo.OrdoMod") ?? GenTypes.GetTypeInAnyAssembly("MultiFloors.MultiFloorsModHandler"), "Settings");
        // A property since the fork grouped its settings (its group and its own switch); a field before
        var getter = settings == null ? null : AccessTools.PropertyGetter(settings.FieldType, "BillsAcrossLevels");
        var field = settings == null || getter != null ? null : AccessTools.Field(settings.FieldType, "BillsAcrossLevels");
        if (getter == null && field == null)
        {
            return () => false;
        }

        return () => settings.GetValue(null) is { } value && (bool)(getter != null ? getter.Invoke(value, null) : field.GetValue(value));
    }

    /// <summary>True while a count is being answered from the cache, for postfixes that would otherwise add to it.</summary>
    public static bool Answered => answered;

    static BillCountCache()
    {
        var harmony = new Harmony(typeof(BillCountCache).Namespace);
        const string lost = "bill counts aren't cached for the bill tab";
        var prefix = new HarmonyMethod(typeof(BillCountCache), nameof(Prefix_CountProducts)) { priority = Priority.First };
        var postfix = new HarmonyMethod(typeof(BillCountCache), nameof(Postfix_CountProducts)) { priority = Priority.Last };
        var finalizer = new HarmonyMethod(typeof(BillCountCache), nameof(Finalizer_CountProducts));
        foreach (var type in typeof(RecipeWorkerCounter).AllSubclasses().Prepend(typeof(RecipeWorkerCounter)))
        {
            var method = AccessTools.DeclaredMethod(type, nameof(RecipeWorkerCounter.CountProducts), [typeof(Bill_Production)]);
            if (method != null && !method.IsAbstract)
            {
                harmony.TryPatch(method, $"{type.Name}.CountProducts", lost, prefix: prefix, postfix: postfix, finalizer: finalizer);
            }
        }

        tickPatched = harmony.TryPatch(
            AccessTools.Method(typeof(TickManager), nameof(TickManager.DoSingleTick)),
            "TickManager.DoSingleTick",
            "bill counts are only cached while the game is paused, so pawns can't be given a stale one",
            prefix: new HarmonyMethod(typeof(BillCountCache), nameof(Prefix_DoSingleTick)),
            finalizer: new HarmonyMethod(typeof(BillCountCache), nameof(Finalizer_DoSingleTick))
        );

        // A finished item changes counts; Bill_ProductionWithUft and the others call the base
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.Notify_IterationCompleted)),
            "Bill.Notify_IterationCompleted",
            "cached bill counts aren't dropped when an item is finished, so a bill can make one more than its target",
            postfix: new HarmonyMethod(typeof(BillCountCache), nameof(Postfix_IterationCompleted))
        );

        // The fork's cross-level count runs every other level's count again; skip it when the cache answered
        var levelsBills = GenTypes.GetTypeInAnyAssembly(LevelsBillsType);
        if (levelsBills != null)
        {
            harmony.TryPatch(
                AccessTools.DeclaredMethod(levelsBills, "Postfix_CountProducts"),
                $"{LevelsBillsType}.Postfix_CountProducts",
                "a cached bill count still counts the other MultiFloors levels again",
                prefix: new HarmonyMethod(typeof(BillCountCache), nameof(Prefix_SkipWhenAnswered))
            );
        }

        // Better Workbench Management's postfix is the expensive part; skip it when the cache answered
        var betterWorkbenches = GenTypes.GetTypeInAnyAssembly(BetterWorkbenchesCounter);
        if (betterWorkbenches != null)
        {
            harmony.TryPatch(
                AccessTools.DeclaredMethod(betterWorkbenches, "Postfix"),
                $"{BetterWorkbenchesCounter}.Postfix",
                "Better Workbench Management still counts in full each time the bill tab asks",
                prefix: new HarmonyMethod(typeof(BillCountCache), nameof(Prefix_SkipWhenAnswered))
            );
        }
    }

    // Without the tick patch, ticks can't be told apart, so counts are only cached while the game is paused
    private static readonly bool tickPatched;

    public static bool Prefix_CountProducts(
        Bill_Production bill,
        ref int __result
    )
    {
        depth++;
        if (depth != 1 || !Cacheable(bill))
        {
            return true;
        }

        var options = new CountOptions(bill);
        if (Counts.TryGetValue(bill, out var entry) && Fresh(entry) && entry.Options.SameAs(options))
        {
            answer = entry.Count;
            answered = true;
            __result = answer;
            return false;
        }

        storing = true;
        return true;
    }

    public static void Postfix_CountProducts(
        Bill_Production bill,
        ref int __result
    )
    {
        if (depth != 1)
        {
            return;
        }

        if (answered)
        {
            __result = answer;
            return;
        }

        if (!storing)
        {
            return;
        }

        // No lambda here, so the method can be hot reloaded into a running game (see reload-and-debug.md)
        if (!Counts.TryGetValue(bill, out var entry))
        {
            entry = new Entry();
            Counts.AddOrUpdate(bill, entry);
        }

        entry.Count = __result;
        entry.Time = Time.realtimeSinceStartup;
        entry.Tick = Find.TickManager?.TicksGame ?? 0;
        entry.Options = new CountOptions(bill);
    }

    // During a tick a count is reused for MaxAgeTicks of game time, so pawns searching for work in the same couple of
    // seconds don't each count every bill again; outside a tick (the bill tab), for MaxAgeSeconds of real time
    private static bool Fresh(
        Entry entry
    )
    {
        if (ticking > 0)
        {
            var age = (Find.TickManager?.TicksGame ?? 0) - entry.Tick;
            return age >= 0 && age < MaxAgeTicks;
        }

        return Time.realtimeSinceStartup - entry.Time < MaxAgeSeconds;
    }

    public static void Finalizer_CountProducts()
    {
        if (--depth <= 0)
        {
            depth = 0;
            answered = false;
            storing = false;
        }
    }

    public static bool Prefix_SkipWhenAnswered() => !answered;

    // Every count, not just the bill's: bills can count each other's products (two meal bills that each count every meal
    // through Better Workbench Management). Items are finished minutes apart, so this costs little
    public static void Postfix_IterationCompleted() => Counts.Clear();

    public static void Prefix_DoSingleTick() => ticking++;

    public static void Finalizer_DoSingleTick() => ticking--;

    private static bool Cacheable(
        Bill_Production bill
    ) => bill != null && UnityData.IsInMainThread && TweaksSettings.CacheBillCounts
         && (tickPatched || Find.TickManager is { Paused: true });

    /// <summary>Drops every cached count, for tests that change what's on the map and count again at once.</summary>
    public static void Clear() => Counts.Clear();
}
