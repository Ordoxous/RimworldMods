using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Better Autocast's drafted buffs wait for a fight (CombatOnlyAutocast, setting CombatOnlyAutocast). The psycaster has the
// real psycast with its autocast toggle on, and Better Autocast's own tick casts it. VEF's and VPE's types by reflection.
// Then Mend and Enchant quality on items in transporters (AutocastInTransporters, setting AutocastInTransporters).
public static partial class TweaksScenarios
{
    private const string BetterAutocastId = "dev.tobot.vpe.betterautocast";

    // Better Autocast looks every 30 ticks while drafted, and the cast itself takes under 100
    private const int AutocastWait = 600;

    private static Pawn Autocaster(
        ScenarioContext context,
        string psycast,
        int x,
        int z
    )
    {
        var pawn = context.Colonist(x, z);
        pawn.ChangePsylinkLevel(6, false);
        pawn.psychicEntropy.OffsetPsyfocusDirectly(1f);
        var comp = pawn.AllComps.First(c => c.GetType().FullName == "VEF.Abilities.CompAbilities");
        var def = GenDefDatabase.GetDef(AccessTools.TypeByName("VEF.Abilities.AbilityDef"), psycast);
        AccessTools.Method(comp.GetType(), "GiveAbility").Invoke(comp, new object[] { def });
        var ability = ((IEnumerable)AccessTools.Property(comp.GetType(), "LearnedAbilities").GetValue(comp)).Cast<object>()
            .First(a => AccessTools.Field(a.GetType(), "def").GetValue(a) == def);
        AccessTools.Field(ability.GetType(), "autoCast").SetValue(ability, true);

        var args = new object[] { null };
        var enabled = (bool)AccessTools.Method(ability.GetType(), "IsEnabledForPawn").Invoke(ability, args);
        context.Check($"{psycast} can be cast: {args[0]}", enabled);
        context.Check($"psyfocus is full: {pawn.psychicEntropy.CurrentPsyfocus:P0}", pawn.psychicEntropy.CurrentPsyfocus > 0.9f);
        return pawn;
    }

    private static bool HasBuff(
        Pawn pawn,
        string psycast
    ) => pawn.health.hediffSet.hediffs.Any(hediff => hediff.def.defName == psycast);

    private static async Task StaysUncast(
        ScenarioContext context,
        Pawn pawn,
        string psycast
    )
    {
        await context.Step(AutocastWait);
        context.Check($"{psycast} wasn't cast: psyfocus {pawn.psychicEntropy.CurrentPsyfocus:P0}", !HasBuff(pawn, psycast) && pawn.Drafted);
    }

    // The report: drafted with nobody about. The enemy then turns up, and it's cast
    private static async Task AutocastWaitsForThreat(
        ScenarioContext context,
        string psycast
    )
    {
        var pawn = Autocaster(context, psycast, 0, 0);
        await StaysUncast(context, pawn, psycast);
        context.Spawn("Pirate", 10, 0, PawnMode.Enemy, hold: true);
        await context.Until($"{psycast} is cast with an enemy near", () => HasBuff(pawn, psycast), AutocastWait);
    }

    // The bug itself, and that the scenarios above would see a cast
    private static async Task AutocastOff(
        ScenarioContext context
    ) => await WithSetting("CombatOnlyAutocast", "false", async () =>
    {
        var pawn = Autocaster(context, "VPE_FiringFocus", 0, 0);
        await context.Until("off, it's cast with no enemy at all", () => HasBuff(pawn, "VPE_FiringFocus"), AutocastWait);
    });

    private static async Task AutocastDownedEnemy(
        ScenarioContext context
    )
    {
        var enemy = context.Spawn("Pirate", 10, 0, PawnMode.Enemy, hold: true);
        // Only spares it the chance of dying on going down; the anesthetic downs it
        enemy.health.forceDowned = true;
        enemy.health.AddHediff(HediffDefOf.Anesthetic).Severity = 1f;
        context.Check("the enemy is down", enemy.Downed);
        await StaysUncast(context, Autocaster(context, "VPE_FiringFocus", 0, 0), "VPE_FiringFocus");
    }

