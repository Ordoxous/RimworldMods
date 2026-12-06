using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.Tweaks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// SkilledConstruction: the furnish work type finishes frames of things with a quality, Construction the rest. The setting is
// applied at load (it adds the defs), so there's no scenario with it off; the defaults scenario checks it's on.
public static partial class TweaksScenarios
{
    private const string FurnishDefName = "Ordo_Furnish";

    private static Task SkilledConstructionDefs(
        ScenarioContext context
    )
    {
        var furnish = DefDatabase<WorkTypeDef>.GetNamedSilentFail(FurnishDefName);
        context.Check("the furnish work type exists", furnish != null && SkilledConstruction.Furnish == furnish);
        if (furnish == null)
            return Task.CompletedTask;

        context.Check($"furnish uses the Construction skill and tags: {furnish.workTags}",
            furnish.relevantSkills.SequenceEqual(new[] { SkillDefOf.Construction }) && furnish.workTags.HasFlag(WorkTags.Constructing));
        var giver = DefDatabase<WorkGiverDef>.GetNamedSilentFail("Ordo_FurnishFinishFrames");
        context.Check("furnish finishes frames", giver?.workType == furnish && giver.Worker is WorkGiver_ConstructFinishFrames);
        context.Check("vanilla's frame work giver stays in Construction",
            DefDatabase<WorkGiverDef>.GetNamed("ConstructFinishFrames").workType == WorkTypeDefOf.Construction);

        if (ModsConfig.BiotechActive)
        {
            var constructoid = DefDatabase<ThingDef>.GetNamed("Mech_Constructoid");
            var work = WorkTypes(constructoid);
            context.Check($"the constructoid can furnish: [{string.Join(", ", work)}]", work.Contains(FurnishDefName));
        }

        return Task.CompletedTask;
    }

    private static Task SkilledConstructionSimpleImprove(
        ScenarioContext context
    )
    {
        var furnish = SkilledConstruction.Furnish;
        var improve = DefDatabase<WorkGiverDef>.GetNamedSilentFail("WorkGiver_Improve");
        context.Check($"improving is furnishing work: {improve?.workType}", furnish != null && improve?.workType == furnish);
        var improving = DefDatabase<WorkTypeDef>.GetNamedSilentFail("WorkType_Improving");
        context.Check("Simple Improve's work type is hidden", improving is { visible: false });

        var field = HarmonyLib.AccessTools.Field(HarmonyLib.AccessTools.TypeByName("SimpleImprove.Core.SimpleImproveDefOf"), "WorkType_Improving");
        context.Check($"Simple Improve checks furnishing: {field?.GetValue(null)}", field?.GetValue(null) == furnish);
        return Task.CompletedTask;
    }

