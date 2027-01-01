using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

[DefOf]
public static class GroupStorageDefOf
{
    public static JobDef Ordo_SwapStoredStacks;
    public static ThingCategoryDef Headgear;
    public static ThingCategoryDef WeaponsMelee;
    public static ThingCategoryDef WeaponsRanged;

    static GroupStorageDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(GroupStorageDefOf));
}

/// <summary>
/// Gathers each kind of item into the storage building that already holds the most of it. Merging only tops up part stacks, within
/// one linked group; this carries whole stacks between any two storage buildings of equal priority. When the one with more is
/// full, the stack is swapped for one of something else there.
/// <para>
/// Apparel and weapons don't stack, and are gathered by category instead (<see cref="KeyOf"/>), each piece counting as a stack.
/// </para>
/// <para>
/// It can't go round in circles. Call the sum, over every building and kind of item, of the stacks held squared the grouping score.
/// Every move and swap raises it (<see cref="Gain"/>), so a move is never undone by another.
/// </para>
/// </summary>
public static class GroupStorage
{
    private const int PlanInterval = 250;

    // A storage building as it was when the plan was made
    private sealed class Container
    {
        public SlotGroup Group;
        public int Id;
        public bool FreeSlot;
        // By KeyOf
        public readonly Dictionary<Def, Held> Contents = new();

        public int Count(Def key) => Contents.TryGetValue(key, out var held) ? held.Count : 0;
    }

    private sealed class Held
    {
        public int Count;
        public bool PartStack;
        public readonly List<Thing> Stacks = new();
    }

    private sealed class Plan
    {
        public int MadeAt;
        public readonly List<Thing> Things = new();
        public readonly Dictionary<SlotGroup, Container> Containers = new();

        // The buildings with each kind of item, by KeyOf, the one that holds the most first
        public readonly Dictionary<Def, List<Container>> Holders = new();

        // What a pawn has found it can't move: a pawn looking for work asks about every candidate until one will do.
        // Stacks by item and size; gear by piece, as storage may be set to take only some qualities or hit points.
        public readonly HashSet<(Pawn, SlotGroup, ThingDef, int)> Refused = new();
    }

    public struct Move
    {
        public IntVec3 Cell;
        public int Count;

        // What comes back in exchange, or null for a plain move
        public Thing SwapFor;
    }

    private static readonly ConditionalWeakTable<Map, Plan> Plans = new();
    private static readonly Dictionary<System.Type, bool> ContainerTypes = new();
    private static readonly Dictionary<ThingDef, Def> Keys = new();

    // The stacks worth a look, worked out for the whole map at most every PlanInterval ticks and only when a hauler asks.
    // What a hauler is given is checked again against what the buildings hold by then.
    public static List<Thing> Candidates(Map map) => PlanFor(map).Things;

    private static Plan PlanFor(Map map)
    {
        var now = Find.TickManager.TicksGame;
        var plan = Plans.GetOrCreateValue(map);
        if (plan.MadeAt == 0 || now - plan.MadeAt >= PlanInterval || now < plan.MadeAt)
        {
            plan.MadeAt = now;
            Fill(plan, map);
        }

        return plan;
    }