    // 42 cells apart, corner to corner of the test map: too far to be near, until the pawn attacks
    private static async Task AutocastFarEnemy(
        ScenarioContext context
    )
    {
        var enemy = context.Spawn("Pirate", 15, 15, PawnMode.Enemy, hold: true);
        enemy.equipment.DestroyAllEquipment();
        var pawn = Autocaster(context, "VPE_FiringFocus", -15, -15);
        pawn.drafter.FireAtWill = false;
        pawn.equipment.DestroyAllEquipment();
        pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_SniperRifle")));
        await StaysUncast(context, pawn, "VPE_FiringFocus");

        var job = JobMaker.MakeJob(JobDefOf.AttackStatic, enemy);
        job.playerForced = true;
        pawn.jobs.TryTakeOrderedJob(job, JobTag.DraftedOrder);
        await context.Until("it's cast once the pawn attacks", () => HasBuff(pawn, "VPE_FiringFocus"), AutocastWait);
    }

    // Deathshield is an emergency cast, never held: it goes on another colonist with no enemy about
    private static async Task AutocastDeathshield(
        ScenarioContext context
    )
    {
        var other = context.Colonist(3, 0);
        var pawn = Autocaster(context, "VPE_Deathshield", 0, 0);
        await context.Until("Deathshield is cast with no enemy", () => HasBuff(other, "VPE_DeathShield") || HasBuff(pawn, "VPE_DeathShield"), AutocastWait * 2);
    }

    // Better Autocast looks every 600 ticks while undrafted; then the walk, and up to 720 ticks of casting
    private const int UndraftedAutocastWait = 3000;

    // An undrafted psycaster, sensitive enough to mend 80 hit points and enchant up to excellent, and a steel knife in a
    // transporter at the other end of the map
    private static (Pawn Pawn, Thing Knife, CompTransporter Transporter) TransporterAutocaster(
        ScenarioContext context,
        string transporterDef,
        string psycast
    )
    {
        var transporter = context.Build(DefDatabase<ThingDef>.GetNamed(transporterDef), 8, 0).TryGetComp<CompTransporter>();
        var knife = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife"), ThingDefOf.Steel);
        knife.TryGetComp<CompQuality>().SetQuality(QualityCategory.Poor, ArtGenerationContext.Colony);
        knife.HitPoints = knife.MaxHitPoints / 5;
        context.Check("the knife is loaded", transporter.innerContainer.TryAdd(knife));

        var pawn = Autocaster(context, psycast, -10, 0);
        var sensitivity = DefDatabase<TraitDef>.GetNamed("PsychicSensitivity");
        pawn.story.traits.allTraits.RemoveAll(trait => trait.def == sensitivity);
        pawn.story.traits.GainTrait(new Trait(sensitivity, 2));
        var value = pawn.GetStatValue(StatDefOf.PsychicSensitivity, cacheStaleAfterTicks: 0);
        context.Check($"psychic sensitivity is over 120%: {value:P0}", value > 1.2f);
        pawn.drafter.Drafted = false;
        return (pawn, knife, transporter);
    }

    private static string KnifeState(Thing knife) =>
        $"{(knife.TryGetQuality(out var quality) ? quality : null)}, {knife.HitPoints}/{knife.MaxHitPoints}";

    // Cast on the item where it is, by a pawn who walked up to the hull: a shuttle's centre is too far inside to reach
    private static async Task AutocastInTransporter(
        ScenarioContext context,
        string transporterDef,
        string psycast
    )
    {
        var (pawn, knife, transporter) = TransporterAutocaster(context, transporterDef, psycast);
        var hitPoints = knife.HitPoints;
        var mend = psycast == "VPE_Mend";
        var focus = pawn.psychicEntropy.CurrentPsyfocus;
        bool Done() => mend ? knife.HitPoints > hitPoints : knife.TryGetQuality(out var quality) && quality == QualityCategory.Normal;
        if (!await context.Until($"{psycast} is cast on the knife in the {transporterDef}", Done, UndraftedAutocastWait, 5))
            return;

        var hull = transporter.parent.OccupiedRect();
        var distance = hull.ClosestCellTo(pawn.Position).DistanceTo(pawn.Position);
        context.Check($"the pawn stood by the hull: {distance:0.#} cells off", distance < 3f);
        context.Check($"only what {psycast} does changed: {KnifeState(knife)}",
            mend ? knife.TryGetQuality(out var kept) && kept == QualityCategory.Poor : knife.HitPoints == hitPoints);
        context.Check("the knife is still loaded", transporter.innerContainer.Contains(knife));
        context.Check($"it cost psyfocus: {focus:P0} to {pawn.psychicEntropy.CurrentPsyfocus:P0}", pawn.psychicEntropy.CurrentPsyfocus < focus - 0.1f);
    }

