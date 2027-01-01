using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.AnimalGrazing;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Each scenario builds a fenced pen with a gate on the left of the site, grazing posts on the right, and a handler in the
// middle who does nothing but Handling.
public static partial class AnimalGrazingScenarios
{
    // Suites: "setup" for defs and patches, "ai" for handlers leading animals out and back
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, "Ordo.AnimalGrazing")),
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
        new("recall_threat_near_posts_only", "recall", ThreatNearPostsOnly),
        new("recall_launch_posts_off_ship", "recall alert", LaunchRecallsPostsOffShip, requiresMod: Odyssey),
        new("recall_threat_hysteresis", "recall", ThreatHysteresis),
        new("recall_hunting_predator", "recall", HuntingPredatorRecalls),
        new("recall_temperature", "recall", TemperatureRecalls),
        new("recall_temperature_outlasts_threat", "recall", TemperatureOutlastsThreat),
        new("recall_harmful_weather", "recall", HarmfulWeatherRecalls),
        new("ai_sick_animal_returns_to_pen", "ai recall", SickAnimalReturnsToPen),
        new("recall_wounded_until_tended", "recall", WoundedUntilTended),
        new("food_regrowth_resumes", "food recall", RegrowthResumes),
        new("food_overlapping_posts_share", "food", OverlappingPostsShare),
        new("ui_multi_select_sets_all", "ui", MultiSelectSetsAll),
        new("ui_launch_dialog_line", "ui alert", LaunchDialogLine, requiresMod: Odyssey),
        new("ai_launch_boards_then_cancel", "ai alert", LaunchBoardsThenCancel, requiresMod: Odyssey),
        new("state_dropped_rope_forgotten", "state", DroppedRopeForgotten),
        new("reach_limits_food", "reach food", ReachLimitsFood),
        new("reach_limits_wander_and_flee", "reach", ReachLimitsWanderAndFlee),
        new("state_settings_survive_save", "state", SettingsSurviveSave),
        new("alert_off_gravship", "alert", AlertOffGravship, requiresMod: Odyssey),
        new("mounts_riding_unties", "mounts", RidingUnties, requiresMod: GiddyUpId),
        new("mounts_ridden_left_alone", "mounts ai", RiddenLeftAlone, requiresMod: GiddyUpId),
        new("mounts_rider_leads_to_post", "mounts ai", RiderLeadsMountToPost, requiresMod: GiddyUpId),
        new("mounts_waiting_left_alone", "mounts ai", WaitingMountLeftAlone, requiresMod: GiddyUpId),
        new("mounts_parked_stays_in_reach", "mounts reach", ParkedMountStaysInReach, requiresMod: GiddyUpAndOwnership),
        new("mounts_parked_left_alone", "mounts ai", ParkedMountLeftAlone, requiresMod: GiddyUpAndOwnership)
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
        bool pasture = true,
        ThingDef stuff = null
    )
    {
        var post = context.Place(GrazingDefOf.Ordo_GrazingPost, x, z, stuff ?? ThingDefOf.WoodLog).TryGetComp<CompGrazingPost>();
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
        foreach (var cell in GenRadial.RadialCellsAround(center, RopeReach.Max + 1f, true).Where(cell => cell.InBounds(context.Map)))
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

        CheckPatched(context, AccessTools.Method(typeof(FoodUtility), nameof(FoodUtility.BestFoodSourceOnMap)), postfix: false);
        CheckPatched(context, AccessTools.Method(typeof(JobGiver_WanderRoped), nameof(JobGiver_WanderRoped.TryGiveJob)), postfix: false);
        var flee = Harmony.GetPatchInfo(AccessTools.Method(typeof(CellFinderLoose), nameof(CellFinderLoose.CanFleeToLocation)));
        context.Check("the flee check has the mod's transpiler", flee?.Transpilers.Any(patch => patch.owner == "Ordo.AnimalGrazing") == true);
        var lambdas = Harmony.GetAllPatchedMethods().Where(method => method.DeclaringType?.DeclaringType == typeof(FoodUtility)
            && Harmony.GetPatchInfo(method)?.Transpilers.Any(patch => patch.owner == "Ordo.AnimalGrazing") == true).ToList();
        context.Check($"the food validator lambda has the mod's transpiler: [{string.Join(", ", lambdas.Select(method => method.Name))}]", lambdas.Count > 0);
        if (ModsConfig.OdysseyActive)
            CheckPatched(context, AccessTools.Method(typeof(Precept_GravshipLaunch), nameof(Precept_GravshipLaunch.GetRitualBeginWindow)), postfix: true);
        CheckPatched(context, AccessTools.Method(typeof(RitualBehaviorWorker_GravshipLaunch), nameof(RitualBehaviorWorker_GravshipLaunch.TryExecuteOn)), postfix: true);
        CheckPatched(context, AccessTools.Method(typeof(AnimalPenUtility), nameof(AnimalPenUtility.GetHitchingPostAnimalShouldBeTakenTo)), postfix: false);

        var post = Post(context, 6, 0, 4);
        var gizmos = post.CompGetGizmosExtra().ToList();
        context.Check($"the post has Graze, Capacity, Reach and Recall all, not Form caravan; gizmos: {gizmos.Count}", gizmos.Count == 4);
        context.Check($"a new post has the default reach: {post.Reach}", post.Reach == AnimalGrazingMod.Settings.defaultReach);

        // A lone wooden fence post: the fence atlas, linked to nothing, in the look a wooden fence draws
        var graphic = post.parent.Graphic;
        var sub = (graphic as Graphic_Linked)?.subGraphic as Graphic_Appearances;
        context.Check($"the post draws as a linked fence graphic: {graphic?.GetType().Name}, {sub?.GetType().Name}", sub != null);
        var texture = sub?.MatSingleFor(post.parent)?.mainTexture;
        var woodFence = sub?.SubGraphicFor(ThingDefOf.WoodLog).MatSingle.mainTexture;
        context.Check($"the post uses the wooden fence texture: {texture?.name}, a wooden fence draws {woodFence?.name}", texture != null && texture != BaseContent.BadTex && texture == woodFence);
        var steel = Post(context, 10, 6, 4, pasture: false, stuff: ThingDefOf.Steel);
        var steelTexture = ((steel.parent.Graphic as Graphic_Linked)?.subGraphic)?.MatSingleFor(steel.parent)?.mainTexture;
        context.Check($"a steel post uses the metal fence texture: {steelTexture?.name}", steelTexture != null && steelTexture.name.Contains("Metal"));
        context.Check($"the post is built from one unit of material: {GrazingDefOf.Ordo_GrazingPost.MadeFromStuff}, {GrazingDefOf.Ordo_GrazingPost.costStuffCount}", GrazingDefOf.Ordo_GrazingPost.MadeFromStuff && GrazingDefOf.Ordo_GrazingPost.costStuffCount == 1);
        context.Check($"the build menu icon loads: {GrazingDefOf.Ordo_GrazingPost.uiIcon?.name}", GrazingDefOf.Ordo_GrazingPost.uiIcon != null && GrazingDefOf.Ordo_GrazingPost.uiIcon != BaseContent.BadTex);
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

    // A cow that falls sick is led back to the pen and stays there while the other keeps grazing; recovered, it's led out again
    private static async Task SickAnimalReturnsToPen(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.recallSick = true;
            settings.threatRecall = ThreatRecall.Off;
            BuildPen(context);
            var post = Post(context, 6, 0, 4);
            var sick = context.Spawn("Cow", -12, 0, PawnMode.Tamed);
            var healthy = context.Spawn("Cow", -10, 1, PawnMode.Tamed);
            Handler(context);
            string Both() => $"{Where(sick)}; {Where(healthy)}";

            if (!await context.Until("both cows graze", () => GrazingUtility.IsGrazing(sick) && GrazingUtility.IsGrazing(healthy), LeadTicks))
            {
                context.Fail(Both());
                return;
            }

            var flu = sick.health.AddHediff(DefDatabase<HediffDef>.GetNamed("Animal_Flu"));
            flu.Severity = 0.1f;
            context.Check($"the post doesn't keep the sick cow, and keeps the other: {post.KeptCount()}", !post.Keeps(sick) && post.Keeps(healthy) && post.KeptCount() == 1);
            context.Check($"the inspect string counts it: {post.CompInspectStringExtra()}", post.CompInspectStringExtra().Contains("Sick or wounded, to be led back to their pen: 1"));
            settings.recallSick = false;
            context.Check("with the setting off, the post keeps the sick cow", post.Keeps(sick));
            settings.recallSick = true;

            if (!await context.Until("the sick cow is back in the pen", () => InPen(sick), LeadTicks))
            {
                context.Fail(Both());
                return;
            }
            await context.Step(2000);
            context.Check($"2000 ticks later it's still in the pen and the other still grazes: {Both()}", InPen(sick) && GrazingUtility.IsGrazing(healthy) && post.Grazing);

            sick.health.RemoveHediff(flu);
            if (!await context.Until("recovered, the cow grazes again", () => GrazingUtility.IsGrazing(sick), LeadTicks))
                context.Fail(Both());
        }
        finally
        {
            snapshot.Restore();
        }
    }

    // A post lets go of a cow with an untended wound or a freshly lost part, and keeps it once that's tended, or only a scar
    private static Task WoundedUntilTended(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.recallSick = true;
            var post = Post(context, 6, 0, 4);
            var cow = TiedCow(context, post, 7, 1);
            var health = cow.health;
            context.Check("the post keeps the unhurt cow", post.Keeps(cow));

            Hediff Cut()
            {
                var cut = HediffMaker.MakeHediff(HediffDefOf.Cut, cow, cow.RaceProps.body.corePart);
                cut.Severity = 3f;
                health.AddHediff(cut);
                return cut;
            }

            var wound = Cut();
            context.Check("a cut that needs tending: the post doesn't keep the cow", wound.TendableNow() && !post.Keeps(cow));
            settings.recallSick = false;
            context.Check("with the setting off, it does", post.Keeps(cow));
            settings.recallSick = true;
            wound.Tended(1f, 1f);
            context.Check("tended, but not healed: the post keeps the cow", health.hediffSet.hediffs.Contains(wound) && post.Keeps(cow));

            var scar = Cut();
            context.Check("a second, untended cut: the post doesn't keep the cow", !post.Keeps(cow));
            scar.TryGetComp<HediffComp_GetsPermanent>().IsPermanent = true;
            context.Check("once it's a scar, it does", scar.IsPermanent() && post.Keeps(cow));

            var ear = health.hediffSet.GetNotMissingParts().First(part => part.def.defName == "Ear");
            var missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, cow, ear);
            health.AddHediff(missing);
            missing.IsFresh = true;
            context.Check("a freshly lost ear: the post doesn't keep the cow", missing.TendableNow() && !post.Keeps(cow));
            missing.Tended(1f, 1f);
            context.Check("once that's tended, it does", post.Keeps(cow));
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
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
        foreach (var cell in GenRadial.RadialCellsAround(center, RopeReach.Max + 1f, true).Where(cell => cell.InBounds(context.Map)))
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

    // Settings a scenario changes, put back in its finally
    private sealed class SettingsSnapshot
    {
        private readonly ThreatRecall threatRecall;
        private readonly int threatRadius;
        private readonly bool resumeAfterThreat;
        private readonly bool recallWhenGrazedOut;
        private readonly float grazedOutDays;
        private readonly bool recallBeforeLaunch;
        private readonly float defaultReach;
        private readonly bool recallInBadTemperature;
        private readonly bool recallInBadWeather;
        private readonly bool resumeAfterRegrowth;
        private readonly bool recallSick;

        public SettingsSnapshot()
        {
            var s = AnimalGrazingMod.Settings;
            (threatRecall, threatRadius, resumeAfterThreat) = (s.threatRecall, s.threatRadius, s.resumeAfterThreat);
            (recallWhenGrazedOut, grazedOutDays, recallBeforeLaunch, defaultReach) = (s.recallWhenGrazedOut, s.grazedOutDays, s.recallBeforeLaunch, s.defaultReach);
            (recallInBadTemperature, recallInBadWeather, resumeAfterRegrowth, recallSick) = (s.recallInBadTemperature, s.recallInBadWeather, s.resumeAfterRegrowth, s.recallSick);
        }

        public void Restore()
        {
            var s = AnimalGrazingMod.Settings;
            (s.threatRecall, s.threatRadius, s.resumeAfterThreat) = (threatRecall, threatRadius, resumeAfterThreat);
            (s.recallWhenGrazedOut, s.grazedOutDays, s.recallBeforeLaunch, s.defaultReach) = (recallWhenGrazedOut, grazedOutDays, recallBeforeLaunch, defaultReach);
            (s.recallInBadTemperature, s.recallInBadWeather, s.resumeAfterRegrowth, s.recallSick) = (recallInBadTemperature, recallInBadWeather, resumeAfterRegrowth, recallSick);
        }
    }

    // Anywhere on the map: a threat recalls every grazing post, and they graze again once it's gone; a post the player recalled
    // stays recalled. Off: a threat recalls nothing
    private static Task ThreatRecallsAndResumes(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.threatRecall = ThreatRecall.AnywhereOnMap;
            settings.resumeAfterThreat = true;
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
            context.Check($"with the threat just gone, it waits before grazing again: {grazing.Grazing}", !grazing.Grazing);
            grazing.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"with the threat gone, it grazes again: grazing {grazing.Grazing}, reason {grazing.AutoRecalled}", grazing.Grazing && grazing.AutoRecalled == RecallReason.None);
            context.Check("the post the player recalled stays recalled", !recalledByPlayer.Grazing);

            settings.threatRecall = ThreatRecall.Off;
            var second = context.Spawn("Muffalo", -14, 14, PawnMode.Manhunter);
            component.Check();
            context.Check("with threat recall off, a threat doesn't recall", grazing.Grazing);
            second.Destroy();
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // Near the posts: only the post within the threat distance recalls; without resuming, it stays recalled after the threat
    private static Task ThreatNearPostsOnly(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.threatRecall = ThreatRecall.NearPosts;
            settings.threatRadius = 10;
            settings.resumeAfterThreat = false;
            var near = Post(context, -10, 10, 4);
            var far = Post(context, 12, -12, 4);
            var component = GrazingMapComponent.For(context.Map);

            var muffalo = context.Spawn("Muffalo", -14, 14, PawnMode.Manhunter);
            component.Check();
            context.Check($"the post 6 cells from the threat recalls: {near.Grazing}, {near.AutoRecalled}", !near.Grazing && near.AutoRecalled == RecallReason.Threat);
            context.Check($"the post 37 cells away keeps grazing: {far.Grazing}", far.Grazing);

            muffalo.Destroy();
            component.Check();
            context.Check($"without resuming, the recalled post stays recalled after the threat: {near.Grazing}, {near.AutoRecalled}", !near.Grazing && near.AutoRecalled == RecallReason.Threat);
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // Opening the launch dialog recalls the posts off the gravship's substructure, not the one on it, and not with the setting off
    private static Task LaunchRecallsPostsOffShip(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        var onShipCell = context.Cell(6, 6);
        try
        {
            context.Map.terrainGrid.SetFoundation(onShipCell, TerrainDefOf.Substructure);
            var offShip = Post(context, 6, 0, 4);
            var onShip = Post(context, 6, 6, 4);
            var postfix = AccessTools.Method(typeof(Ordo.AnimalGrazing.Patches), "GetRitualBeginWindow_Postfix");
            var target = new TargetInfo(context.Cell(0, 0), context.Map);

            settings.recallBeforeLaunch = false;
            postfix.Invoke(null, new object[] { target });
            context.Check("with the setting off, opening the launch dialog recalls nothing", offShip.Grazing && onShip.Grazing);

            settings.recallBeforeLaunch = true;
            postfix.Invoke(null, new object[] { target });
            context.Check($"the post off the ship is recalled for the launch: {offShip.Grazing}, {offShip.AutoRecalled}", !offShip.Grazing && offShip.AutoRecalled == RecallReason.Launch);
            context.Check("the post on the ship keeps grazing", onShip.Grazing);
            context.Check("the inspect string says why", offShip.CompInspectStringExtra().Contains("gravship launch"));
        }
        finally
        {
            context.Map.terrainGrid.RemoveFoundation(onShipCell, false);
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // A tied cow looks for food within its post's reach: hay 6 cells off is out of reach at 4, in reach at 8; hay 10 cells off is
    // out of the game's 8 but in reach at 12. The food report's cells follow the reach too
    private static Task ReachLimitsFood(ScenarioContext context)
    {
        var post = Post(context, 6, 0, 4, pasture: false);
        BareGround(context, post.parent.Position);
        var cow = TiedCow(context, post, 6, 1);
        var hay = context.Place(Def("Hay"), 12, 0, stackCount: 10);

        Thing Found() => FoodUtility.BestFoodSourceOnMap(cow, cow, false, out _, FoodPreferability.MealLavish, allowPlant: true);

        post.Reach = 4;
        context.Check($"the cow's reach is the post's: {RopeReach.For(cow)}", RopeReach.For(cow) == 4f);
        context.Check($"reach 4: hay 6 cells off isn't found: {Found()}", Found() == null);
        var small = post.RefreshReport().Cells;

        post.Reach = 8;
        context.Check($"reach 8: hay 6 cells off is found: {Found()}", Found() == hay);

        hay.Position = context.Cell(16, 0);
        context.Check($"reach 8: hay 10 cells off isn't found: {Found()}", Found() == null);
        post.Reach = 12;
        context.Check($"reach 12: hay 10 cells off is found: {Found()}", Found() == hay);
        var large = post.RefreshReport().Cells;
        context.Check($"the report covers more cells with more reach: {small} at 4, {large} at 12", large > small * 4);

        post.Reach = 50;
        context.Check($"reach is capped: {post.Reach}", post.Reach == RopeReach.Max);
        return Task.CompletedTask;
    }

    // Wandering and fleeing follow the reach: at 12 the cow wanders up to 10 cells out and may flee 10 cells, which the game's 8
    // doesn't allow; the shared wander giver's radius is put back afterwards
    private static Task ReachLimitsWanderAndFlee(ScenarioContext context)
    {
        var post = Post(context, 6, 0, 4, pasture: false);
        BareGround(context, post.parent.Position);
        var cow = TiedCow(context, post, 6, 1);
        var farCell = context.Cell(16, 0);

        post.Reach = 8;
        context.Check("reach 8: the cow may not flee 10 cells", !CellFinderLoose.CanFleeToLocation(cow, farCell));
        post.Reach = 12;
        context.Check("reach 12: the cow may flee 10 cells", CellFinderLoose.CanFleeToLocation(cow, farCell));

        var giver = new JobGiver_WanderRoped();
        var furthest = 0f;
        var outside = 0;
        for (var i = 0; i < 60; i++)
        {
            var job = giver.TryGiveJob(cow);
            if (job?.def != JobDefOf.GotoWander)
                continue;
            var distance = job.targetA.Cell.DistanceTo(post.parent.Position);
            furthest = System.Math.Max(furthest, distance);
            if (distance > 10.5f)
                outside++;
        }
        context.Check($"reach 12: the cow wanders beyond the game's 6 cells (furthest {furthest:0.#})", furthest > 6.5f);
        context.Check($"reach 12: the cow never wanders beyond 10 cells ({outside} times)", outside == 0);
        context.Check($"the shared wander giver's radius is put back: {giver.wanderRadius}", giver.wanderRadius == 6f);
        return Task.CompletedTask;
    }

    // The post's own state saves and loads: recall and its reason, capacity and filter
    private static Task SettingsSurviveSave(ScenarioContext context)
    {
        var post = (Thing)ThingMaker.MakeThing(GrazingDefOf.Ordo_GrazingPost, ThingDefOf.WoodLog);
        var comp = post.TryGetComp<CompGrazingPost>();
        comp.AnimalFilter.CopyAllowancesFrom(AnimalPenUtility.GetFixedAnimalFilter());
        comp.AnimalFilter.SetAllow(Def("Pig"), false);
        comp.Capacity = 9;
        comp.Reach = 13;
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
            context.Check($"reach loads: {back.Reach}", back.Reach == 13f);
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

    // A recalled post stays recalled while the threat is just beyond the distance, and grazes again only once it's 10 cells further
    // and an hour has passed
    private static Task ThreatHysteresis(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.threatRecall = ThreatRecall.NearPosts;
            settings.threatRadius = 10;
            settings.resumeAfterThreat = true;
            var post = Post(context, -10, 10, 4);
            var component = GrazingMapComponent.For(context.Map);
            var muffalo = context.Spawn("Muffalo", -10, 2, PawnMode.Manhunter, hold: true);

            component.Check();
            context.Check($"8 cells away, the threat recalls the post: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Threat);

            // 14 cells: beyond the distance of 10, inside the margin of 10 more
            muffalo.Position = context.Cell(-10, -4);
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"14 cells away, within the margin, it stays recalled and the wait starts again: {post.Grazing}", !post.Grazing && post.LastHazardTick == Find.TickManager.TicksGame);

            // 26 cells: beyond the margin
            muffalo.Position = context.Cell(-10, -16);
            component.Check();
            context.Check($"26 cells away but within the hour, it still waits: {post.Grazing}", !post.Grazing);
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"26 cells away after an hour, it grazes again: {post.Grazing}, {post.AutoRecalled}", post.Grazing && post.AutoRecalled == RecallReason.None);
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // A wild predator isn't hostile to the colony, but one hunting a tied cow recalls the post; one that isn't hunting doesn't
    private static Task HuntingPredatorRecalls(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.threatRecall = ThreatRecall.NearPosts;
            settings.threatRadius = 20;
            var post = Post(context, 6, 0, 4);
            var cow = TiedCow(context, post, 7, 1);
            var cougar = context.Spawn("Cougar", 12, 8, PawnMode.Wild);
            var component = GrazingMapComponent.For(context.Map);

            context.Check("a wild cougar isn't a hostile threat to the colony", !GenHostility.AnyHostileActiveThreatToPlayer(context.Map));
            component.Check();
            context.Check($"a cougar that isn't hunting doesn't recall the post: {post.Grazing}", post.Grazing);

            cougar.jobs.StartJob(JobMaker.MakeJob(JobDefOf.PredatorHunt, cow), JobCondition.InterruptForced);
            context.Check($"the cougar is hunting the cow: {cougar.CurJob?.def.defName}", GrazingMapComponent.IsHuntingPlayerAnimal(cougar));
            component.Check();
            context.Check($"the hunting cougar recalls the post as a threat: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Threat);
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // A closed, roofed room around the post, whose temperature the scenario sets. Returns its cells, for taking the roof off.
    private static List<IntVec3> Room(
        ScenarioContext context,
        int x1,
        int z1,
        int x2,
        int z2
    )
    {
        var cells = new List<IntVec3>();
        for (var x = x1; x <= x2; x++)
        {
            for (var z = z1; z <= z2; z++)
            {
                if (x == x1 || x == x2 || z == z1 || z == z2)
                    context.Place(ThingDefOf.Wall, x, z, ThingDefOf.WoodLog);
                var cell = context.Cell(x, z);
                context.Map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                cells.Add(cell);
            }
        }
        context.Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
        return cells;
    }

    // Freezing at the post recalls it for temperature and stops handlers bringing more; back to mild, it grazes again after an hour
    private static Task TemperatureRecalls(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        List<IntVec3> roofed = null;
        try
        {
            settings.recallInBadTemperature = true;
            settings.threatRecall = ThreatRecall.Off;
            roofed = Room(context, 2, -4, 10, 4);
            var post = Post(context, 6, 0, 4);
            var cow = TiedCow(context, post, 7, 1);
            var other = context.Spawn("Cow", 5, -2, PawnMode.Tamed);
            var roper = context.Colonist(4, 2);
            var room = post.parent.Position.GetRoom(context.Map);
            context.Check($"the post is in a closed room: {room?.CellCount} cells, outdoors {room?.UsesOutdoorTemperature}", room != null && !room.UsesOutdoorTemperature);
            if (room == null)
                return Task.CompletedTask;
            var component = GrazingMapComponent.For(context.Map);
            var safe = cow.SafeTemperatureRange();

            room.Temperature = safe.min - 20f;
            component.Check();
            context.Check($"at {room.Temperature:0}°C (cow safe from {safe.min:0}°C) the post recalls for temperature: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Temperature);
            context.Check($"the inspect string says it's too cold: {post.CompInspectStringExtra()}", post.CompInspectStringExtra().Contains("too cold"));
            post.Grazing = true;
            context.Check("handlers won't bring a cow to a freezing post", !GrazingHazards.SafeFor(post, other) && GrazingUtility.BestPostFor(roper, other) == null);
            component.Check();

            room.Temperature = safe.min + 3f;
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"just inside the safe range, it stays recalled: {post.Grazing}", !post.Grazing);

            room.Temperature = 15f;
            component.Check();
            context.Check($"at 15°C it still waits an hour: {post.Grazing}", !post.Grazing);
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"at 15°C after an hour it grazes again: {post.Grazing}, {post.AutoRecalled}", post.Grazing && post.AutoRecalled == RecallReason.None);
        }
        finally
        {
            if (roofed != null)
                foreach (var cell in roofed)
                    context.Map.roofGrid.SetRoof(cell, null);
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // A threat that comes and goes while the post is recalled for the cold doesn't send the herd back into it, and neither
    // does cold that sets in while the herd is away from a threat
    private static Task TemperatureOutlastsThreat(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        List<IntVec3> roofed = null;
        Pawn threat = null;
        try
        {
            settings.recallInBadTemperature = true;
            settings.threatRecall = ThreatRecall.AnywhereOnMap;
            settings.resumeAfterThreat = true;
            roofed = Room(context, 2, -4, 10, 4);
            var post = Post(context, 6, 0, 4);
            var cow = TiedCow(context, post, 7, 1);
            var room = post.parent.Position.GetRoom(context.Map);
            context.Check($"the post is in a closed room: {room?.CellCount} cells", room != null && !room.UsesOutdoorTemperature);
            if (room == null)
                return Task.CompletedTask;
            var component = GrazingMapComponent.For(context.Map);
            var freezing = cow.SafeTemperatureRange().min - 20f;

            void ThreatComesAndGoes()
            {
                threat = context.Spawn("Muffalo", -14, 14, PawnMode.Manhunter);
                component.Check();
                context.Check($"the threat is why the post is recalled: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Threat);
            }

            void AnHourAfterTheThreat()
            {
                threat.Destroy();
                threat = null;
                post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
                component.Check();
            }

            room.Temperature = freezing;
            component.Check();
            context.Check($"the cold recalls the post: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Temperature);
            ThreatComesAndGoes();
            AnHourAfterTheThreat();
            context.Check($"an hour after the threat, the cold still keeps it recalled: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Temperature);
            context.Check($"the inspect string says it's too cold: {post.CompInspectStringExtra()}", post.CompInspectStringExtra().Contains("too cold"));

            room.Temperature = 15f;
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"an hour after it warms up, it grazes again: {post.Grazing}, {post.AutoRecalled}", post.Grazing && post.AutoRecalled == RecallReason.None);

            ThreatComesAndGoes();
            room.Temperature = freezing;
            AnHourAfterTheThreat();
            context.Check($"cold that set in during a threat keeps it recalled after it: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Temperature);

            settings.recallInBadTemperature = false;
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"with temperature recall off, the cold doesn't hold it: {post.Grazing}", post.Grazing);
        }
        finally
        {
            threat?.Destroy();
            if (roofed != null)
                foreach (var cell in roofed)
                    context.Map.roofGrid.SetRoof(cell, null);
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // Toxic fallout recalls a post in the open; once it ends, the post grazes again after an hour; with the setting off it doesn't recall
    private static Task HarmfulWeatherRecalls(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        GameCondition fallout = null;
        try
        {
            settings.threatRecall = ThreatRecall.Off;
            settings.recallInBadWeather = true;
            var post = Post(context, 6, 0, 4);
            var component = GrazingMapComponent.For(context.Map);
            fallout = GameConditionMaker.MakeConditionPermanent(DefDatabase<GameConditionDef>.GetNamed("ToxicFallout"));
            context.Map.gameConditionManager.RegisterCondition(fallout);

            component.Check();
            context.Check($"toxic fallout recalls the post: {post.Grazing}, {post.AutoRecalled}", !post.Grazing && post.AutoRecalled == RecallReason.Weather);
            context.Check($"the inspect string names it: {post.CompInspectStringExtra()}", post.CompInspectStringExtra().Contains(fallout.def.label));

            fallout.End();
            fallout = null;
            post.LastHazardTick -= GrazingMapComponent.ResumeDelayTicks;
            component.Check();
            context.Check($"once the fallout ends and an hour passes, it grazes again: {post.Grazing}", post.Grazing);

            settings.recallInBadWeather = false;
            fallout = GameConditionMaker.MakeConditionPermanent(DefDatabase<GameConditionDef>.GetNamed("ToxicFallout"));
            context.Map.gameConditionManager.RegisterCondition(fallout);
            component.Check();
            context.Check("with the setting off, fallout doesn't recall", post.Grazing);
        }
        finally
        {
            fallout?.End();
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // A grazed-out post on bare ground grazes again once there's food for its old herd for a day, and not with the setting off
    private static Task RegrowthResumes(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        try
        {
            settings.recallWhenGrazedOut = true;
            settings.grazedOutDays = 0.5f;
            settings.threatRecall = ThreatRecall.Off;
            var post = Post(context, 6, 0, 4, pasture: false);
            BareGround(context, post.parent.Position);
            var cow = TiedCow(context, post, 7, 1);
            var component = GrazingMapComponent.For(context.Map);
            component.Check();
            context.Check($"the post recalls as grazed out: {post.AutoRecalled}", post.AutoRecalled == RecallReason.GrazedOut);
            context.Check($"it remembers what the herd ate: {post.GrazedOutEatenPerDay:0.##}", post.GrazedOutEatenPerDay > 0f);
            cow.roping.UnropeFromSpot();

            // Hay for one and a half days of the cow's food stands in for grass grown back
            var hay = Def("Hay");
            var needed = UnityEngine.Mathf.CeilToInt(post.GrazedOutEatenPerDay * 1.5f / hay.GetStatValueAbstract(StatDefOf.Nutrition));
            for (var placed = 0; placed < needed; placed += hay.stackLimit)
                context.Place(hay, 8, -2 + placed / hay.stackLimit, stackCount: System.Math.Min(hay.stackLimit, needed - placed));

            settings.resumeAfterRegrowth = false;
            component.Check();
            context.Check("with the setting off, it stays recalled", !post.Grazing);

            settings.resumeAfterRegrowth = true;
            component.Check();
            context.Check($"with food for the old herd for a day and a half, it grazes again: {post.Grazing}", post.Grazing);
        }
        finally
        {
            snapshot.Restore();
        }
        return Task.CompletedTask;
    }

    // Hay in reach of two grazing posts counts half for each; once one is recalled, the other counts all of it, and so does placing
    private static Task OverlappingPostsShare(ScenarioContext context)
    {
        var left = Post(context, 4, 0, 4, pasture: false);
        var right = Post(context, 9, 0, 4, pasture: false);
        BareGround(context, context.Cell(6, 0));
        var hay = context.Place(Def("Hay"), 6, 3, stackCount: 20);
        var full = hay.GetStatValue(StatDefOf.Nutrition) * 20;

        var shared = left.RefreshReport().StandingNutrition;
        context.Check($"with both grazing, each counts half the hay: {shared:0.##} of {full:0.##}", System.Math.Abs(shared - full / 2f) < 0.01f);
        var placing = GrazingReport.ForFood(context.Map, context.Cell(6, -2), null, 8f).StandingNutrition;
        context.Check($"a post being placed beside both counts a third: {placing:0.##}", System.Math.Abs(placing - full / 3f) < 0.01f);

        right.Grazing = false;
        var alone = left.RefreshReport().StandingNutrition;
        context.Check($"with the other recalled, it counts all of it: {alone:0.##}", System.Math.Abs(alone - full) < 0.01f);
        return Task.CompletedTask;
    }

    // With two posts of different capacity and reach selected, their buttons group into one, and the slider sets both
    private static Task MultiSelectSetsAll(ScenarioContext context)
    {
        var a = Post(context, 4, 0, 4);
        var b = Post(context, 10, 0, 6);
        b.Reach = 10;
        Stage.Select(a.parent, b.parent);
        try
        {
            Command_Action Gizmo(CompGrazingPost post, string start) =>
                post.CompGetGizmosExtra().OfType<Command_Action>().First(command => command.defaultLabel.StartsWith(start));

            foreach (var (start, value, read) in new (string, int, System.Func<CompGrazingPost, float>)[] { ("Capacity", 9, post => post.Capacity), ("Reach", 12, post => post.Reach) })
            {
                var first = Gizmo(a, start);
                var second = Gizmo(b, start);
                context.Check($"{start}: the two posts' buttons group despite different values ({first.defaultLabel} / {second.defaultLabel})", first.GroupsWith(second) && !first.InheritInteractionsFrom(second));
                first.action();
                var slider = Find.WindowStack.WindowOfType<Dialog_Slider>();
                context.Check($"{start}: clicking opens one slider", slider != null && Find.WindowStack.Windows.Count(window => window is Dialog_Slider) == 1);
                if (slider == null)
                    continue;
                slider.confirmAction(value);
                slider.Close(false);
                context.Check($"{start}: the slider sets both posts: {read(a)}, {read(b)}", read(a) == value && read(b) == value);
            }
        }
        finally
        {
            Find.Selector.ClearSelection();
        }
        return Task.CompletedTask;
    }

    // A launch unties the grazing cows, which walk aboard with no handler leading them off; cancelled, nothing is left tied, and
    // once the post grazes again a handler leads them back out
    private static async Task LaunchBoardsThenCancel(ScenarioContext context)
    {
        var settings = AnimalGrazingMod.Settings;
        var snapshot = new SettingsSnapshot();
        var map = context.Map;
        var ship = new List<IntVec3>();
        Building_GravEngine engine = null;
        try
        {
            settings.recallBeforeLaunch = true;
            settings.threatRecall = ThreatRecall.Off;
            BuildPen(context);
            for (var x = 2; x <= 12; x++)
                for (var z = 5; z <= 14; z++)
                    ship.Add(context.Cell(x, z));
            foreach (var cell in ship)
                map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);
            for (var x = 2; x <= 12; x++)
            {
                for (var z = 5; z <= 14; z++)
                {
                    if (x == 2 || x == 12 || z == 5 || z == 14)
                        context.Place(x == 5 && z == 5 ? ThingDefOf.Door : ThingDefOf.Wall, x, z, ThingDefOf.WoodLog);
                    map.roofGrid.SetRoof(context.Cell(x, z), RoofDefOf.RoofConstructed);
                }
            }
            engine = (Building_GravEngine)context.Place(ThingDefOf.GravEngine, 9, 11);
            var console = context.Place(ThingDefOf.PilotConsole, 5, 12);
            map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            context.Check("the console has found the engine", console.TryGetComp<CompPilotConsole>()?.engine == engine);

            var post = Post(context, 6, -4, 4);
            var cows = new[] { TiedCow(context, post, 7, -4), TiedCow(context, post, 6, -5) };
            string Cows() => string.Join("; ", cows.Select(Where));
            // Not a pilot, which takes Intellectual, so the launch gets as far as sending the animals and no further
            var handler = Handler(context);
            TestColonist.MakeIncapable(handler, WorkTags.Intellectual);

            var ritual = Find.IdeoManager.IdeosListForReading.SelectMany(ideo => ideo.PreceptsListForReading).OfType<Precept_GravshipLaunch>().FirstOrDefault();
            context.Check("the game has the gravship launch ritual", ritual != null);
            if (ritual == null)
                return;
            var target = new TargetInfo(console);
            var assignments = new RitualRoleAssignments(ritual, target);
            Ordo.AnimalGrazing.GrazingUtility.RecallForLaunch(map);
            context.Check("the pen would take the recalled cow before the launch", AnimalPenUtility.GetPenAnimalShouldBeTakenTo(handler, cows[0], out _) != null);

            context.Check("nobody here can pilot", ritual.behavior.CanStartRitualNow(target, ritual) != null);
            // The game's own start of the launch. Without a pilot it makes no ritual lord, but sends the animals all the same
            ritual.behavior.TryExecuteOn(target, null, ritual, null, assignments);
            context.Check($"both cows are to board: {engine.pawnsToBoard?.Count}", engine.pawnsToBoard != null && cows.All(engine.pawnsToBoard.Contains));
            context.Check($"both are untied: {Cows()}; the post lists {post.TiedAnimals.Count}", cows.All(cow => !cow.roping.IsRoped && GrazingUtility.PostTiedTo(cow) == null) && post.TiedAnimals.Count == 0);
            context.Check("no pen or hitching spot takes a boarding cow", AnimalPenUtility.GetPenAnimalShouldBeTakenTo(handler, cows[0], out _) == null
                && AnimalPenUtility.GetHitchingPostAnimalShouldBeTakenTo(handler, cows[0], out _) == null && GrazingUtility.BusyElsewhere(cows[0]));

            var led = false;
            if (!await context.Until("both cows are aboard", () =>
                {
                    led |= cows.Any(cow => cow.roping.IsRoped);
                    return cows.All(GrazingUtility.IsOnGravship);
                }, LeadTicks))
            {
                context.Fail(Cows());
                return;
            }
            await context.Step(600);
            context.Check($"they stay aboard, and no handler led them: {Cows()}", cows.All(GrazingUtility.IsOnGravship) && !led && !cows.Any(cow => cow.roping.IsRoped));

            // Cancelled, as LordJob_Ritual.Cleanup does it
            ritual.behavior.Cleanup(new LordJob_Ritual(target, ritual, null, ritual.behavior.def.stages, assignments));
            context.Check($"after cancelling, nothing is boarding or tied: {Cows()}", engine.pawnsToBoard == null && cows.All(cow => GrazingUtility.PostTiedTo(cow) == null));
            post.Grazing = true;
            if (!await context.Until("handlers lead both cows out again", () => cows.All(cow => cow.roping.IsRopedToSpot && GrazingUtility.IsGrazing(cow)), LeadTicks))
                context.Fail(Cows());
        }
        finally
        {
            if (engine != null)
            {
                engine.pawnsToBoard = null;
                engine.pawnsToLeave = null;
            }
            foreach (var cell in ship)
            {
                map.roofGrid.SetRoof(cell, null);
                foreach (var building in cell.GetThingList(map).OfType<Building>().ToList())
                    building.Destroy();
            }
            foreach (var cell in ship)
                if (map.terrainGrid.FoundationAt(cell) != null)
                    map.terrainGrid.RemoveFoundation(cell, false);
            snapshot.Restore();
        }
    }

    // When the game drops a tied animal's rope but leaves it on the post's list, the next check takes it off
    private static Task DroppedRopeForgotten(ScenarioContext context)
    {
        var post = Post(context, 6, 0, 4);
        var dropped = TiedCow(context, post, 7, 0);
        var tied = TiedCow(context, post, 6, 1);
        dropped.roping.BreakRopeWithRoper();
        context.Check($"the game drops the rope but leaves the cow listed: {Where(dropped)}", !dropped.roping.IsRoped && post.TiedAnimals.Contains(dropped));
        context.Map.GetComponent<GrazingMapComponent>().Check();
        context.Check($"the check takes it off the post: {Where(dropped)}", !post.TiedAnimals.Contains(dropped) && !GrazingUtility.IsGrazing(dropped));
        context.Check($"the cow still tied stays: {Where(tied)}", post.TiedAnimals.Contains(tied) && tied.roping.IsRopedToSpot);
        return Task.CompletedTask;
    }

    // The launch dialog's line names an animal tied off the ship: in red as left behind, or as walking aboard by itself when
    // colony animals are to board. One standing on the ship counts as aboard
    private static Task LaunchDialogLine(ScenarioContext context)
    {
        var info = Harmony.GetPatchInfo(AccessTools.Method(typeof(Dialog_BeginRitual), nameof(Dialog_BeginRitual.DrawExtraInfo)));
        context.Check("the ritual dialog's extra info has the mod's postfix", info?.Postfixes.Any(patch => patch.owner == "Ordo.AnimalGrazing") == true);

        var post = Post(context, 6, 0, 4);
        var cow = TiedCow(context, post, 7, 1);
        var line = Ordo.AnimalGrazing.Patches.LaunchLine(context.Map, false);
        context.Check($"the line names the cow off the ship: {line}", line != null && line.Contains(cow.LabelShort) && line.Contains("left behind"));
        line = Ordo.AnimalGrazing.Patches.LaunchLine(context.Map, true);
        context.Check($"boarding colony animals, it says the cow walks aboard: {line}", line != null && line.Contains(cow.LabelShort) && line.Contains("by themselves") && !line.Contains("left behind"));
        context.Check($"the map's animals not aboard are just the cow: {GrazingUtility.AnimalsNotAboard(context.Map).Count}", GrazingUtility.AnimalsNotAboard(context.Map).SequenceEqual(new[] { cow }));

        var under = cow.Position;
        context.Map.terrainGrid.SetFoundation(under, TerrainDefOf.Substructure);
        context.Check("a cow standing on the ship is aboard, though tied to a post off it", GrazingUtility.AnimalsNotAboard(context.Map).Count == 0);
        context.Map.terrainGrid.RemoveFoundation(under, false);

        cow.roping.UnropeFromSpot();
        line = Ordo.AnimalGrazing.Patches.LaunchLine(context.Map, false);
        context.Check($"untied, the line says all are aboard: {line}", line != null && line.Contains("All grazing animals are back aboard"));
        return Task.CompletedTask;
    }
}
