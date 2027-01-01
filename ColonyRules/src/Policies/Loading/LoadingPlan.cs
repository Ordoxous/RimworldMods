using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.PolicyThings;

// Works out what a shuttle's policy wants loaded now: what haulers are already bringing, then everything the policy allows,
// most valuable per kg first, up to the mass it may hold
public static class LoadingPlan
{
    // The MultiFloors fork's haulers bring things to a transporter from other levels; the released MultiFloors' don't, and
    // entries for things nobody brings would only sit on the list. Null without the fork.
    private static readonly System.Reflection.MethodInfo AcrossLevels =
        AccessTools.PropertyGetter(AccessTools.TypeByName("MultiFloors.Ordo.TransportersAcrossLevels"), "Active");

    public static List<TransferableOneWay> Make(
        CompLoadingPolicy comp,
        List<CompTransporter> self
    )
    {
        var transporter = comp.Transporter;
        var policy = comp.Policy;
        var map = comp.parent.Map;
        var playerEntries = transporter.leftToLoad?.Where(entry => entry is { HasAnyThing: true, CountToTransfer: > 0 }).ToList() ?? new List<TransferableOneWay>();
        var playerThings = playerEntries.SelectMany(entry => entry.things).ToHashSet();
        var entries = new List<TransferableOneWay>();

        var room = Room(transporter, policy) - playerEntries.Sum(entry => entry.AnyThing.GetStatValue(StatDefOf.Mass) * entry.CountToTransfer);
        foreach (var carried in TransporterUtility.ThingsBeingHauledTo(self, map).ToList())
        {
            if (carried is Pawn || !policy.filter.Allows(carried) || playerThings.Contains(carried) || TransferableUtility.TransferableMatching(carried, playerEntries, TransferAsOneMode.PodsOrCaravanPacking) != null)
                continue;
            room -= carried.GetStatValue(StatDefOf.Mass) * carried.stackCount;
            Add(entries, carried, carried.stackCount);
        }

        if (room <= 0f)
            return entries;

        var wanted = new List<(Thing thing, float mass, float worth)>();
        foreach (var level in Levels(map))
        {
            foreach (var thing in level.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
            {
                if (!Wants(policy, thing, level) || playerThings.Contains(thing) || !CanGo(transporter, thing, map))
                    continue;
                var mass = thing.GetStatValue(StatDefOf.Mass);
                wanted.Add((thing, mass, thing.MarketValue / Mathf.Max(mass, 0.001f)));
            }
        }

        foreach (var (thing, mass, _) in wanted.OrderByDescending(item => item.worth).ThenBy(item => item.thing.thingIDNumber))
        {
            var count = mass <= 0f ? thing.stackCount : Mathf.Min(thing.stackCount, Mathf.FloorToInt(room / mass + 0.001f));
            if (count <= 0)
                continue;
            room -= mass * count;
            Add(entries, thing, count);
        }

        return entries;
    }

    // Cargo stays under the capacity less what's kept free; with people aboard, everything stays under the capacity
    private static float Room(
        CompTransporter transporter,
        LoadingPolicy policy
    )
    {
        var cargo = 0f;
        foreach (var thing in transporter.innerContainer)
        {
            if (thing is not Pawn)
                cargo += thing.GetStatValue(StatDefOf.Mass) * thing.stackCount;
        }

        return Mathf.Min(transporter.MassCapacity - policy.freeMass - cargo, transporter.MassCapacity - transporter.MassUsage);
    }

    private static IEnumerable<Map> Levels(
        Map map
    ) => AcrossLevels != null && (bool)AcrossLevels.Invoke(null, null) ? MultiFloorsStack.WithLevels(map) : new[] { map };

    public static bool Wants(
        LoadingPolicy policy,
        Thing thing,
        Map map
    ) => policy.filter.Allows(thing.GetInnerIfMinified().def) && thing.def.category == ThingCategory.Item && thing.Spawned
         && policy.filter.Allows(thing)
         && (thing.IsInAnyStorage() || (!policy.storedOnly && map.areaManager.Home[thing.Position]));

    // As the game's load window lists things, less those a hauler would refuse
    private static bool CanGo(
        CompTransporter transporter,
        Thing thing,
        Map map
    ) => thing.GetInnerIfMinified().def.canLoadIntoCaravan && !thing.IsForbidden(Faction.OfPlayer) && !thing.Position.Fogged(thing.Map)
         && (transporter.Shuttle == null || transporter.Shuttle.IsAllowed(thing))
         && (thing.Map != map || map.reachability.CanReach(thing.Position, transporter.parent, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors)));

    // Single items get an entry each. Stacks share one with others like them, since a hauler splitting a stack brings a new
    // thing, which the game matches to an entry by kind.
    private static void Add(
        List<TransferableOneWay> entries,
        Thing thing,
        int count
    )
    {
        var entry = thing.def.stackLimit > 1 ? TransferableUtility.TransferableMatching(thing, entries, TransferAsOneMode.PodsOrCaravanPacking) : null;
        if (entry == null)
        {
            entry = new TransferableOneWay();
            entries.Add(entry);
        }

        entry.things.Add(thing);
        entry.AdjustBy(count);
    }
}