    private static void Fill(Plan plan, Map map)
    {
        plan.Things.Clear();
        plan.Containers.Clear();
        plan.Holders.Clear();
        plan.Refused.Clear();
        foreach (var group in map.haulDestinationManager.AllGroupsListForReading)
        {
            if (!IsContainer(group))
                continue;

            var container = new Container { Group = group, Id = ((Thing)group.parent).thingIDNumber };
            foreach (var cell in group.CellsList)
            {
                var items = 0;
                var things = map.thingGrid.ThingsListAt(cell);
                for (var i = 0; i < things.Count; i++)
                {
                    var thing = things[i];
                    if (thing.def.category != ThingCategory.Item)
                        continue;

                    items++;
                    var key = KeyOf(thing.def);
                    if (!container.Contents.TryGetValue(key, out var held))
                        container.Contents[key] = held = new Held();
                    held.Count += thing.stackCount;
                    held.PartStack |= thing.stackCount < thing.def.stackLimit;
                    held.Stacks.Add(thing);
                }

                container.FreeSlot |= items < cell.GetMaxItemsAllowedInCell(map);
            }

            plan.Containers[group] = container;
            foreach (var key in container.Contents.Keys)
            {
                if (!CanGroup(key))
                    continue;

                if (!plan.Holders.TryGetValue(key, out var holders))
                    plan.Holders[key] = holders = new List<Container>();
                holders.Add(container);
            }
        }

        foreach (var (key, holders) in plan.Holders)
        {
            if (holders.Count < 2)
                continue;

            // Buildings that hold as much as each other are ordered by ID, so that two haulers never set off in opposite directions
            holders.Sort((a, b) => (b.Count(key), b.Id).CompareTo((a.Count(key), a.Id)));
            foreach (var container in holders)
            {
                // Once one stack can go, its like in the same building most likely can, and is checked when a hauler asks. Pieces
                // of gear differ, so each is checked.
                var any = false;
                foreach (var thing in container.Contents[key].Stacks)
                {
                    any = (any && key is ThingDef) || TryFindMove(plan, null, thing, container, false, out _);
                    if (any)
                        plan.Things.Add(thing);
                }
            }
        }
    }

    // Plain shelves and crates. Storage with a class of its own does something with what's put in it (hoppers, troughs, conveyors,
    // mending shelves), so its contents are left alone; Adaptive Storage's class is only for storage.
    private static bool IsContainer(SlotGroup group)
    {
        if (group.parent is not Building_Storage { Spawned: true } building || building.Faction != Faction.OfPlayer
            || building.def.building.isHopper || !building.HaulDestinationEnabled)
            return false;

        var type = building.GetType();
        if (!ContainerTypes.TryGetValue(type, out var known))
        {
            known = type == typeof(Building_Storage);
            for (var at = type; at != null && !known; at = at.BaseType)
            {
                known = at.FullName == "AdaptiveStorage.ThingClass";
            }

            ContainerTypes[type] = known;
        }

        return known;
    }

    private static bool CanGroup(Def key) =>
        key is ThingDef def ? TweaksSettings.GroupStorage && def.stackLimit > 1 && def.EverHaulable : TweaksSettings.GroupGear;

    // What an item is gathered with: its like, or for apparel and weapons everything in the same of five categories
    public static Def KeyOf(ThingDef def)
    {
        if (!Keys.TryGetValue(def, out var key))
            Keys[def] = key = (Def)GearCategory(def) ?? def;
        return key;
    }

    private static ThingCategoryDef GearCategory(ThingDef def)
    {
        // Wood and beer are weapons too, but stack
        if (def.category != ThingCategory.Item || def.stackLimit > 1 || !def.EverHaulable)
            return null;

        if (def.IsApparel)
        {
            return IsHeadgear(def) ? GroupStorageDefOf.Headgear
                : def.IsWithinCategory(ThingCategoryDefOf.ApparelArmor) ? ThingCategoryDefOf.ApparelArmor
                : ThingCategoryDefOf.Apparel;
        }

        if (!def.IsWeapon || !def.IsWithinCategory(ThingCategoryDefOf.Weapons))
            return null;

        return def.IsRangedWeapon ? GroupStorageDefOf.WeaponsRanged : GroupStorageDefOf.WeaponsMelee;
    }

    // By what it covers too: the category for armored helmets is under armor, and mods don't always use either. A suit with a hood
    // isn't headgear.
    private static bool IsHeadgear(ThingDef def)
    {
        if (def.IsWithinCategory(GroupStorageDefOf.Headgear) || def.IsWithinCategory(ThingCategoryDefOf.ArmorHeadgear))
            return true;

        return def.apparel.bodyPartGroups is { } parts && !parts.Contains(BodyPartGroupDefOf.Torso)
               && (parts.Contains(BodyPartGroupDefOf.UpperHead) || parts.Contains(BodyPartGroupDefOf.FullHead));
    }

