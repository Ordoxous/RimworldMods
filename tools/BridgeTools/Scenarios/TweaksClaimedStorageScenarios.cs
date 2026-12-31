using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// ClaimedStorageEmpty: storage that wasn't the colony's takes nothing once claimed, or generated as the colony's.
public static partial class TweaksScenarios
{
    private static async Task ClaimedStorage(
        ScenarioContext context
    )
    {
        var steel = GenSpawn.Spawn(ThingDefOf.Steel, context.Cell(0, 6), context.Map);
        foreach (var name in new[] { "Shelf", "Bookcase" })
        {
            var def = DefDatabase<ThingDef>.GetNamed(name);
            var found = FoundStorage(context, def, -6, name == "Shelf" ? 0 : 4);
            context.Check($"an unclaimed {name} has a default filter", Allowed(found) > 0);
            new Designator_Claim().DesignateThing(found);
            context.Check($"claiming the {name} makes it the colony's", found.Faction == Faction.OfPlayer);
            context.Check($"and the {name} takes nothing", Allowed(found) == 0);
        }

        var shelf = (Building_Storage)FoundStorage(context, ThingDefOf.Shelf, 6, 0);
        new Designator_Claim().DesignateThing(shelf);
        context.Check("haulers have no place on it for steel", !ShelfTakes(shelf, steel));
        shelf.settings.filter.SetAllow(ThingDefOf.Steel, true);
        context.Check("they do once it's set to take steel", ShelfTakes(shelf, steel));
        shelf.SetFaction(Faction.OfPlayer);
        context.Check("a shelf that's already the colony's keeps its settings", ShelfTakes(shelf, steel));

        // Linked with a shelf of the colony's before it was claimed
        var linked = (Building_Storage)FoundStorage(context, ThingDefOf.Shelf, 6, 4);
        var group = context.Map.storageGroups.NewGroup();
        group.InitFrom(shelf);
        shelf.SetStorageGroup(group);
        linked.SetStorageGroup(group);
        new Designator_Claim().DesignateThing(linked);
        context.Check("claiming one linked to the colony's own leaves their shared settings", group.GetStoreSettings().filter.Allows(ThingDefOf.Steel));

        await WithSetting("ClaimedStorageEmpty", "false", () =>
        {
            var kept = FoundStorage(context, ThingDefOf.Shelf, 6, -4);
            var before = Allowed(kept);
            new Designator_Claim().DesignateThing(kept);
            context.Check("with the setting off, a claimed shelf keeps its filter", before > 0 && Allowed(kept) == before);
            return Task.CompletedTask;
        });
    }

    // As a structure on the tile a gravship lands on: made the player's while the map is generated, before or after it spawns
    private static async Task GeneratedStorage(
        ScenarioContext context
    )
    {
        var step = new GenStep_PlayerShelves { After = context.Cell(-6, 0), Before = context.Cell(0, 0), Unowned = context.Cell(6, 0) };
        var off = new GenStep_PlayerShelves { After = context.Cell(-6, 4), Before = context.Cell(0, 4), Unowned = context.Cell(6, 4) };
        try
        {
            GenerateShelves(context.Map, step);
            context.Check("two of the generated shelves are the colony's", step.Shelves.Take(2).All(shelf => shelf.Faction == Faction.OfPlayer));
            context.Check("one made the colony's after it spawned takes nothing", Allowed(step.Shelves[0]) == 0);
            context.Check("nor does one that was from the start", Allowed(step.Shelves[1]) == 0);
            context.Check("an unowned one keeps its filter until it's claimed", Allowed(step.Shelves[2]) > 0);

            await WithSetting("ClaimedStorageEmpty", "false", () =>
            {
                GenerateShelves(context.Map, off);
                context.Check("with the setting off, generated shelves keep their filter", off.Shelves.All(shelf => Allowed(shelf) > 0));
                return Task.CompletedTask;
            });
        }
        finally
        {
            foreach (var shelf in step.Shelves.Concat(off.Shelves))
                shelf.Destroy();
        }

        // Map Preview generates maps without most of their managers
        var manager = context.Map.haulDestinationManager;
        System.Exception error = null;
        context.Map.haulDestinationManager = null;
        try
        {
            MapGenerator.GenerateContentsIntoMap(Enumerable.Empty<GenStepWithParams>(), context.Map, 1);
        }
        catch (System.Exception e)
        {
            error = e;
        }
        finally
        {
            context.Map.haulDestinationManager = manager;
        }
        context.Check("generating a map preview, which has no storage manager, doesn't fail" + (error == null ? "" : ": " + error.Message), error == null);
    }

    private static void GenerateShelves(
        Map map,
        GenStep_PlayerShelves step
    )
    {
        var state = Current.ProgramState;
        Current.ProgramState = ProgramState.MapInitializing;
        try
        {
            var def = new GenStepDef { defName = "Ordo_TestPlayerShelves", genStep = step };
            MapGenerator.GenerateContentsIntoMap(new[] { new GenStepWithParams(def, default) }, map, 1);
        }
        finally
        {
            Current.ProgramState = state;
        }
    }

    private sealed class GenStep_PlayerShelves : GenStep
    {
        public IntVec3 After;
        public IntVec3 Before;
        public IntVec3 Unowned;
        public readonly List<Building> Shelves = new();

        public override int SeedPart => 7283645;

        public override void Generate(
            Map map,
            GenStepParams parms
        )
        {
            foreach (var cell in new[] { After, Before, Unowned })
            {
                var shelf = ThingMaker.MakeThing(ThingDefOf.Shelf, GenStuff.DefaultStuffFor(ThingDefOf.Shelf));
                if (cell == Before)
                    shelf.SetFaction(Faction.OfPlayer);
                GenSpawn.Spawn(shelf, cell, map);
                if (cell == After)
                    shelf.SetFaction(Faction.OfPlayer);
                Shelves.Add((Building)shelf);
            }
        }
    }

    // Built as the colony's, so that cleanup destroys it, then given up
    private static Building FoundStorage(
        ScenarioContext context,
        ThingDef def,
        int x,
        int z
    )
    {
        var storage = context.Build(def, x, z);
        storage.SetFaction(null);
        return storage;
    }

    private static int Allowed(
        Building storage
    ) => ((IStoreSettingsParent)storage).GetStoreSettings().filter.AllowedThingDefs.Count();

    private static bool ShelfTakes(
        Building_Storage shelf,
        Thing thing
    ) => StoreUtility.TryFindBestBetterStoreCellForIn(thing, null, shelf.Map, StoragePriority.Unstored, Faction.OfPlayer, shelf.slotGroup, out _);
}
