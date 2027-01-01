using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// GroupStorage: haulers carry whole stacks to the storage building of the same priority that holds the most of the item, and
// swap them for something else when it's full. Small shelves (one cell, three stacks) that take only steel and wood.
public static partial class TweaksScenarios
{
    // The giver keeps what it found for 250 ticks
    private const int GroupStoragePlanTicks = 260;

    private static WorkGiver_Scanner GroupGiver => (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("Ordo_GroupStorage").Worker;

    private static Building_Storage GroupShelf(ScenarioContext context, int x, int z, params ThingDef[] allowed) =>
        GroupContainer(context, "ShelfSmall", x, z, allowed);

    private static Building_Storage GroupContainer(ScenarioContext context, string defName, int x, int z, params ThingDef[] allowed)
    {
        var shelf = (Building_Storage)context.Build(DefDatabase<ThingDef>.GetNamed(defName), x, z);
        shelf.settings.filter.SetDisallowAll();
        foreach (var def in allowed)
        {
            shelf.settings.filter.SetAllow(def, true);
        }

        shelf.settings.Priority = StoragePriority.Normal;
        return shelf;
    }

    private static int Held(Building_Storage shelf, ThingDef def) =>
        shelf.slotGroup.HeldThings.Where(thing => thing.def == def).Sum(thing => thing.stackCount);

    private static string Contents(Building_Storage shelf) => string.Join(", ", shelf.slotGroup.HeldThings.Select(thing => $"{thing.def.defName} {thing.stackCount}"));

    private static List<Thing> GroupCandidates(Pawn pawn) => GroupGiver.PotentialWorkThingsGlobal(pawn).ToList();

    private static Task GroupStorageWorkType(ScenarioContext context)
    {
        var merge = DefDatabase<WorkTypeDef>.GetNamedSilentFail("FSFMerge") ?? DefDatabase<WorkGiverDef>.GetNamed("HaulMerge").workType;
        context.Check($"grouping is in the merge work type: {GroupGiver.def.workType.defName}, expected {merge.defName}", GroupGiver.def.workType == merge);
        var givers = merge.workGiversByPriority;
        context.Check("grouping comes after merging", givers.FindIndex(def => def.Worker is WorkGiver_Merge) is var at && at >= 0 && at < givers.IndexOf(GroupGiver.def));
        return Task.CompletedTask;
    }

    // One of two full stacks' shelves has room: the single stack goes there, and then nothing is left to do
    private static Task GroupStorageMoves(ScenarioContext context) => WithSetting("GroupStorage", "true", async () =>
    {
        var steel = ThingDefOf.Steel;
        var fewer = GroupShelf(context, -3, 0, steel);
        var more = GroupShelf(context, 3, 0, steel);
        context.Place(steel, -3, 0, stackCount: 40);
        context.Place(steel, 3, 0, stackCount: 75);
        context.Place(steel, 3, 0, stackCount: 75);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        await context.Until("the steel is all on the shelf that had more", () => Held(more, steel) == 190, 2500);
        context.Check($"nothing is left on the other: {Contents(fewer)}", Held(fewer, steel) == 0);
        await context.Step(GroupStoragePlanTicks);
        context.Check("and nothing more to group", GroupCandidates(hauler).Count == 0);
    });

    // Both full, each with a stack that belongs on the other: one trip swaps them
    private static Task GroupStorageSwaps(ScenarioContext context) => WithSetting("GroupStorage", "true", async () =>
    {
        var steel = ThingDefOf.Steel;
        var wood = ThingDefOf.WoodLog;
        var wooden = GroupShelf(context, -3, 0, steel, wood);
        var steely = GroupShelf(context, 3, 0, steel, wood);
        context.Place(wood, -3, 0, stackCount: 75);
        context.Place(wood, -3, 0, stackCount: 75);
        context.Place(steel, -3, 0, stackCount: 20);
        context.Place(steel, 3, 0, stackCount: 75);
        context.Place(steel, 3, 0, stackCount: 75);
        context.Place(wood, 3, 0, stackCount: 30);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        var swapped = false;
        await context.Until("steel and wood are each on a shelf of their own", () =>
        {
            swapped |= hauler.CurJobDef?.defName == "Ordo_SwapStoredStacks";
            return Held(steely, steel) == 170 && Held(wooden, wood) == 180;
        }, 2500, 10);
        context.Check("by swapping", swapped);
        context.Check($"nothing else is on them: {Contents(wooden)} / {Contents(steely)}", Held(steely, wood) == 0 && Held(wooden, steel) == 0);
        context.Check("the hauler's hands are empty", hauler.carryTracker.CarriedThing == null);
        await context.Step(GroupStoragePlanTicks);
        context.Check("and nothing more to group", GroupCandidates(hauler).Count == 0);
    });

    // Adaptive Storage's crates, which count their own room: full ones swap, then a stack moves into the slot that's freed
    private static Task GroupStorageCrates(ScenarioContext context) => WithSetting("GroupStorage", "true", async () =>
    {
        var steel = ThingDefOf.Steel;
        var wood = ThingDefOf.WoodLog;
        var wooden = GroupContainer(context, "sbz_SmallCrate", -3, 0, steel, wood);
        var steely = GroupContainer(context, "sbz_SmallCrate", 3, 0, steel, wood);
        var slots = wooden.Position.GetMaxItemsAllowedInCell(context.Map);
        context.Check($"a crate holds several stacks: {slots}", slots >= 4);
        for (var i = 0; i < slots - 1; i++)
        {
            context.Place(wood, -3, 0, stackCount: 75);
            context.Place(steel, 3, 0, stackCount: 75);
        }

        context.Place(steel, -3, 0, stackCount: 20);
        context.Place(wood, 3, 0, stackCount: 30);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        var swapped = false;
        var full = 75 * (slots - 1);
        await context.Until("steel and wood are each in a crate of their own", () =>
        {
            swapped |= hauler.CurJobDef?.defName == "Ordo_SwapStoredStacks";
            return Held(steely, steel) == full + 20 && Held(wooden, wood) == full + 30;
        }, 2500, 10);
        context.Check("by swapping", swapped);

        var removed = steely.slotGroup.HeldThings.First(thing => thing.stackCount == 75);
        removed.Destroy();
        var late = GroupContainer(context, "sbz_SmallCrate", 0, 3, steel);
        context.Place(steel, 0, 3, stackCount: 75);
        await context.Until("a stack moves into the free slot", () => Held(steely, steel) == full + 20, 2500);
        context.Check($"and leaves the third crate empty: {Contents(late)}", !late.slotGroup.HeldThings.Any());
        await context.Step(GroupStoragePlanTicks);
        context.Check("and nothing more to group", GroupCandidates(hauler).Count == 0);
    });

    // The hauler is drafted away mid-swap: nothing is lost
    private static Task GroupStorageSwapInterrupted(ScenarioContext context) => WithSetting("GroupStorage", "true", async () =>
    {
        var steel = ThingDefOf.Steel;
        var wood = ThingDefOf.WoodLog;
        var map = context.Map;
        GroupShelf(context, -6, 0, steel, wood);
        GroupShelf(context, 6, 0, steel, wood);
        int Total(ThingDef def) => map.listerThings.ThingsOfDef(def).Sum(thing => thing.stackCount);
        var (steelBefore, woodBefore) = (Total(steel), Total(wood));
        context.Place(wood, -6, 0, stackCount: 75);
        context.Place(wood, -6, 0, stackCount: 75);
        context.Place(steel, -6, 0, stackCount: 20);
        context.Place(steel, 6, 0, stackCount: 75);
        context.Place(steel, 6, 0, stackCount: 75);
        context.Place(wood, 6, 0, stackCount: 30);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        // Either stack may be the one it sets out with; the second it holds is the one brought back
        var held = new HashSet<ThingDef>();
        await context.Until("the hauler carries the second stack", () =>
        {
            if (hauler.carryTracker.CarriedThing is { } carried)
                held.Add(carried.def);
            return held.Count == 2;
        }, 2500, 5);
        hauler.drafter.Drafted = true;
        await context.Step(10);
        // Pick Up And Haul puts what a drafted pawn was carrying in its inventory, and unloads it later
        int Kept(ThingDef def) => hauler.inventory.Count(def) + hauler.carryTracker.CarriedCount(def);
        foreach (var (def, before, expected) in new[] { (steel, steelBefore, 170), (wood, woodBefore, 180) })
        {
            var (onMap, kept) = (Total(def) - before, Kept(def));
            context.Check($"{def.defName} is all there: {onMap} on the map, {kept} on the hauler", onMap + kept == expected);
            context.Check($"only Pick Up And Haul has the hauler keep it: {kept}", kept == 0 || ModsConfig.IsActive("memegoddess.pickupandhaul"));
        }

        context.Check("nothing stays reserved", !map.reservationManager.ReservationsReadOnly.Any(reservation => reservation.Claimant == hauler && reservation.Job.def.defName == "Ordo_SwapStoredStacks"));
    });

    // Cases where the steel stays: each pair is alone on the map, the left shelf with less
    private static async Task GroupStorageStays(ScenarioContext context)
    {
        var steel = ThingDefOf.Steel;
        var fewer = GroupShelf(context, -3, 0, steel);
        var more = GroupShelf(context, 3, 0, steel);
        var part = context.Place(steel, -3, 0, stackCount: 40);
        context.Place(steel, 3, 0, stackCount: 75);
        var hauler = context.Colonist(0, -4);

        async Task<bool> Found()
        {
            await context.Step(GroupStoragePlanTicks);
            return GroupCandidates(hauler).Contains(part) && GroupGiver.JobOnThing(hauler, part) != null;
        }

        await WithSetting("GroupStorage", "true", async () =>
        {
            context.Check("it would go to the shelf with more", await Found());

            more.settings.Priority = StoragePriority.Low;
            context.Check("not to a lower priority", !await Found());
            more.settings.Priority = StoragePriority.Normal;

            more.settings.filter.SetAllow(steel, false);
            context.Check("not to a shelf that no longer takes it", !await Found());
            more.settings.filter.SetAllow(steel, true);

            part.SetForbidden(true);
            context.Check("not while forbidden", !await Found());
            part.SetForbidden(false);

            var group = context.Map.storageGroups.NewGroup();
            ((IStorageGroupMember)fewer).SetStorageGroup(group);
            ((IStorageGroupMember)more).SetStorageGroup(group);
            group.GetStoreSettings().filter.SetAllow(steel, true);
            context.Check("linked shelves count as two", await Found());
        });
        await WithSetting("GroupStorage", "false", () => WithSetting("GroupGear", "false", () =>
        {
            context.Check("no job with both settings off", GroupGiver.ShouldSkip(hauler) && GroupGiver.JobOnThing(hauler, part) == null);
            return Task.CompletedTask;
        }));
    }

    // Rice in a freezer isn't taken to a warm shelf with more, but warm rice goes into a freezer with more
    private static async Task GroupStorageKeepsFoodCold(ScenarioContext context)
    {
        var map = context.Map;
        var rice = DefDatabase<ThingDef>.GetNamed("RawRice");
        var touched = CellRect.CenteredOn(context.Cell(-4, 0), 1).Cells.Concat(CellRect.CenteredOn(context.Cell(4, 0), 1).Cells).ToList();
        var roofs = touched.ToDictionary(cell => cell, cell => cell.GetRoof(map));
        try
        {
            // Both in rooms of their own, so the weather doesn't matter
            foreach (var cell in touched.Where(cell => cell != context.Cell(-4, 0) && cell != context.Cell(4, 0)))
            {
                var offset = cell - context.Cell(0, 0);
                context.Build(ThingDefOf.Wall, offset.x, offset.z);
            }

            foreach (var cell in touched)
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }

            GroupShelf(context, -4, 0, rice);
            GroupShelf(context, 4, 0, rice);
            var cold = context.Place(rice, -4, 0, stackCount: 10);
            var warm = context.Place(rice, 4, 0, stackCount: 60);
            var hauler = context.Colonist(0, -4);

            async Task<List<Thing>> Found()
            {
                await context.Step(GroupStoragePlanTicks);
                // The plan is made when asked, so the temperature only has to hold now
                context.Cell(-4, 0).GetRoom(map).Temperature = -10f;
                context.Cell(4, 0).GetRoom(map).Temperature = 20f;
                context.Check($"the freezer is cold and the other room isn't: {cold.AmbientTemperature:0}, {warm.AmbientTemperature:0}", cold.AmbientTemperature < 0f && warm.AmbientTemperature > 5f);
                return GroupCandidates(hauler);
            }

            await WithSetting("GroupStorage", "true", async () =>
            {
                context.Check("rice stays in the freezer, though there's more in the warm", !(await Found()).Contains(cold));
                context.Place(rice, -4, 0, stackCount: 75);
                context.Check("warm rice goes to the freezer once that has more", (await Found()).Contains(warm));
            });
        }
        finally
        {
            foreach (var (cell, roof) in roofs)
            {
                map.roofGrid.SetRoof(cell, roof);
            }
        }
    }
}