    public static bool TryFindMove(Pawn pawn, Thing thing, bool forced, out Move move)
    {
        move = default;
        if (!thing.Spawned || !CanGroup(KeyOf(thing.def)) || thing.GetSlotGroup() is not { } group)
            return false;

        var plan = PlanFor(thing.Map);
        if (!plan.Containers.TryGetValue(group, out var from))
            return false;

        var key = (pawn, group, thing.def, KeyOf(thing.def) == thing.def ? thing.stackCount : thing.thingIDNumber);
        if (!forced && plan.Refused.Contains(key))
            return false;
        if (TryFindMove(plan, pawn, thing, from, forced, out move))
            return true;

        plan.Refused.Add(key);
        return false;
    }

    // Without a pawn: whether anyone could, leaving out reservations, areas and reach
    private static bool TryFindMove(Plan plan, Pawn pawn, Thing thing, Container from, bool forced, out Move move)
    {
        move = default;
        var kind = KeyOf(thing.def);
        if (!plan.Holders.TryGetValue(kind, out var holders) || !Allows(from.Group, thing) || thing.IsForbidden(Faction.OfPlayer))
            return false;

        var capacity = pawn?.GetStatValue(StatDefOf.CarryingCapacity) ?? float.MaxValue;
        foreach (var to in holders)
        {
            // The rest have less
            if (to == from)
                return false;
            if (!IsContainer(to.Group) || to.Group.Settings.Priority != from.Group.Settings.Priority || !Allows(to.Group, thing))
                continue;

            var held = to.Contents[kind];
            if (held.Stacks.Find(stack => IsIn(stack, to)) is not { } beside || !KeepsAsWell(thing, beside))
                continue;

            if ((((to.FreeSlot || held.PartStack) && TryFindRoom(pawn, thing, to.Group, capacity, out move))
                 || TryFindSwap(pawn, thing, from, to, capacity, forced, out move))
                && (pawn == null || StillGroups(thing, from, to, move)))
                return true;
        }

        move = default;
        return false;
    }

    private static bool IsIn(Thing thing, Container container) => thing.Spawned && thing.GetSlotGroup() == container.Group;

    private static int CanCarry(ThingDef def, float capacity) =>
        capacity >= float.MaxValue ? def.stackLimit : Mathf.Min(def.stackLimit, Mathf.RoundToInt(capacity / def.VolumePerUnit));

    // The plan's counts may be a few seconds old. By what the two buildings hold now, the move must still raise the score.
    private static bool StillGroups(Thing thing, Container from, Container to, Move move)
    {
        var key = KeyOf(thing.def);
        var (here, there) = (CountNow(from, key), CountNow(to, key));
        if ((there, to.Id).CompareTo((here, from.Id)) <= 0)
            return false;

        return move.SwapFor is not { } other
               || Gain(thing, here, there) + Gain(other, CountNow(to, KeyOf(other.def)), CountNow(from, KeyOf(other.def))) > 0.0001f;
    }

    private static int CountNow(Container container, Def key)
    {
        var count = 0;
        var map = container.Group.parent.Map;
        foreach (var cell in container.Group.CellsList)
        {
            var things = map.thingGrid.ThingsListAt(cell);
            for (var i = 0; i < things.Count; i++)
            {
                if (things[i].def.category == ThingCategory.Item && KeyOf(things[i].def) == key)
                    count += things[i].stackCount;
            }
        }

        return count;
    }

    // By its settings alone. Not ISlotGroupParent.Accepts: Adaptive Storage's also says no when it's full, which is when stacks
    // are swapped.
    private static bool Allows(SlotGroup group, Thing thing) => group.Settings.AllowedToAccept(thing);

