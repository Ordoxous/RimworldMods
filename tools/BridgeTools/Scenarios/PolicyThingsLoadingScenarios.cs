using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.DrugPolicyUi;
using Ordo.PolicyThings;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Loading policies, on an Odyssey passenger shuttle beside a small stockpile of knives. Every scenario works on a policy of
// its own that it deletes after, and puts the next policy id and the policy for new shuttles back.
public static class PolicyThingsLoadingScenarios
{
    private const string Odyssey = "Ludeon.RimWorld.Odyssey";

    // Suites: "loading" for all of them, "setup" for defs, patches and what comes over from the old mod
    public static readonly List<Scenario> All = new()
    {
        new("loading_setup", "loading setup", Setup, requiresMod: Odyssey),
        new("loading_old_drug_groups", "setup", OldDrugGroups),
        new("loading_picks_allowed", "loading", PicksAllowed, requiresMod: Odyssey),
        new("loading_hauled_and_topped_up", "loading", HauledAndToppedUp, requiresMod: Odyssey),
        new("loading_counts_add_up", "loading", CountsAddUp, requiresMod: Odyssey),
        new("loading_upgraded_on_the_way", "loading", UpgradedOnTheWay, requiresMod: Odyssey),
        new("loading_mass_limit", "loading", MassLimit, requiresMod: Odyssey),
        new("loading_beside_the_player", "loading", BesideThePlayer, requiresMod: Odyssey),
        new("loading_unload_pauses", "loading", UnloadPauses, requiresMod: Odyssey),
        new("loading_edited_and_deleted", "loading", EditedAndDeleted, requiresMod: Odyssey),
        new("loading_new_shuttles", "loading", NewShuttles, requiresMod: Odyssey),
        new("loading_menu", "loading", Menu, requiresMod: Odyssey),
        new("loading_saved", "loading", Saved, requiresMod: Odyssey),
        new("loading_other_levels", "loading", OtherLevels, requiresMod: Odyssey + ",telardo.MultiFloors")
    };

    private static ThingDef Knife => DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");
    private static ThingDef ShuttleDef => DefDatabase<ThingDef>.GetNamed("PassengerShuttle");

    private sealed class Site : IDisposable
    {
        public readonly LoadingPolicy Policy;
        public readonly Building Shuttle;
        public readonly CompTransporter Transporter;
        public readonly CompLoadingPolicy Comp;
        private readonly ScenarioContext context;
        private readonly int nextId;
        private readonly LoadingPolicy forNew;

        // A policy for knives up to good quality with no mass kept free, a shuttle, and a stockpile over (-6..-3, -3..3)
        public Site(
            ScenarioContext context
        )
        {
            this.context = context;
            nextId = Traverse.Create(LoadingPolicies.Instance).Field("nextId").GetValue<int>();
            forNew = LoadingPolicies.Instance.forNewShuttles;
            LoadingPolicies.Instance.forNewShuttles = null;
            Policy = LoadingPolicies.Instance.MakeNew("test loading");
            Policy.filter.SetAllow(Knife, true);
            Policy.filter.AllowedQualityLevels = new QualityRange(QualityCategory.Awful, QualityCategory.Good);
            Policy.freeMass = 0f;
            Shuttle = context.Build(ShuttleDef, 3, 0);
            Transporter = Shuttle.GetComp<CompTransporter>();
            Comp = Shuttle.GetComp<CompLoadingPolicy>();
            var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
            context.Map.zoneManager.RegisterZone(zone);
            foreach (var cell in CellRect.FromLimits(context.Cell(-6, -3), context.Cell(-3, 3)))
                zone.AddCell(cell);
        }

        public Thing PlaceKnife(
            QualityCategory quality,
            int x,
            int z,
            ThingDef stuff = null
        )
        {
            var knife = context.Place(Knife, x, z, stuff ?? ThingDefOf.Steel);
            knife.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
            return knife;
        }

        public bool Listed(
            Thing thing
        ) => Transporter.LeftToLoadContains(thing);

        public string List => Transporter.leftToLoad == null ? "nothing" : string.Join(", ", Transporter.leftToLoad.Select(entry => $"{entry.AnyThing?.LabelCap} x{entry.CountToTransfer}"));

        public bool Aboard(
            Thing thing
        ) => Transporter.innerContainer.Contains(thing);