    // A wall (no quality) and a stool (quality) as finished frames. Construction's work giver takes only the wall, furnish's only
    // the stool; then a constructor alone builds the wall and leaves the stool, until a furnisher comes and builds it.
    private static async Task SkilledConstructionSplit(
        ScenarioContext context
    )
    {
        var furnish = SkilledConstruction.Furnish;
        context.Check("the furnish work type exists", furnish != null);
        if (furnish == null)
            return;

        var stoolDef = DefDatabase<ThingDef>.GetNamed("Stool");
        context.Check("a stool has a quality and a wall doesn't",
            stoolDef.HasComp(typeof(CompQuality)) && !ThingDefOf.Wall.HasComp(typeof(CompQuality)));

        var map = context.Map;
        var wallFrame = FilledFrame(context, ThingDefOf.Wall, ThingDefOf.WoodLog, 2, 0);
        var stoolFrame = FilledFrame(context, stoolDef, ThingDefOf.WoodLog, 2, 2);
        var wallCell = wallFrame.Position;
        var stoolCell = stoolFrame.Position;
        var built = new List<Thing>();
        try
        {
            var constructor = context.Worker(-2, 0, WorkTypeDefOf.Construction);
            constructor.skills.GetSkill(SkillDefOf.Construction).Level = 10;
            var furnisher = context.Worker(-2, 2, furnish);
            furnisher.skills.GetSkill(SkillDefOf.Construction).Level = 10;
            furnisher.DeSpawn();

            var construct = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("ConstructFinishFrames").Worker;
            var furnishing = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("Ordo_FurnishFinishFrames").Worker;
            context.Check("construct takes the wall frame", construct.JobOnThing(constructor, wallFrame) != null);
            context.Check("construct leaves the stool frame", construct.JobOnThing(constructor, stoolFrame) == null);
            context.Check("furnish leaves the wall frame", furnishing.JobOnThing(constructor, wallFrame) == null);
            context.Check("furnish takes the stool frame", furnishing.JobOnThing(constructor, stoolFrame) != null);

            await context.Until("the constructor builds the wall", () => wallCell.GetEdifice(map)?.def == ThingDefOf.Wall, 6000);
            await context.Step(2500);
            context.Check("the constructor leaves the stool", stoolFrame.Spawned && stoolCell.GetFirstThing(map, stoolDef) == null);

            GenSpawn.Spawn(furnisher, context.Cell(-2, 2), map);
            await context.Until("the furnisher builds the stool", () => stoolCell.GetFirstThing(map, stoolDef) != null, 6000);
            if (stoolCell.GetFirstThing(map, stoolDef) is { } stool)
                context.Check("the stool got a quality", stool.TryGetComp<CompQuality>() != null);
        }
        finally
        {
            foreach (var cell in new[] { wallCell, stoolCell })
            {
                built.AddRange(cell.GetThingList(map).Where(thing => thing.def == ThingDefOf.Wall || thing.def == stoolDef));
            }

            foreach (var thing in built.Where(thing => !thing.Destroyed))
            {
                thing.Destroy();
            }
        }
    }

    // Before the work type existed every pawn has furnishing off: it gets its construction priority, and a pawn that already
    // furnishes keeps its own
    private static Task SkilledConstructionPriorities(
        ScenarioContext context
    )
    {
        var furnish = SkilledConstruction.Furnish;
        context.Check("the furnish work type exists", furnish != null);
        if (furnish == null)
            return Task.CompletedTask;

        var wasManual = Find.PlaySettings.useWorkPriorities;
        Find.PlaySettings.useWorkPriorities = true;
        try
        {
            var old = context.Worker(0, 0, WorkTypeDefOf.Construction);
            old.workSettings.SetPriority(WorkTypeDefOf.Construction, 2);
            old.workSettings.SetPriority(furnish, 0);
            context.Check("an old pawn's priority is copied", SkilledConstruction.CopyPriority(old) && old.workSettings.GetPriority(furnish) == 2);

            var set = context.Worker(1, 0, WorkTypeDefOf.Construction, furnish);
            set.workSettings.SetPriority(WorkTypeDefOf.Construction, 2);
            set.workSettings.SetPriority(furnish, 4);
            context.Check("a pawn's own furnishing priority stays", !SkilledConstruction.CopyPriority(set) && set.workSettings.GetPriority(furnish) == 4);

            var idle = context.Worker(2, 0);
            context.Check("a pawn that doesn't construct doesn't furnish", !SkilledConstruction.CopyPriority(idle) && idle.workSettings.GetPriority(furnish) == 0);
        }
        finally
        {
            Find.PlaySettings.useWorkPriorities = wasManual;
        }

        return Task.CompletedTask;
    }

    private static Frame FilledFrame(
        ScenarioContext context,
        ThingDef def,
        ThingDef stuff,
        int x,
        int z
    )
    {
        var frame = (Frame)ThingMaker.MakeThing(def.frameDef, stuff);
        frame.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(frame, context.Cell(x, z), context.Map);
        foreach (var cost in def.CostListAdjusted(stuff))
        {
            var thing = ThingMaker.MakeThing(cost.thingDef);
            thing.stackCount = cost.count;
            frame.resourceContainer.TryAdd(thing);
        }

        context.Check($"the {def.label} frame is ready to finish", frame.IsCompleted());
        return frame;
    }
}
