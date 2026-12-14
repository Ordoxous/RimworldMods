using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using RimBridgeServer.Sdk;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools;

// Finding what costs time in a running game, the player's own included: lists of the methods a vanilla loop dispatches to,
// for Dubs Performance Analyzer, and a Stopwatch timer for methods DPA doesn't see (UI) or would slow too much. See the
// rimworld-mod-dev skill's profiling.md and tools/perf_profile.ps1.
public sealed class PerfTools
{
    [Tool("ordo/perf_targets", Description = "List the methods, as Type:Method separated by ';', that a vanilla loop dispatches to in the running game, ready for rimworld/dpa_patch_methods or ordo/perf_timer. Kinds: workgivers, jobgivers, mapcomponents, gamecomponents, worldcomponents, comps, hediffs, needs, things.")]
    public static object PerfTargetList(
        [ToolParameter(Description = "workgivers (every WorkGiverDef's scanner methods), jobgivers (ThinkNode_JobGiver.TryGiveJob), mapcomponents, gamecomponents, worldcomponents, comps (ThingComp ticks), hediffs (Hediff and HediffComp ticks), needs (NeedInterval) or things (Thing tick overrides)")] string kind
    )
    {
        return PerfTargets.For(kind);
    }

    [Tool("ordo/perf_timer", Description = "Time methods with a Harmony prefix and postfix around each, UI (OnGUI) ones included, which DPA doesn't record. start patches targets and resets; read returns per method calls, total, per frame, per tick and worst time, with FPS and TPS since the last reset; stop removes every patch. Remove it with stop when done: it stays on until then.")]
    public static object PerfTimer(
        [ToolParameter(Description = "start, read or stop")] string action,
        [ToolParameter(Description = "For start: Type:Method targets separated by ';', ',' or newlines. Every overload of each is timed. Verse.TickManager:DoSingleTick gives per-tick figures.")] string targets = null,
        [ToolParameter(Description = "For read: start counting again afterwards")] bool reset = false
    )
    {
        switch (action)
        {
            case "start":
                return string.IsNullOrWhiteSpace(targets) ? new { success = false, message = "start needs targets" } : StopwatchTimer.Start(targets);
            case "read":
                return StopwatchTimer.Read(reset);
            case "stop":
                return StopwatchTimer.Stop();
            default:
                return new { success = false, message = "action is start, read or stop" };
        }
    }
}

// Method lists built from the types the running game has loaded. No lambdas, so it can be hot reloaded into a running game.
internal static class PerfTargets
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static object For(
        string kind
    )
    {
        var targets = new List<string>();
        var seen = new HashSet<string>();
        switch (kind)
        {
            case "workgivers":
                foreach (var def in DefDatabase<WorkGiverDef>.AllDefsListForReading)
                {
                    if (def.giverClass != null)
                    {
                        AddDeclared(def.giverClass, typeof(WorkGiver), new[] { "PotentialWorkThingsGlobal", "PotentialWorkCellsGlobal", "HasJobOnThing", "JobOnThing", "HasJobOnCell", "JobOnCell", "ShouldSkip", "NonScanJob", "MaxPathDanger", "Prioritized", "GetPriority" }, targets, seen);
                    }
                }

                break;
            case "jobgivers":
                AddSubclasses(typeof(ThinkNode_JobGiver), new[] { "TryGiveJob" }, targets, seen);
                break;
            case "mapcomponents":
                AddSubclasses(typeof(MapComponent), new[] { "MapComponentTick", "MapComponentUpdate", "MapComponentOnGUI" }, targets, seen);
                break;
            case "gamecomponents":
                AddSubclasses(typeof(GameComponent), new[] { "GameComponentTick", "GameComponentUpdate", "GameComponentOnGUI" }, targets, seen);
                break;
            case "worldcomponents":
                AddSubclasses(typeof(WorldComponent), new[] { "WorldComponentTick", "WorldComponentUpdate" }, targets, seen);
                break;
            case "comps":
                AddSubclasses(typeof(ThingComp), new[] { "CompTick", "CompTickInterval", "CompTickRare", "CompTickLong" }, targets, seen);
                break;
            case "hediffs":
                AddSubclasses(typeof(Hediff), new[] { "Tick", "TickInterval", "PostTick", "PostTickInterval" }, targets, seen);
                AddSubclasses(typeof(HediffComp), new[] { "CompPostTick", "CompPostTickInterval" }, targets, seen);
                break;
            case "needs":
                AddSubclasses(typeof(Need), new[] { "NeedInterval" }, targets, seen);
                break;
            case "things":
                AddSubclasses(typeof(Thing), new[] { "Tick", "TickInterval", "TickRare", "TickLong" }, targets, seen);
                break;
            default:
                return new { success = false, message = "Kinds: workgivers, jobgivers, mapcomponents, gamecomponents, worldcomponents, comps, hediffs, needs, things" };
        }

        return new { success = true, kind, count = targets.Count, targets = string.Join(";", targets) };
    }

    private static void AddSubclasses(
        Type baseType,
        string[] names,
        List<string> targets,
        HashSet<string> seen
    )
    {
        foreach (var type in GenTypes.AllSubclassesNonAbstract(baseType))
        {
            AddDeclared(type, baseType, names, targets, seen);
        }
    }

    // Each override in the class or a base up to (not including) the root type. Nested and generic types are left out: DPA
    // can't name them.
    private static void AddDeclared(
        Type type,
        Type root,
        string[] names,
        List<string> targets,
        HashSet<string> seen
    )
    {
        for (var current = type; current != null && current != root && current != typeof(object); current = current.BaseType)
        {
            if (current.IsGenericType || current.IsNested)
            {
                continue;
            }

            foreach (var method in current.GetMethods(Declared))
            {
                if (method.IsAbstract || Array.IndexOf(names, method.Name) < 0)
                {
                    continue;
                }

                var target = current.FullName + ":" + method.Name;
                if (seen.Add(target))
                {
                    targets.Add(target);
                }
            }
        }
    }
}