        public void Dispose()
        {
            LoadingPolicies.Instance.Delete(Policy);
            LoadingPolicies.Instance.forNewShuttles = forNew;
            Traverse.Create(LoadingPolicies.Instance).Field("nextId").SetValue(nextId);
            if (!Shuttle.Destroyed)
                Transporter.innerContainer.ClearAndDestroyContents();
        }
    }

    private static Task Setup(
        ScenarioContext context
    )
    {
        context.Check("the passenger shuttle has the comp once", ShuttleDef.comps.Count(comp => comp is CompProperties_LoadingPolicy) == 1);
        context.Check("transport pods don't", !ThingDefOf.TransportPod.HasComp<CompLoadingPolicy>());
        foreach (var method in new[] { AccessTools.Method(typeof(CompTransporter), "CancelLoad", new Type[0]), AccessTools.Method(typeof(CompTransporter), "SubtractFromToLoadList") })
        {
            var info = Harmony.GetPatchInfo(method);
            context.Check($"{method.Name} is patched", info != null && info.Prefixes.Concat(info.Postfixes).Any(patch => patch.owner == PolicyThingsMod.HarmonyId));
        }

        var starter = LoadingPolicies.Instance.All.FirstOrDefault(policy => policy.label == "Sell gear below excellent");
        context.Check("the save has the starter policy", starter != null);
        if (starter == null)
            return Task.CompletedTask;
        var good = context.Place(Knife, 0, 0, ThingDefOf.Steel);
        good.TryGetComp<CompQuality>().SetQuality(QualityCategory.Good, ArtGenerationContext.Colony);
        var excellent = context.Place(Knife, 1, 0, ThingDefOf.Steel);
        excellent.TryGetComp<CompQuality>().SetQuality(QualityCategory.Excellent, ArtGenerationContext.Colony);
        var shirtDef = DefDatabase<ThingDef>.GetNamed("Apparel_BasicShirt");
        var shirt = (Apparel)context.Place(shirtDef, 2, 0, ThingDefOf.Cloth);
        shirt.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        context.Check("it allows a good knife and a normal shirt", starter.filter.Allows(good) && starter.filter.Allows(shirt));
        context.Check("but not an excellent knife", !starter.filter.Allows(excellent));
        shirt.WornByCorpse = true;
        context.Check("nor a tainted shirt, which no trader takes", !starter.filter.Allows(shirt));
        context.Check("nor steel", !starter.filter.Allows(ThingDefOf.Steel));
        context.Check("no shuttle uses it by itself", !LoadingPolicies.Users(starter).Any());
        context.Check("the window's filter lists knives, steel and shirts", LoadingPolicies.Loadable.Allows(Knife) && LoadingPolicies.Loadable.Allows(ThingDefOf.Steel) && LoadingPolicies.Loadable.Allows(shirtDef));
        return Task.CompletedTask;
    }

    // The old mod's settings file, written here if the profile has none, is read into this mod's settings
    private static Task OldDrugGroups(
        ScenarioContext context
    )
    {
        var old = LoadedModManager.GetSettingsFilename("DrugPolicyUi", "DrugPolicyUiMod");
        if (File.Exists(old))
        {
            context.NotChecked("this profile has a real Grouped Drug Policies settings file, which the test leaves alone");
            return Task.CompletedTask;
        }

        var settings = PolicyThingsMod.Settings;
        var groups = settings.groups;
        var next = settings.nextCustomId;
        try
        {
            File.WriteAllText(old, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SettingsBlock>\n<ModSettings Class=\"Ordo.DrugPolicyUi.DrugGroupsSettings\">\n"
                + "<groups><li><id>Custom_7</id><label>evening</label><members><li>Beer</li></members></li></groups>\n<nextCustomId>8</nextCustomId>\n</ModSettings>\n</SettingsBlock>");
            var imported = PolicyThingsMod.ImportDrugGroups(settings);
            context.Check($"the old mod's groups came over: {string.Join(", ", settings.groups.Select(group => $"{group.id} {group.label}"))}, next {settings.nextCustomId}",
                imported && settings.groups.Count == 1 && settings.groups[0].id == "Custom_7" && settings.groups[0].members.SequenceEqual(new[] { "Beer" }) && settings.nextCustomId == 8);
        }
        finally
        {
            File.Delete(old);
            settings.groups = groups;
            settings.nextCustomId = next;
            settings.Write();
            DrugGroups.Rebuild();
        }

        return Task.CompletedTask;
    }