    // Whether the thing would last as long beside another: food doesn't leave a freezer, nor anything a roof
    private static bool KeepsAsWell(Thing thing, Thing beside)
    {
        if (thing.Position.Roofed(thing.Map) && !beside.Position.Roofed(beside.Map))
            return false;

        return thing.TryGetComp<CompRottable>() == null
               || GenTemperature.RotRateAtTemperature(beside.AmbientTemperature) <= GenTemperature.RotRateAtTemperature(thing.AmbientTemperature) + 0.001f;
    }

    // Room for all the pawn can carry of the stack: on a part stack that takes it whole, or else in a free slot
    private static bool TryFindRoom(Pawn pawn, Thing thing, SlotGroup to, float capacity, out Move move)
    {
        move = default;
        var map = thing.Map;
        var count = Mathf.Min(thing.stackCount, CanCarry(thing.def, capacity));
        if (count <= 0)
            return false;

        var cells = to.CellsList;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var things = map.thingGrid.ThingsListAt(cell);
            var tops = false;
            for (var j = 0; j < things.Count && !tops; j++)
            {
                tops = things[j].def == thing.def && things[j].stackCount + count <= thing.def.stackLimit && things[j].CanStackWith(thing);
            }

            if (!tops && (move.Count > 0 || cell.GetItemCount(map) >= cell.GetMaxItemsAllowedInCell(map)))
                continue;
            if (!cell.IsValidStorageFor(map, thing) || (pawn != null && !StoreUtility.IsGoodStoreCell(cell, map, thing, pawn, pawn.Faction)))
                continue;

            move = new Move { Cell = cell, Count = count };
            if (tops)
                break;
        }

        return move.Count > 0;
    }

    // The stack in the full building that's best traded for this one. Each is carried whole, so the pawn must be able to.
    private static bool TryFindSwap(Pawn pawn, Thing thing, Container from, Container to, float capacity, bool forced, out Move move)
    {
        move = default;
        if (CanCarry(thing.def, capacity) < thing.stackCount || (pawn != null && !pawn.CanReserve(thing.Position, 1, -1, null, forced)))
            return false;

        var kind = KeyOf(thing.def);
        var ownGain = Gain(thing, from.Count(kind), to.Count(kind));
        var bestGain = 0.0001f;
        foreach (var (key, held) in to.Contents)
        {
            // Everything under one key is alike in these
            var def = held.Stacks[0].def;
            if (key == kind || !def.EverHaulable)
                continue;

            var fromCount = from.Count(key);
            var carried = CanCarry(def, capacity);
            foreach (var other in held.Stacks)
            {
                var gain = ownGain + Gain(other, held.Count, fromCount);
                if (gain <= bestGain || other.stackCount > carried || !IsIn(other, to) || other.IsForbidden(Faction.OfPlayer)
                    || !Allows(from.Group, other) || !KeepsAsWell(other, thing))
                    continue;
                if (pawn != null && (!HaulAIUtility.PawnCanAutomaticallyHaul(pawn, other, forced)
                                     || !pawn.CanReserve(other.Position, 1, -1, null, forced)
                                     || other.Position.ContainsStaticFire(other.Map)))
                    continue;

                bestGain = gain;
                move = new Move { Cell = other.Position, Count = thing.stackCount, SwapFor = other };
                // Whether there's any is all the plan needs
                if (pawn == null)
                    return true;
            }
        }

        return move.SwapFor != null;
    }

    // How much carrying a whole stack from here to there adds to the grouping score, in stacks: (there + n)² - there² + (here - n)² - here²
    private static float Gain(Thing thing, int here, int there)
    {
        var limit = (float)thing.def.stackLimit;
        var n = thing.stackCount / limit;
        return 2f * n * ((there - here) / limit + n);
    }

    // Whether both stacks may still trade places
    public static bool CanStillSwap(Thing thing, IntVec3 from, Thing other)
    {
        var map = other.Map;
        return from.GetSlotGroup(map) is { } source && other.GetSlotGroup() is { } target
               && Allows(source, other) && Allows(target, thing)
               && source.Settings.Priority == target.Settings.Priority;
    }
}