    private static async Task LeavesKnifeAlone(
        ScenarioContext context,
        Thing knife,
        string why
    )
    {
        var before = KnifeState(knife);
        await context.Step(UndraftedAutocastWait);
        context.Check($"{why}: {before}, now {KnifeState(knife)}", KnifeState(knife) == before);
    }

    private static Task AutocastInTransporterOff(
        ScenarioContext context
    ) => WithSetting("AutocastInTransporters", "false", async () =>
    {
        var (_, knife, _) = TransporterAutocaster(context, "TransportPod", "VPE_Mend");
        await LeavesKnifeAlone(context, knife, "off, nothing is cast");
    });

    // Over the health threshold, and at the best quality this pawn can reach
    private static async Task AutocastInTransporterNothingToDo(
        ScenarioContext context
    )
    {
        var (pawn, knife, _) = TransporterAutocaster(context, "TransportPod", "VPE_Mend");
        var enchanter = Autocaster(context, "VPE_EnchantQuality", -10, 4);
        enchanter.drafter.Drafted = false;
        knife.HitPoints = knife.MaxHitPoints * 9 / 10;
        knife.TryGetComp<CompQuality>().SetQuality(QualityCategory.Masterwork, ArtGenerationContext.Colony);
        var focus = pawn.psychicEntropy.CurrentPsyfocus + enchanter.psychicEntropy.CurrentPsyfocus;
        await LeavesKnifeAlone(context, knife, "a good knife is left alone");
        var now = pawn.psychicEntropy.CurrentPsyfocus + enchanter.psychicEntropy.CurrentPsyfocus;
        context.Check($"no cast was paid for: {focus:0.00} to {now:0.00}", now > focus - 0.1f);
    }

    // Taken out once the pawn is on the way: the cast stops, unpaid
    private static async Task AutocastInTransporterItemTakenOut(
        ScenarioContext context
    )
    {
        var (pawn, knife, transporter) = TransporterAutocaster(context, "TransportPod", "VPE_Mend");
        bool Casting() => pawn.CurJobDef?.defName == "VFEA_GotoTargetAndUseAbility";
        if (!await context.Until("the pawn sets off to mend", Casting, UndraftedAutocastWait, 5))
            return;

        context.Check("the knife is reserved", context.Map.reservationManager.IsReservedByAnyoneOf(knife, Faction.OfPlayer));
        var hitPoints = knife.HitPoints;
        transporter.innerContainer.Remove(knife);
        await context.Step(5);
        context.Check("the cast stopped", !Casting());
        context.Check("the knife isn't reserved any more", !context.Map.reservationManager.IsReservedByAnyoneOf(knife, Faction.OfPlayer));
        context.Check($"nothing was mended or paid for: {pawn.psychicEntropy.CurrentPsyfocus:P0}",
            knife.HitPoints == hitPoints && pawn.psychicEntropy.CurrentPsyfocus > 0.9f);
    }

    private static async Task LevelsAutocast(
        ScenarioContext context
    )
    {
        var pawn = Autocaster(context, "VPE_FiringFocus", 0, 0);
        using var level = new UpperLevel(context);
        await StaysUncast(context, pawn, "VPE_FiringFocus");
        var enemy = context.Spawn("Pirate", 10, 4, PawnMode.Enemy, hold: true);
        level.MoveHere(enemy, context.Cell(10, 4));
        context.Check("the enemy is upstairs", enemy.Map == level.Map);
        await context.Until("it's cast with an enemy upstairs", () => HasBuff(pawn, "VPE_FiringFocus"), AutocastWait);
    }
}
