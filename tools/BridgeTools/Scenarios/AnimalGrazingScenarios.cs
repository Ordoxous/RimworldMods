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
        new("ai_removing_post_unties", "ai", RemovingPostUnties),
        new("food_report_counts_reach_and_herd", "food", ReportCountsReachAndHerd),
        new("food_grazed_out_recalls", "food recall", GrazedOutRecalls),
        new("food_placement_needs_food", "food", PlacementNeedsFood),
        new("food_post_takes_only_what_it_can_feed", "food", PostTakesOnlyWhatItCanFeed),
        new("ai_no_food_no_animals", "ai food", NoFoodNoAnimals),
        new("recall_threat_and_resume", "recall", ThreatRecallsAndResumes),
        new("state_settings_survive_save", "state", SettingsSurviveSave),
        new("alert_off_gravship", "alert", AlertOffGravship, requiresMod: Odyssey)
    };

    private const string Odyssey = "ludeon.rimworld.odyssey";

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

    // A post with grown grass planted around it, so whether handlers bring animals doesn't depend on the test map's plants
    private static CompGrazingPost Post(
        ScenarioContext context,
        int x,
        int z,
        int capacity,
        bool pasture = true
    )
    {
        var post = context.Place(GrazingDefOf.Ordo_GrazingPost, x, z).TryGetComp<CompGrazingPost>();
        post.Capacity = capacity;
        if (pasture)
            Pasture(context, post.parent.Position, 4f);
        return post;
    }

    private static void Pasture(
        ScenarioContext context,
        IntVec3 center,
        float radius
    )
    {
        var grass = Def("Plant_Grass");
        foreach (var cell in GenRadial.RadialCellsAround(center, radius, false))
        {
            if (!cell.InBounds(context.Map) || !cell.Standable(context.Map) || cell.GetPlant(context.Map) != null || cell.GetEdifice(context.Map) != null)
                continue;
            var plant = (Plant)ThingMaker.MakeThing(grass);
            plant.Growth = 1f;
            GenSpawn.Spawn(plant, cell, context.Map);
        }
    }

    // Concrete and no plants within reach: nothing to eat and nothing regrowing
    private static void BareGround(
        ScenarioContext context,
        IntVec3 center
    )
    {
        ClearPlants(context, center);
        foreach (var cell in GenRadial.RadialCellsAround(center, GrazingReport.Reach + 1f, true).Where(cell => cell.InBounds(context.Map)))
            context.Map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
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

    // Removes every plant within reach of a post, so the scenario knows exactly what food is there
    private static void ClearPlants(
        ScenarioContext context,
        IntVec3 center
    )
    {
        foreach (var cell in GenRadial.RadialCellsAround(center, GrazingReport.Reach + 1f, true).Where(cell => cell.InBounds(context.Map)))
            foreach (var plant in cell.GetThingList(context.Map).OfType<Plant>().ToList())
                plant.Destroy();
    }

    private static Pawn TiedCow(
        ScenarioContext context,
        CompGrazingPost post,
        int x,
        int z
    )
    {
        var cow = context.Spawn("Cow", x, z, PawnMode.Tamed);
        cow.roping.RopeToSpot(post.parent.Position);
        return cow;
    }

    // Standing food is the grown grass and the hay in reach, not the hay beyond it; the herd is the tied cow
    private static Task ReportCountsReachAndHerd(ScenarioContext context)
    {
        var post = Post(context, 6, 0, 4);
        ClearPlants(context, post.parent.Position);
        var grass = Def("Plant_Grass");
        var expected = 0f;
        foreach (var (x, z) in new[] { (7, 0), (6, 2), (4, -3), (9, 3) })
        {
            var plant = (Plant)context.Place(grass, x, z);
            plant.Growth = 1f;
            expected += plant.GetStatValue(StatDefOf.Nutrition);
        }
        var hay = context.Place(Def("Hay"), 8, -1, stackCount: 10);
        expected += hay.GetStatValue(StatDefOf.Nutrition) * 10;
        context.Place(Def("Hay"), 15, 0, stackCount: 10);

        var empty = post.RefreshReport();
        context.Check($"standing food is the grass and near hay: {empty.StandingNutrition:0.###}, expected {expected:0.###}", System.Math.Abs(empty.StandingNutrition - expected) < 0.001f);
        context.Check($"with no animals there's no herd and no end date: herd {empty.Herd}, days {empty.Days}", empty.Herd == 0 && float.IsPositiveInfinity(empty.Days));
        context.Check($"the cells in reach are counted: {empty.Cells}", empty.Cells > 150);

        var cow = TiedCow(context, post, 7, 1);
        context.Check($"the post keeps the tied cow: {Where(cow)}", post.Keeps(cow) && GrazingUtility.IsGrazing(cow));
        var report = post.RefreshReport();
        var eats = SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(cow);
        context.Check($"the herd is the cow: herd {report.Herd}, eats {report.EatenPerDay:0.###}, expected {eats:0.###}", report.Herd == 1 && System.Math.Abs(report.EatenPerDay - eats) < 0.001f);

        var inspect = post.CompInspectStringExtra();
        context.Check($"the inspect string shows the food: {inspect}", inspect.Contains("Food in reach") && inspect.Contains("1 animals eat"));
        return Task.CompletedTask;
    }

    // On bare concrete nothing grows, so a tied cow has no food and the post recalls it; with the setting off it doesn't
    private static Task GrazedOutRecalls(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var (wasOn, wasDays) = (settings.recallWhenGrazedOut, settings.grazedOutDays);
        try
        {
            var post = Post(context, 6, 0, 4, pasture: false);
            BareGround(context, post.parent.Position);
            var cow = TiedCow(context, post, 7, 1);
            var component = GrazingMapComponent.For(context.Map);

            settings.recallWhenGrazedOut = false;
            component.Check();
            context.Check("with the setting off, the post keeps grazing", post.Grazing);

            settings.recallWhenGrazedOut = true;
            settings.grazedOutDays = 0.5f;
            var report = post.RefreshReport();
            context.Check($"nothing to eat and nothing regrowing: standing {report.StandingNutrition}, regrowth {report.RegrowthPerDay}, days {report.Days}", report.Days < 0.5f);
            component.Check();
            context.Check($"the post recalled its animals as grazed out: grazing {post.Grazing}, reason {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.GrazedOut);
            context.Check($"the cow is no longer kept, so it'll be penned: {Where(cow)}", !GrazingUtility.IsGrazing(cow));
            context.Check("the inspect string says why", post.CompInspectStringExtra().Contains("running out"));

            component.Check();
            context.Check("a grazed-out post stays recalled", !post.Grazing);
        }
        finally
        {
            settings.recallWhenGrazedOut = wasOn;
            settings.grazedOutDays = wasDays;
        }
        return Task.CompletedTask;
    }

    // A threat recalls every grazing post, and they graze again once it's gone; a post the player recalled stays recalled
    private static Task ThreatRecallsAndResumes(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var wasOn = settings.recallOnThreat;
        try
        {
            settings.recallOnThreat = true;
            var grazing = Post(context, 6, 0, 4);
            var recalledByPlayer = Post(context, 6, 6, 4);
            recalledByPlayer.Grazing = false;
            var component = GrazingMapComponent.For(context.Map);

            var muffalo = context.Spawn("Muffalo", -14, 14, PawnMode.Manhunter);
            context.Check("a manhunter is an active threat", GenHostility.AnyHostileActiveThreatToPlayer(context.Map));
            component.Check();
            context.Check($"the grazing post recalled for the threat: grazing {grazing.Grazing}, reason {grazing.AutoRecalled}", !grazing.Grazing && grazing.AutoRecalled == RecallReason.Threat);
            context.Check("the inspect string says why", grazing.CompInspectStringExtra().Contains("threat"));

            muffalo.Destroy();
            component.Check();
            context.Check($"with the threat gone, it grazes again: grazing {grazing.Grazing}, reason {grazing.AutoRecalled}", grazing.Grazing && grazing.AutoRecalled == RecallReason.None);
            context.Check("the post the player recalled stays recalled", !recalledByPlayer.Grazing);

            settings.recallOnThreat = false;
            var second = context.Spawn("Muffalo", -14, 14, PawnMode.Manhunter);
            component.Check();
            context.Check("with the setting off, a threat doesn't recall", grazing.Grazing);
            second.Destroy();
        }
        finally
        {
            settings.recallOnThreat = wasOn;
        }
        return Task.CompletedTask;
    }

    // The post's own state saves and loads: recall and its reason, capacity and filter
    private static Task SettingsSurviveSave(ScenarioContext context)
    {
        var post = (Thing)ThingMaker.MakeThing(GrazingDefOf.Ordo_GrazingPost);
        var comp = post.TryGetComp<CompGrazingPost>();
        comp.AnimalFilter.CopyAllowancesFrom(AnimalPenUtility.GetFixedAnimalFilter());
        comp.AnimalFilter.SetAllow(Def("Pig"), false);
        comp.Capacity = 9;
        comp.AutoRecall(RecallReason.Threat);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ordo_animalgrazing_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref post, "thing");
            Scribe.saver.FinalizeSaving();

            Thing loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "thing");
            Scribe.loader.FinalizeLoading();

            var back = loaded?.TryGetComp<CompGrazingPost>();
            context.Check("the post loads with its comp", back != null);
            if (back == null)
                return Task.CompletedTask;
            context.Check($"recall and reason load: grazing {back.Grazing}, reason {back.AutoRecalled}", !back.Grazing && back.AutoRecalled == RecallReason.Threat);
            context.Check($"capacity loads: {back.Capacity}", back.Capacity == 9);
            context.Check("the filter loads: cows allowed, pigs not", back.AnimalFilter.Allows(ThingDefOf.Cow) && !back.AnimalFilter.Allows(Def("Pig")));
            loaded.Destroy();
        }
        finally
        {
            System.IO.File.Delete(path);
        }
        return Task.CompletedTask;
    }

    // With a grav engine on the map, an animal tied to a post off the substructure raises the alert; one on it doesn't
    private static Task AlertOffGravship(ScenarioContext context)
    {
        var onShipCell = context.Cell(6, 6);
        try
        {
            context.Map.terrainGrid.SetFoundation(onShipCell, TerrainDefOf.Substructure);
            var offShip = Post(context, 6, 0, 4);
            var onShip = Post(context, 6, 6, 4);
            var outside = TiedCow(context, offShip, 7, 0);
            var aboard = TiedCow(context, onShip, 7, 6);
            var alert = new Alert_AnimalsGrazingOffGravship();

            context.Check("no alert without a grav engine", !alert.GetReport().active);

            var engine = context.Place(Def("GravEngine"), -8, 8);
            var report = alert.GetReport();
            var culprits = report.AllCulprits.Select(target => target.Thing).ToList();
            context.Check($"the alert names the cow off the ship: [{string.Join(", ", culprits)}]", report.active && culprits.Contains(outside));
            context.Check("the alert leaves out the cow on the ship", !culprits.Contains(aboard));
            context.Check("the explanation names the cow", alert.GetExplanation().ToString().Contains(outside.LabelShort));
            engine.Destroy();
        }
        finally
        {
            context.Map.terrainGrid.RemoveFoundation(onShipCell, false);
        }
        return Task.CompletedTask;
    }

    // A post can't be placed with nothing to eat in reach, and can once there's grass
    private static Task PlacementNeedsFood(ScenarioContext context)
    {
        var def = GrazingDefOf.Ordo_GrazingPost;
        var worker = def.PlaceWorkers?.OfType<PlaceWorker_GrazingReach>().FirstOrDefault();
        context.Check("the post has the reach place worker", worker != null);
        if (worker == null)
            return Task.CompletedTask;

        var cell = context.Cell(6, 0);
        BareGround(context, cell);
        var bare = worker.AllowsPlacing(def, cell, Rot4.North, context.Map);
        context.Check($"refused on bare ground: {bare.Accepted}, \"{bare.Reason}\"", !bare.Accepted && bare.Reason.Contains("Nothing for animals to eat"));

        var plant = (Plant)context.Place(Def("Plant_Grass"), 9, 2);
        plant.Growth = 1f;
        context.Check("allowed with grass in reach", worker.AllowsPlacing(def, cell, Rot4.North, context.Map).Accepted);
        return Task.CompletedTask;
    }

    // Hay for one cow for most of a day, on concrete where nothing regrows: the post takes the first cow and not a second
    private static Task PostTakesOnlyWhatItCanFeed(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var (wasOn, wasDays) = (settings.recallWhenGrazedOut, settings.grazedOutDays);
        try
        {
            settings.recallWhenGrazedOut = true;
            settings.grazedOutDays = 0.5f;
            var post = Post(context, 6, 0, 4, pasture: false);
            BareGround(context, post.parent.Position);
            var first = context.Spawn("Cow", 2, 4, PawnMode.Tamed);
            var second = context.Spawn("Cow", 2, -4, PawnMode.Tamed);
            var roper = context.Colonist(0, 0);

            var eats = SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(first);
            var hayDef = Def("Hay");
            var count = UnityEngine.Mathf.CeilToInt(eats * 0.75f / hayDef.GetStatValueAbstract(StatDefOf.Nutrition));
            context.Place(hayDef, 8, -1, stackCount: count);
            var report = post.RefreshReport();
            context.Check($"one cow's food: {report.StandingNutrition:0.##} for {eats:0.##} a day, nothing regrowing ({report.RegrowthPerDay:0.###})", report.HasFood && report.RegrowthPerDay == 0f);

            context.Check($"the post takes the first cow: {GrazingUtility.BestPostFor(roper, first)?.Position.ToString() ?? "none"}", GrazingUtility.BestPostFor(roper, first) == post.parent);
            first.roping.RopeToSpot(post.parent.Position);
            context.Check("the first cow grazes", GrazingUtility.IsGrazing(first));
            context.Check($"but has no food for a second: {GrazingUtility.BestPostFor(roper, second)?.Position.ToString() ?? "none"}", GrazingUtility.BestPostFor(roper, second) == null);

            settings.recallWhenGrazedOut = false;
            context.Check("with grazed-out recall off, any food is enough for a second cow", GrazingUtility.BestPostFor(roper, second) == post.parent);
        }
        finally
        {
            settings.recallWhenGrazedOut = wasOn;
            settings.grazedOutDays = wasDays;
        }
        return Task.CompletedTask;
    }

    // A handler leaves a cow in the pen when the only post has nothing to eat in reach, and the post doesn't recall
    private static async Task NoFoodNoAnimals(ScenarioContext context)
    {
        BuildPen(context);
        var post = Post(context, 6, 0, 4, pasture: false);
        BareGround(context, post.parent.Position);
        var cow = context.Spawn("Cow", -12, 0, PawnMode.Tamed);
        Handler(context);

        await context.Step(3000);
        context.Check($"the cow stays in the pen: {Where(cow)}", InPen(cow));
        context.Check($"the post is still set to graze: {post.Grazing}, {post.AutoRecalled}", post.Grazing && post.AutoRecalled == RecallReason.None);
        var inspect = post.CompInspectStringExtra();
        context.Check($"the inspect string says there's nothing to eat: {inspect}", inspect.Contains("Nothing to eat"));
    }
}