public class WorkGiver_GroupStorage : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => GroupStorage.Candidates(pawn.Map);

    public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
        !(TweaksSettings.GroupStorage || TweaksSettings.GroupGear) || GroupStorage.Candidates(pawn.Map).Count == 0;

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (!t.Spawned || !HaulAIUtility.PawnCanAutomaticallyHaul(pawn, t, forced)
            || !GroupStorage.TryFindMove(pawn, t, forced, out var move))
            return null;

        var job = move.SwapFor == null
            ? JobMaker.MakeJob(JobDefOf.HaulToCell, t, move.Cell)
            : JobMaker.MakeJob(GroupStorageDefOf.Ordo_SwapStoredStacks, t, move.SwapFor, t.Position);
        job.count = move.Count;
        job.haulMode = HaulMode.ToCellStorage;
        return job;
    }
}

/// <summary>
/// Carries a stored stack (A) to another building, trades it there for a stack of something else (B), and puts that where the
/// first one was (C). If it's interrupted, whatever is in hand is dropped and hauled to storage like anything else.
/// </summary>
public class JobDriver_SwapStoredStacks : JobDriver
{
    private const TargetIndex ThingIndex = TargetIndex.A;
    private const TargetIndex OtherIndex = TargetIndex.B;
    private const TargetIndex SourceCellIndex = TargetIndex.C;

    private Thing Other => job.GetTarget(OtherIndex).Thing;
    private IntVec3 SourceCell => job.GetTarget(SourceCellIndex).Cell;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.GetTarget(ThingIndex), job, errorOnFailed: errorOnFailed)
        && pawn.Reserve(job.GetTarget(OtherIndex), job, errorOnFailed: errorOnFailed)
        && pawn.Reserve(SourceCell, job, errorOnFailed: errorOnFailed)
        && pawn.Reserve(Other.Position, job, errorOnFailed: errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        // On each toil, not the whole job: once traded, the first stack may be gone, merged into another
        yield return Toils_Goto.GotoThing(ThingIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(ThingIndex)
            .FailOnDespawnedNullOrForbidden(OtherIndex)
            .FailOnSomeonePhysicallyInteracting(ThingIndex)
            .FailOn(() => !GroupStorage.CanStillSwap(job.GetTarget(ThingIndex).Thing, SourceCell, Other));
        yield return Toils_Haul.StartCarryThing(ThingIndex, failIfStackCountLessThanJobCount: true);
        yield return Toils_Goto.GotoThing(OtherIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(OtherIndex)
            .FailOnSomeonePhysicallyInteracting(OtherIndex)
            .FailOn(() => pawn.carryTracker.CarriedThing == null || !GroupStorage.CanStillSwap(pawn.carryTracker.CarriedThing, SourceCell, Other));
        yield return Toils_General.Wait(30, OtherIndex).FailOnDespawnedNullOrForbidden(OtherIndex);
        yield return Toils_General.Do(Trade);

        var carryBack = Toils_Haul.CarryHauledThingToCell(SourceCellIndex);
        yield return carryBack;
        yield return Toils_Haul.PlaceHauledThingInCell(SourceCellIndex, carryBack, storageMode: true);
    }

    private void Trade()
    {
        var other = Other;
        var cell = other.Position;
        // It may have grown since the job was given
        if (pawn.carryTracker.CarriedThing == null || pawn.carryTracker.MaxStackSpaceEver(other.def) < other.stackCount)
        {
            EndJobWith(JobCondition.Incompletable);
            return;
        }

        other.DeSpawn();
        if (!pawn.carryTracker.TryDropCarriedThing(cell, ThingPlaceMode.Direct, out _))
        {
            GenPlace.TryPlaceThing(other, cell, Map, ThingPlaceMode.Near);
            EndJobWith(JobCondition.Incompletable);
            return;
        }

        if (pawn.carryTracker.TryStartCarry(other, other.stackCount) > 0)
            return;

        GenPlace.TryPlaceThing(other, cell, Map, ThingPlaceMode.Near);
        EndJobWith(JobCondition.Incompletable);
    }
}
