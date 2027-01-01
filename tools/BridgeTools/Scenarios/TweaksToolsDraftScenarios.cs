using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Drafted with a tool in hand (ToolsSwitchForWork): it goes back for a weapon at the draft
public static partial class TweaksScenarios
{
    // A miner digging with the pickaxe
    private static async Task<ThingWithComps> DigWithPickaxe(ScenarioContext context, Pawn miner)
    {
        var pickaxe = GiveTool(miner, "DA_MeleeWeapon_Pickaxe");
        Rock(context, 2, 0);
        await context.Until($"the miner digs with the pickaxe: {Stage.Describe(miner)}, holding {Held(miner)}",
            () => miner.CurJobDef == JobDefOf.Mine && !IsWalking(miner) && miner.equipment.Primary == pickaxe, 2000, 1);
        return pickaxe;
    }

    // Drafted mid-dig, the gun is out at once, before any tick has passed, and still out 250 ticks on, past Simple Sidearms'
    // own look every 100. A pawn it counts as melee would take the pickaxe as their melee weapon.
    private static async Task ToolsDraftTakesWeapon(ScenarioContext context, bool melee)
    {
        var (miner, gun) = MeleePawnWithGun(context, WorkTypeDefOf.Mining);
        if (!melee)
        {
            SetShooter(miner);
        }

        await DigWithPickaxe(context, miner);
        miner.drafter.Drafted = true;
        context.Check($"drafted, the gun is out at once: holding {Held(miner)}; memory: {MemoryState(miner)}", miner.equipment.Primary == gun);
        var without = 0;
        for (var i = 0; i < 25; i++)
        {
            await context.Step(10);
            without += miner.equipment.Primary == gun ? 0 : 1;
        }

        context.Check($"and stays out: holding {Held(miner)}, something else {without} times of 25", without == 0);
        miner.drafter.Drafted = false;
    }

    private static void SetShooter(Pawn pawn)
    {
        pawn.skills.GetSkill(SkillDefOf.Shooting).passion = Passion.Major;
        pawn.skills.GetSkill(SkillDefOf.Melee).passion = Passion.None;
    }

    // Simple Sidearms alone: nothing happens at the draft
    private static Task ToolsDraftSwitchOff(ScenarioContext context) => WithSetting("ToolsSwitchForWork", "false", async () =>
    {
        var (miner, _) = MeleePawnWithGun(context, WorkTypeDefOf.Mining);
        SetShooter(miner);
        var pickaxe = await DigWithPickaxe(context, miner);
        miner.drafter.Drafted = true;
        context.Check($"with the setting off, the pickaxe is still in hand: holding {Held(miner)}", miner.equipment.Primary == pickaxe);
        miner.drafter.Drafted = false;
    });

    // No weapon but the pickaxe, and some wood: the pickaxe stays
    private static async Task ToolsDraftOnlyToolKept(ScenarioContext context)
    {
        var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
        miner.equipment.DestroyAllEquipment();
        miner.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(ThingDefOf.WoodLog));
        var pickaxe = await DigWithPickaxe(context, miner);
        miner.drafter.Drafted = true;
        await context.Step(150);
        context.Check($"with no weapon, the pickaxe stays: holding {Held(miner)}", miner.equipment.Primary == pickaxe);
        miner.drafter.Drafted = false;
    }

    // The player's own choice of the pickaxe as the weapon stands
    private static async Task ToolsDraftChosenToolKept(ScenarioContext context)
    {
        var (miner, _) = MeleePawnWithGun(context, WorkTypeDefOf.Mining);
        SetShooter(miner);
        var pickaxe = await DigWithPickaxe(context, miner);
        var memory = SidearmMemory(miner);
        var kind = AccessTools.Method(AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.Extensions"), "toThingDefStuffDefPair").Invoke(null, new object[] { pickaxe });
        AccessTools.Method(memory.GetType(), "SetWeaponAsForced").Invoke(memory, new[] { kind, false });
        miner.drafter.Drafted = true;
        await context.Step(150);
        context.Check($"forced as their weapon, the pickaxe stays: holding {Held(miner)}", miner.equipment.Primary == pickaxe);
        miner.drafter.Drafted = false;
    }
}