    private static Task PicksAllowed(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var poor = site.PlaceKnife(QualityCategory.Poor, -6, 0);
        var good = site.PlaceKnife(QualityCategory.Good, -5, 0);
        var excellent = site.PlaceKnife(QualityCategory.Excellent, -4, 0);
        var forbidden = site.PlaceKnife(QualityCategory.Poor, -6, 1);
        forbidden.SetForbidden(true, false);
        var outside = site.PlaceKnife(QualityCategory.Poor, 0, 6);
        context.Map.areaManager.Home[outside.Position] = true;
        var steel = context.Place(ThingDefOf.Steel, -5, 1, stackCount: 20);

        site.Comp.Sync();
        context.Check($"with no policy, nothing is loaded: {site.List}", site.Transporter.groupID < 0 && !site.Transporter.AnythingLeftToLoad);
        site.Comp.SetPolicy(site.Policy);
        context.Check($"the poor and good knives are to be loaded: {site.List}", site.Listed(poor) && site.Listed(good) && site.Transporter.LoadingInProgressOrReadyToLaunch);
        context.Check("not the excellent one, the forbidden one or the steel", !site.Listed(excellent) && !site.Listed(forbidden) && !site.Listed(steel));
        context.Check("nor the one outside storage", !site.Listed(outside));
        site.Policy.storedOnly = false;
        site.Comp.Sync();
        context.Check($"unless the policy takes those too: {site.List}", site.Listed(outside));
        context.Check($"looking again doesn't list anything twice: {site.List}", site.Transporter.leftToLoad.Count == 3 && site.Transporter.leftToLoad.All(entry => entry.CountToTransfer == 1));
        return Task.CompletedTask;
    }

    private static async Task HauledAndToppedUp(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        site.Policy.filter.SetAllow(ThingDefOf.Steel, true);
        var first = site.PlaceKnife(QualityCategory.Normal, -5, 0);
        context.Place(ThingDefOf.Steel, -4, 1, stackCount: 75);
        context.Place(ThingDefOf.Steel, -4, 2, stackCount: 40);
        context.Worker(-1, 0, WorkTypeDefOf.Hauling);
        var before = Messages.liveMessages.Count;
        site.Comp.SetPolicy(site.Policy);
        int Steel() => site.Transporter.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel);
        await context.Until($"a hauler loaded the knife and all 115 steel", () => site.Aboard(first) && Steel() == 115, 6000);
        context.Check($"nothing is left to load: {site.List}", !site.Transporter.AnythingLeftToLoad);