// A Harmony prefix and postfix around each method. Frames are counted at Root_Play.Update and ticks from TicksGame, both since
// the last reset. A method that calls another timed one includes its time, and every patched call costs about 0.3 µs, which
// adds up on methods called a million times a minute (Pawn.Tick, ThingWithComps.Tick). No lambdas, so it can be hot reloaded.
internal static class StopwatchTimer
{
    private const string HarmonyId = "ordo.bridgetools.perftimer";

    // method -> [calls, total stopwatch ticks, max stopwatch ticks]
    private static readonly Dictionary<MethodBase, long[]> stats = new();
    private static long startedAt;
    private static int startTick;
    private static long frames;

    public static object Start(
        string targets
    )
    {
        Stop();
        var harmony = new Harmony(HarmonyId);
        var prefix = new HarmonyMethod(typeof(StopwatchTimer).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static));
        var postfix = new HarmonyMethod(typeof(StopwatchTimer).GetMethod(nameof(Postfix), BindingFlags.NonPublic | BindingFlags.Static));
        var frame = new HarmonyMethod(typeof(StopwatchTimer).GetMethod(nameof(CountFrame), BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(typeof(Root_Play), "Update"), prefix: frame);

        var patched = 0;
        var failed = new List<string>();
        foreach (var raw in targets.Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var target = raw.Trim();
            var colon = target.LastIndexOf(':');
            var type = colon > 0 ? AccessTools.TypeByName(target.Substring(0, colon)) : null;
            if (type == null)
            {
                failed.Add(target + " (no type)");
                continue;
            }

            var name = target.Substring(colon + 1);
            var any = false;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (method.Name != name || method.IsAbstract || method.IsGenericMethodDefinition)
                {
                    continue;
                }

                try
                {
                    harmony.Patch(method, prefix: prefix, postfix: postfix);
                    any = true;
                }
                catch (Exception e)
                {
                    failed.Add(target + " (" + e.Message + ")");
                }
            }

            if (any)
            {
                patched++;
            }
            else
            {
                failed.Add(target + " (no method)");
            }
        }

        Reset();
        return new { success = true, patched, failed };
    }

    private static void Reset()
    {
        lock (stats)
        {
            stats.Clear();
        }

        frames = 0;
        startTick = Find.TickManager?.TicksGame ?? 0;
        startedAt = Stopwatch.GetTimestamp();
    }

    public static object Read(
        bool reset
    )
    {
        var elapsedMs = (Stopwatch.GetTimestamp() - startedAt) * 1000.0 / Stopwatch.Frequency;
        var ticks = (Find.TickManager?.TicksGame ?? 0) - startTick;
        var rows = new List<object>();
        lock (stats)
        {
            foreach (var pair in stats)
            {
                var totalMs = pair.Value[1] * 1000.0 / Stopwatch.Frequency;
                rows.Add(new
                {
                    key = pair.Key.DeclaringType?.FullName + ":" + pair.Key.Name,
                    calls = pair.Value[0],
                    totalMs = Math.Round(totalMs, 2),
                    avgUs = pair.Value[0] > 0 ? Math.Round(1000 * totalMs / pair.Value[0], 2) : 0,
                    msPerTick = ticks > 0 ? Math.Round(totalMs / ticks, 4) : 0,
                    msPerFrame = frames > 0 ? Math.Round(totalMs / frames, 3) : 0,
                    maxMs = Math.Round(pair.Value[2] * 1000.0 / Stopwatch.Frequency, 2),
                    percentOfTime = elapsedMs > 0 ? Math.Round(100 * totalMs / elapsedMs, 1) : 0
                });
            }
        }

        var result = new
        {
            success = true,
            elapsedMs = Math.Round(elapsedMs),
            frames,
            fps = elapsedMs > 0 ? Math.Round(frames * 1000.0 / elapsedMs, 1) : 0,
            frameMs = frames > 0 ? Math.Round(elapsedMs / frames, 2) : 0,
            ticks,
            tps = elapsedMs > 0 ? Math.Round(ticks * 1000.0 / elapsedMs) : 0,
            rows
        };
        if (reset)
        {
            Reset();
        }

        return result;
    }

    public static object Stop()
    {
        new Harmony(HarmonyId).UnpatchAll(HarmonyId);
        return new { success = true, stopped = true };
    }

    private static void CountFrame()
    {
        frames++;
    }

    private static void Prefix(
        out long __state
    )
    {
        __state = Stopwatch.GetTimestamp();
    }

    private static void Postfix(
        long __state,
        MethodBase __originalMethod
    )
    {
        var elapsed = Stopwatch.GetTimestamp() - __state;
        lock (stats)
        {
            if (!stats.TryGetValue(__originalMethod, out var entry))
            {
                entry = new long[3];
                stats[__originalMethod] = entry;
            }

            entry[0]++;
            entry[1] += elapsed;
            if (elapsed > entry[2])
            {
                entry[2] = elapsed;
            }
        }
    }
}
