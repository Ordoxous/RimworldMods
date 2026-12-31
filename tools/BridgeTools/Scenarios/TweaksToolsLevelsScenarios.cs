using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;
using Ordo.Tweaks;

namespace Ordo.BridgeTools.Scenarios;

// Tool fetching across MultiFloors levels: one assignment for the whole stack, and colonists taking the stairs to fetch a
// tool or put one back. The level is UpperLevel's, above the scenario's corner, with its floor from (2, 2) to (13, 13).
public static partial class TweaksScenarios
{
    private const string ToolsLevelsMods = DarkAgesTools + "," + MultiFloorsId;

    // The stack's assignments, wherever they're kept
    private static MapComponent_ToolAssignments StackAssignments(ScenarioContext context) => ToolsFetch.AssignmentsFor(context.Map);

    private static ThingWithComps PlaceToolOn(Map map, string defName, IntVec3 cell)
    {
        var tool = MakeWeapon(defName);
        GenSpawn.Spawn(tool, cell, map);
        PlacedTools.Add(tool);
        return tool;
    }

    private static string Fetches(MapComponent_ToolAssignments assignments, Pawn pawn) =>
        string.Join(", ", assignments.ToFetch(pawn).Select(tool => $"{tool.def.defName} on {tool.Map}"));

    // A miner upstairs fetches the pickaxe from a stockpile upstairs: a level isn't a home map of its own
    private static async Task ToolsLevelsMinerUpstairs(ScenarioContext context)
    {
        await WithWorkPriorities(async () =>
        {
            using var level = new UpperLevel(context);
            Stage.Stockpile(level.Map, context.Cell(10, 10));
            var pickaxe = PlaceToolOn(level.Map, "DA_MeleeWeapon_Pickaxe", context.Cell(10, 10));
            var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
            level.MoveHere(miner, context.Cell(4, 10));
            StackAssignments(context).Refresh();
            context.Check($"the miner upstairs is sent for it: [{Fetches(StackAssignments(context), miner)}]", StackAssignments(context).ToFetch(miner).Contains(pickaxe));
            await context.Until($"the miner picks it up: miner {Stage.Describe(miner)} on {miner.Map}", () => Carries(miner, pickaxe), 1500);
            context.Check("it's remembered as fetched", GameComponent_FetchedTools.IsFetched(pickaxe));
        });
    }

    // A miner on the ground takes the stairs for the pickaxe in a stockpile upstairs
    private static async Task ToolsLevelsFetchUpstairs(ScenarioContext context)
    {
        await WithWorkPriorities(async () =>
        {
            using var level = new UpperLevel(context);
            Stage.Stockpile(level.Map, context.Cell(10, 10));
            var pickaxe = PlaceToolOn(level.Map, "DA_MeleeWeapon_Pickaxe", context.Cell(10, 10));
            var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
            StackAssignments(context).Refresh();
            context.Check($"the miner on the ground is sent for it: [{Fetches(StackAssignments(context), miner)}]", StackAssignments(context).ToFetch(miner).Contains(pickaxe));
            var wentUp = false;
            await context.Until($"the miner picks it up upstairs: miner {Stage.Describe(miner)} on {miner.Map}", () =>
            {
                wentUp |= miner.Map == level.Map;
                return Carries(miner, pickaxe);
            }, 3000);
            context.Check("the miner went up for it", wentUp);
            context.Check("it's remembered as fetched", GameComponent_FetchedTools.IsFetched(pickaxe));
        });
    }

    // Two equal pickaxes upstairs: a refresh while the miner is on the way to the stairs, when neither is reserved, doesn't send
    // them for the other as well
    private static async Task ToolsLevelsFetchesOneOfTwo(ScenarioContext context)
    {
        await WithWorkPriorities(async () =>
        {
            using var level = new UpperLevel(context);
            Stage.Stockpile(level.Map, context.Cell(10, 10));
            var pickaxes = new[] { PlaceToolOn(level.Map, "DA_MeleeWeapon_Pickaxe", context.Cell(10, 10)), PlaceToolOn(level.Map, "DA_MeleeWeapon_Pickaxe", context.Cell(10, 11)) };
            var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
            StackAssignments(context).Refresh();
            await context.Until($"the miner sets off for the stairs: {Stage.Describe(miner)}", () => miner.CurJobDef?.defName == "MF_ChangeLevelThroughStair", 1500);
            StackAssignments(context).Refresh();
            context.Check($"on the way to one, they aren't sent for another: [{Fetches(StackAssignments(context), miner)}]", StackAssignments(context).ToFetch(miner).Count == 0);
            await context.Until($"the miner picks one up: {Stage.Describe(miner)} on {miner.Map}", () => pickaxes.Any(tool => Carries(miner, tool)), 3000);
            await context.Step(600);
            context.Check($"they carry one: {pickaxes.Count(tool => Carries(miner, tool))}", pickaxes.Count(tool => Carries(miner, tool)) == 1);
        });
    }

    // With mining off and no storage on the ground that takes it, the miner carries the fetched pickaxe up to the stockpile
    // there
    private static async Task ToolsLevelsHandBackUpstairs(ScenarioContext context)
    {
        await WithWorkPriorities(async () =>
        {
            using var level = new UpperLevel(context);
            var ground = Stage.Stockpile(context.Map, context.Cell(-6, 0));
            var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
            var pickaxe = PlaceTool(context, "DA_MeleeWeapon_Pickaxe", -6, 0);
            StackAssignments(context).Refresh();
            await context.Until($"the miner picks it up: miner {Stage.Describe(miner)}", () => Carries(miner, pickaxe), 1500);
            ground.Delete();
            Stage.Stockpile(level.Map, context.Cell(10, 10));
            miner.workSettings.SetPriority(WorkTypeDefOf.Mining, 0);
            StackAssignments(context).Refresh();
            context.Check("with mining off, it's to be handed back", StackAssignments(context).ToHandBack(miner).Contains(pickaxe));
            await context.Until($"the miner stores it upstairs: miner {Stage.Describe(miner)} on {miner.Map}, pickaxe at {pickaxe.PositionHeld} on {pickaxe.MapHeld}",
                () => !Carries(miner, pickaxe) && pickaxe.Spawned && pickaxe.Map == level.Map && pickaxe.IsInValidStorage(), 3000);
            context.Check("it's no longer remembered as fetched", !GameComponent_FetchedTools.IsFetched(pickaxe));
        });
    }
}
