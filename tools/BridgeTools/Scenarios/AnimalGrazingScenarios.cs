using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.AnimalGrazing;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Each scenario builds a fenced pen with a gate on the left of the site, grazing posts on the right, and a handler in the
// middle who does nothing but Handling.
public static class AnimalGrazingScenarios
{
    // Suites: "setup" for defs and patches, "ai" for handlers leading animals out and back
    public static readonly List<Scenario> All = new()
    {
        new("setup_defs_and_patches", "setup", DefsAndPatches),
        new("ai_graze_up_to_capacity_then_spill", "ai", GrazeUpToCapacityThenSpill),
        new("ai_post_filter_keeps_others_penned", "ai", PostFilterKeepsOthersPenned),
        new("ai_recall_returns_to_pen", "ai", RecallReturnsToPen),
        new("ai_removing_post_unties", "ai", RemovingPostUnties)
    };

    // Long enough for a handler to walk to the pen, rope an animal, lead it across the site and come back, several times
    private const int LeadTicks = 8000;

    private static ThingDef Def(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

    // A pen of fences from x -14 to -8 and z -3 to 3, with a gate on its right side; inside is x -13..-9, z -2..2
    private static void BuildPen(ScenarioContext context)
    {
        var fence = Def("Fence");
        for (var x = -14; x <= -8; x++)
        {
            for (var z = -3; z <= 3; z++)
            {
                var edge = x == -14 || x == -8 || z == -3 || z == 3;
                if (!edge)
                    continue;
                context.Place(x == -8 && z == 0 ? Def("FenceGate") : fence, x, z, ThingDefOf.WoodLog);
            }
        }
        context.Place(Def("PenMarker"), -11, 0, ThingDefOf.WoodLog);
    }

    private static CompGrazingPost Post(
        ScenarioContext context,
        int x,
        int z,
        int capacity
    )
    {
        var post = context.Place(GrazingDefOf.Ordo_GrazingPost, x, z).TryGetComp<CompGrazingPost>();
        post.Capacity = capacity;
        return post;
    }

    private static Pawn Handler(ScenarioContext context) => context.Worker(0, -6, WorkTypeDefOf.Handling);

    private static bool InPen(Pawn animal) => !animal.roping.IsRoped && AnimalPenUtility.GetCurrentPenOf(animal, false) != null;

    private static string Where(Pawn animal) =>
        $"{animal.LabelShort} at {animal.Position}, roped: {animal.roping.IsRoped}, post: {GrazingUtility.PostTiedTo(animal)?.parent.Position.ToString() ?? "none"}, job: {animal.CurJob?.def.defName ?? "none"}";

    private static Task DefsAndPatches(ScenarioContext context)
    {
        context.Check("the grazing post def is loaded", GrazingDefOf.Ordo_GrazingPost != null);
        context.Check("the grazing post has the comp", GrazingDefOf.Ordo_GrazingPost.HasComp(typeof(CompGrazingPost)));
        context.Check("the work giver is under Handling", DefDatabase<WorkGiverDef>.GetNamedSilentFail("Ordo_TakeToGrazingPost")?.workType == WorkTypeDefOf.Handling);

        CheckPatched(context, AccessTools.Method(typeof(Pawn_RopeTracker), nameof(Pawn_RopeTracker.RopeToSpot)), postfix: true);
        CheckPatched(context, AccessTools.Method(typeof(AnimalPenUtility), nameof(AnimalPenUtility.GetPenAnimalShouldBeTakenTo)), postfix: false);

        var post = Post(context, 6, 0, 4);
        var gizmos = post.CompGetGizmosExtra().ToList();
        context.Check($"the post has Graze, Capacity and Recall all, not Form caravan; gizmos: {gizmos.Count}", gizmos.Count == 3);
        context.Check("a new post grazes", post.Grazing);
        context.Check("a new post's filter takes cows", post.Accepts(context.Spawn("Cow", 8, 0, PawnMode.Tamed)));
        return Task.CompletedTask;
    }

    private static void CheckPatched(
        ScenarioContext context,
        System.Reflection.MethodBase method,
        bool postfix
    )
    {
        var info = Harmony.GetPatchInfo(method);
        var owners = (postfix ? info?.Postfixes : info?.Prefixes)?.Select(patch => patch.owner).ToList() ?? new List<string>();
        context.Check($"{method.DeclaringType?.Name}.{method.Name} has the mod's patch; owners: [{string.Join(", ", owners)}]", owners.Contains("Ordo.AnimalGrazing"));
    }

    // Three cows, two posts taking one each: one cow goes to each post and the third stays in the pen, and the game's pen
    // roping doesn't pull the grazing ones back
    private static async Task GrazeUpToCapacityThenSpill(ScenarioContext context)
    {
        BuildPen(context);
        var near = Post(context, 6, -4, 1);
        var far = Post(context, 10, 6, 1);
        var cows = new[]
        {
            context.Spawn("Cow", -12, -1, PawnMode.Tamed),
            context.Spawn("Cow", -10, 1, PawnMode.Tamed),
            context.Spawn("Cow", -12, 1, PawnMode.Tamed)
        };
        await context.Step(5);
        context.Check($"the cows start in the pen: {string.Join("; ", cows.Select(Where))}", cows.All(InPen));
        Handler(context);

        if (!await context.Until("a cow grazes at each post", () => near.KeptCount() == 1 && far.KeptCount() == 1, LeadTicks))
        {
            context.Fail(string.Join("; ", cows.Select(Where)));
            return;
        }

        await context.Step(2000);
        var grazing = cows.Count(GrazingUtility.IsGrazing);
        context.Check($"two cows still graze after 2000 ticks: {string.Join("; ", cows.Select(Where))}", grazing == 2);
        context.Check($"the third cow is still in the pen: {string.Join("; ", cows.Select(Where))}", cows.Count(InPen) == 1);
        context.Check($"each post holds one: near {near.TiedAnimals.Count}, far {far.TiedAnimals.Count}", near.TiedAnimals.Count == 1 && far.TiedAnimals.Count == 1);
    }

    // A post that won't take pigs leads out the cow and leaves the pig in the pen
    private static async Task PostFilterKeepsOthersPenned(ScenarioContext context)
    {
        BuildPen(context);
        var post = Post(context, 6, 0, 4);
        post.AnimalFilter.SetAllow(Def("Pig"), false);
        var cow = context.Spawn("Cow", -12, -1, PawnMode.Tamed);
        var pig = context.Spawn("Pig", -10, 1, PawnMode.Tamed);
        Handler(context);

        if (!await context.Until("the cow grazes", () => GrazingUtility.IsGrazing(cow), LeadTicks))
        {
            context.Fail(Where(cow));
            return;
        }

        await context.Step(1000);
        context.Check($"the pig stays in the pen: {Where(pig)}", InPen(pig));
    }

    // Switching a post to recall sends its animal back to the pen through the game's own roping
    private static async Task RecallReturnsToPen(ScenarioContext context)
    {
        BuildPen(context);
        var post = Post(context, 6, 0, 4);
        var cow = context.Spawn("Cow", -12, 0, PawnMode.Tamed);
        Handler(context);

        if (!await context.Until("the cow grazes", () => GrazingUtility.IsGrazing(cow), LeadTicks))
        {
            context.Fail(Where(cow));
            return;
        }

        post.Grazing = false;
        context.Check("a recalled post's animal isn't grazing", !GrazingUtility.IsGrazing(cow));
        if (!await context.Until("the cow is back in the pen", () => InPen(cow), LeadTicks))
            context.Fail(Where(cow));
        context.Check($"the post no longer lists the cow: {post.TiedAnimals.Count}", post.TiedAnimals.Count == 0);
    }

    // A post that's removed lets go of its animals, as a removed hitching spot does
    private static async Task RemovingPostUnties(ScenarioContext context)
    {
        BuildPen(context);
        var post = Post(context, 6, 0, 4);
        var cow = context.Spawn("Cow", -12, 0, PawnMode.Tamed);
        Handler(context);

        if (!await context.Until("the cow grazes", () => GrazingUtility.IsGrazing(cow), LeadTicks))
        {
            context.Fail(Where(cow));
            return;
        }

        post.parent.Destroy();
        await context.Step(5);
        context.Check($"the cow isn't tied to anything: {Where(cow)}", !cow.roping.IsRopedToSpot && !cow.roping.IsRopedToHitchingPost);
    }
}