        var second = site.PlaceKnife(QualityCategory.Poor, -5, 2);
        await context.Until("a knife that turns up later is loaded too", () => site.Aboard(second), 4000);
        var said = Messages.liveMessages.Select(message => message.text).Where(text => text.Contains("load", StringComparison.OrdinalIgnoreCase)).ToList();
        context.Check($"no message for any of it: {string.Join(" | ", said)}", said.Count == 0);
    }

    // The list is remade while haulers carry things and stacks merge aboard, so whatever the timing, what's aboard and what's
    // still wanted together never come to more than there is
    private static async Task CountsAddUp(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        site.Policy.filter.SetAllow(ThingDefOf.Steel, true);
        site.Comp.SetPolicy(site.Policy);
        const int rounds = 24;
        for (var round = 0; round < rounds; round++)
        {
            // Unloading by hand would pause the policy
            site.Transporter.innerContainer.ClearAndDestroyContents();
            await context.Step(1 + round * 31 % 250);
            // A new hauler each time, from either side, every third one without an arm: how much they can carry decides how stacks are split
            var hauler = context.Worker(round % 2 == 0 ? -1 : -8, round % 5 - 2, WorkTypeDefOf.Hauling);
            if (round % 3 == 1)
            {
                var lost = (Hediff_MissingPart)hauler.health.AddHediff(HediffDefOf.MissingBodyPart, hauler.RaceProps.body.AllParts.First(part => part.def.defName == "Arm"));
                lost.IsFresh = false; // healed over, or it bleeds and they go for treatment
            }
            var knife = site.PlaceKnife(QualityCategory.Normal, -5, 0);
            var steel = new[] { context.Place(ThingDefOf.Steel, -4, 1, stackCount: 75), context.Place(ThingDefOf.Steel, round % 3 == 0 ? -3 : -4, 2, stackCount: 40) };
            int Aboard() => site.Transporter.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel);
            int Wanted() => site.Transporter.leftToLoad?.Where(entry => entry.ThingDef == ThingDefOf.Steel).Sum(entry => entry.CountToTransfer) ?? 0;
            for (var tick = 0; tick < 3000 && !(Aboard() == 115 && site.Aboard(knife)); tick++)
            {
                await context.Step(1);
                if (Aboard() + Wanted() <= 115)
                    continue;
                context.Fail($"round {round}, tick {tick} (sync phase {(Find.TickManager.TicksGame + site.Shuttle.thingIDNumber) % 250}): {Aboard()} aboard and {site.List} wanted; "
                    + $"{hauler.CurJobDef?.defName} {hauler.CurJob?.targetA} carrying {hauler.carryTracker.CarriedThing}, up to {hauler.carryTracker.MaxStackSpaceEver(ThingDefOf.Steel)}; "
                    + $"stacks {string.Join(", ", steel.Select(stack => $"{stack} x{stack.stackCount} spawned {stack.Spawned} destroyed {stack.Destroyed}"))}; "
                    + $"aboard {string.Join(", ", site.Transporter.innerContainer.Select(thing => $"{thing} x{thing.stackCount}"))}");
                return;
            }

            context.Check($"round {round}: all aboard, nothing wanted: {Aboard()} steel, {site.List}", Aboard() == 115 && Wanted() == 0);
            hauler.Destroy();
        }
    }

    // A hauler already fetching or carrying a knife gives it up when its quality is raised past the policy, unless the player
    // asked for it
    private static async Task UpgradedOnTheWay(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var hauler = context.Worker(-1, 0, WorkTypeDefOf.Hauling);
        site.Comp.SetPolicy(site.Policy);
        bool Fetching(Thing thing) => hauler.CurJobDef == JobDefOf.HaulToTransporter && hauler.CurJob.targetA.Thing == thing;
        void Upgrade(Thing thing) => thing.TryGetComp<CompQuality>().SetQuality(QualityCategory.Excellent, ArtGenerationContext.Colony);

        foreach (var carried in new[] { false, true })
        {
            var when = carried ? "carried" : "fetched";
            var knife = site.PlaceKnife(QualityCategory.Good, -5, carried ? 2 : -2);
            site.Comp.Sync();
            await context.Until($"a good knife is being {when}", () => Fetching(knife) && (hauler.carryTracker.CarriedThing == knife) == carried, 3000);
            Upgrade(knife);
            await context.Step(2);
            context.Check($"made excellent while {when}, the hauler gives it up: {hauler.CurJobDef?.defName} {hauler.CurJob?.targetA}", !Fetching(knife));
            context.Check($"and it's off the list: {site.List}", !site.Listed(knife));
            await context.Step(1000);
            context.Check("it isn't loaded later either", !site.Aboard(knife) && !site.Listed(knife) && !knife.Destroyed);
        }

        var asked = site.PlaceKnife(QualityCategory.Excellent, -5, 0);
        if (!site.Transporter.LoadingInProgressOrReadyToLaunch)
            TransporterUtility.InitiateLoading(new[] { site.Transporter });
        var byHand = new TransferableOneWay();
        byHand.things.Add(asked);
        site.Transporter.AddToTheToLoadList(byHand, 1);
        await context.Until("an excellent knife the player asked for is loaded", () => site.Aboard(asked), 3000);
    }

    private static Task MassLimit(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var cheap = site.PlaceKnife(QualityCategory.Awful, -6, 0);
        var dear = site.PlaceKnife(QualityCategory.Good, -5, 0);
        var mass = dear.GetStatValue(StatDefOf.Mass);
        site.Policy.freeMass = site.Transporter.MassCapacity - mass * 1.5f;
        site.Comp.SetPolicy(site.Policy);
        context.Check($"room for one: the one worth more goes ({dear.MarketValue:F0} against {cheap.MarketValue:F0}): {site.List}", site.Listed(dear) && !site.Listed(cheap));

        site.Policy.filter.SetAllow(Knife, false);
        site.Policy.filter.SetAllow(ThingDefOf.Steel, true);
        context.Place(ThingDefOf.Steel, -4, 0, stackCount: 75);
        site.Policy.freeMass = site.Transporter.MassCapacity - 10f * ThingDefOf.Steel.BaseMass;
        site.Comp.Sync();
        context.Check($"part of a stack goes when that's all that fits: {site.List}", site.Transporter.leftToLoad.Count == 1 && site.Transporter.leftToLoad[0].CountToTransfer == 10);

        var aboard = ThingMaker.MakeThing(ThingDefOf.Steel);
        aboard.stackCount = 10;
        site.Transporter.innerContainer.TryAdd(aboard);
        site.Comp.Sync();
        context.Check($"cargo aboard counts, so a full shuttle asks for nothing: {site.List}", !site.Transporter.AnythingLeftToLoad);
        return Task.CompletedTask;
    }

    private static Task BesideThePlayer(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var knife = site.PlaceKnife(QualityCategory.Normal, -5, 0);
        var steel = context.Place(ThingDefOf.Steel, -4, 0, stackCount: 30);
        TransporterUtility.InitiateLoading(new[] { site.Transporter });
        var byHand = new TransferableOneWay();
        byHand.things.Add(steel);
        site.Transporter.AddToTheToLoadList(byHand, 12);

        site.Comp.SetPolicy(site.Policy);
        context.Check($"the policy adds to what the player asked for: {site.List}", site.Listed(knife) && site.Listed(steel));
        context.Check("and leaves the game's messages on for it", !site.Comp.OnlyOursLeft);
        site.Policy.filter.SetAllow(ThingDefOf.Steel, true);
        site.Comp.Sync();
        context.Check($"the player's count stands: {site.List}", site.Transporter.leftToLoad.Single(entry => entry.ThingDef == ThingDefOf.Steel).CountToTransfer == 12);
        site.Comp.SetPolicy(null);
        context.Check($"without the policy, only the player's is left: {site.List}", !site.Listed(knife) && site.Listed(steel) && site.Transporter.LoadingInProgressOrReadyToLaunch);
        return Task.CompletedTask;
    }

    private static async Task UnloadPauses(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var knife = site.PlaceKnife(QualityCategory.Normal, -5, 0);
        site.Comp.SetPolicy(site.Policy);
        site.Transporter.CancelLoad();
        context.Check("unloading pauses the policy", site.Comp.Paused && site.Comp.Policy == site.Policy);
        await context.Step(600);
        context.Check($"and it stays that way: {site.List}", !site.Listed(knife) && !site.Transporter.LoadingInProgressOrReadyToLaunch);
        context.Check($"the shuttle says so: {site.Comp.CompInspectStringExtra()}", site.Comp.CompInspectStringExtra().Contains("paused"));

        // What a launch does to the shuttle, without the flight
        var position = site.Shuttle.Position;
        var launchable = site.Transporter.Launchable;
        var launched = launchable.lastLaunchTick;
        launchable.lastLaunchTick = Find.TickManager.TicksGame;
        site.Shuttle.DeSpawn();
        GenSpawn.Spawn(site.Shuttle, position, context.Map);
        launchable.lastLaunchTick = launched;
        context.Check("a launch ends the pause", !site.Comp.Paused && site.Comp.Policy == site.Policy);
        await context.Until("back home, it's loading again", () => site.Listed(knife), 600);
    }

    private static async Task EditedAndDeleted(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        var knife = site.PlaceKnife(QualityCategory.Normal, -5, 0);
        site.Comp.SetPolicy(site.Policy);
        context.Check($"the knife is to be loaded: {site.List}", site.Listed(knife));
        site.Policy.filter.AllowedQualityLevels = new QualityRange(QualityCategory.Awful, QualityCategory.Poor);
        LoadingPolicies.Instance.version++;
        await context.Step(5);
        context.Check($"an edit that rules it out takes it off the list, at once: {site.List}", !site.Listed(knife));
        context.Check("and a shuttle with nothing to load isn't loading", !site.Transporter.LoadingInProgressOrReadyToLaunch);

        site.Policy.filter.AllowedQualityLevels = QualityRange.All;
        site.Comp.Sync();
        context.Check($"allowed again, it's back: {site.List}", site.Listed(knife));
        LoadingPolicies.Instance.Delete(site.Policy);
        await context.Step(5);
        context.Check($"deleting the policy clears the shuttle's: {site.List}", site.Comp.Policy == null && !site.Listed(knife));
    }

    private static Task NewShuttles(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        context.Check("a shuttle built with no policy for new ones has none", site.Comp.Policy == null);
        LoadingPolicies.Instance.forNewShuttles = site.Policy;
        var built = context.Build(ShuttleDef, 9, 0).GetComp<CompLoadingPolicy>();
        context.Check("with one, a new shuttle starts with it", built.Policy == site.Policy);
        built.SetPolicy(null);
        var position = built.parent.Position;
        built.parent.DeSpawn();
        GenSpawn.Spawn(built.parent, position, context.Map);
        context.Check("but a shuttle set to none keeps none when it lands", built.Policy == null);
        return Task.CompletedTask;
    }

    private static Task Menu(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        Command_Action Gizmo() => Stage.SelectionGizmos().OfType<Command_Action>().FirstOrDefault(command => command.defaultLabel.StartsWith("Loading"));
        Stage.Select(site.Shuttle);
        context.Check("a shuttle has the button", Gizmo() != null);
        if (Gizmo() == null)
            return Task.CompletedTask;
        context.Choose(context.OpenMenu(Gizmo()), "test loading");
        context.Check("picking a policy sets it", site.Comp.Policy == site.Policy);
        context.Check($"and the button names it: {Gizmo().defaultLabel}", Gizmo().defaultLabel.Contains("test loading", StringComparison.OrdinalIgnoreCase));
        context.Choose(context.OpenMenu(Gizmo()), "Pause \"test loading\"");
        context.Check("it can be paused", site.Comp.Paused);
        context.Choose(context.OpenMenu(Gizmo()), "Resume \"test loading\"");
        context.Check("and resumed", !site.Comp.Paused);

        var other = context.Build(ShuttleDef, 9, 0);
        Stage.Select(site.Shuttle, other);
        context.Choose(context.OpenMenu(Gizmo()), "No policy");
        context.Choose(context.OpenMenu(Gizmo()), "test loading");
        context.Check("with two selected, both get the choice", site.Comp.Policy == site.Policy && other.GetComp<CompLoadingPolicy>().Policy == site.Policy);
        return Task.CompletedTask;
    }

    private static Task Saved(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        site.Policy.storedOnly = false;
        site.Policy.freeMass = 230f;
        var policy = site.Policy;
        var path = Path.Combine(Path.GetTempPath(), "ordo_policythings_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref policy, "policy");
            Scribe.saver.FinalizeSaving();
            LoadingPolicy loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "policy");
            Scribe.loader.FinalizeLoading();
            context.Check($"a policy is saved whole: {loaded?.label}, free {loaded?.freeMass}, stored only {loaded?.storedOnly}, {loaded?.filter.AllowedQualityLevels}",
                loaded != null && loaded.label == "test loading" && loaded.id == site.Policy.id && loaded.freeMass == 230f && !loaded.storedOnly
                && loaded.filter.Allows(Knife) && !loaded.filter.Allows(ThingDefOf.Steel) && loaded.filter.AllowedQualityLevels == site.Policy.filter.AllowedQualityLevels);
        }
        finally
        {
            File.Delete(path);
        }

        // What the shuttle itself writes: its policy by reference, its pause, and which entries are the policy's
        var knife = site.PlaceKnife(QualityCategory.Normal, -5, 0);
        site.Policy.freeMass = 0f;
        site.Comp.SetPolicy(site.Policy);
        var text = Scribe.saver.DebugOutputFor(site.Shuttle);
        context.Check("a shuttle saves its policy and the policy's entries",
            text.Contains($"<ordoLoadingPolicy>{site.Policy.GetUniqueLoadID()}</ordoLoadingPolicy>") && text.Contains("<ordoLoadingOurs>") && text.Contains(knife.GetUniqueLoadID()));
        return Task.CompletedTask;
    }

    private static Task OtherLevels(
        ScenarioContext context
    )
    {
        using var site = new Site(context);
        using var level = new UpperLevel(context);
        if (level.Map == null)
            return Task.CompletedTask;
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, level.Map.zoneManager);
        level.Map.zoneManager.RegisterZone(zone);
        foreach (var cell in level.ZoneCells(context))
            zone.AddCell(cell);
        var knife = ThingMaker.MakeThing(Knife, ThingDefOf.Steel);
        knife.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        GenSpawn.Spawn(knife, context.Cell(10, 10), level.Map);
        site.Comp.SetPolicy(site.Policy);
        context.Check($"a knife in storage upstairs is to be loaded: {site.List}", site.Listed(knife));
        return Task.CompletedTask;
    }
}
