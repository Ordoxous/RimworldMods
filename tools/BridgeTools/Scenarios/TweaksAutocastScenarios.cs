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
