using System;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Auto Arm and colonists with a tool in hand (AutoArmToolHolders)
public static partial class TweaksScenarios
{
    // Hands holding a drill, and nothing else carried but what's given. A shooter, so Auto Arm wants a gun for them.
    private static Pawn DrillHolder(ScenarioContext context, string alsoCarried = null)
    {
        var pawn = context.ArmedWorker(0, 0, WorkTypeDefOf.Hauling);
        pawn.equipment.DestroyAllEquipment();
        pawn.inventory.DestroyAll();
        pawn.skills.GetSkill(SkillDefOf.Shooting).Level = 6;
        pawn.skills.GetSkill(SkillDefOf.Melee).Level = 0;
        pawn.equipment.AddEquipment(MakeWeapon("AdvancedTool_Drill"));
        if (alsoCarried != null)
        {
            GiveTool(pawn, alsoCarried);
        }

        return pawn;
    }

    private static string Carrying(Pawn pawn) => $"holding {Held(pawn)}, carrying [{string.Join(", ", pawn.inventory.innerContainer.Select(thing => thing.def.defName))}]";

    // Only a drill, or a drill and wood: they go and get the rifle through Auto Arm, past a tool that lies nearer, and keep the drill
    private static Task AutoArmArmsToolHolder(ScenarioContext context, string alsoCarried) =>
        WithSidearmSlots(5, 5, async () =>
        {
            Stage.Stockpile(context.Map, context.Cell(6, 0));
            var pickaxe = PlaceTool(context, "DA_MeleeWeapon_Pickaxe", 5, 0);
            var rifle = PlaceTool(context, "Gun_BoltActionRifle", 6, 0);
            var pawn = DrillHolder(context, alsoCarried);
            var drill = pawn.equipment.Primary;
            await context.Until($"they pick up the rifle: {Stage.Describe(pawn)}, {Carrying(pawn)}", () => Carries(pawn, rifle), 3000);
            context.Check($"and keep the drill: {Carrying(pawn)}", Carries(pawn, drill));
            context.Check($"the pickaxe is left: {Carrying(pawn)}", !Carries(pawn, pickaxe));
        });

    // With a weapon to go back to, Auto Arm still leaves someone holding a tool alone
    private static Task AutoArmLeavesArmedToolHolder(ScenarioContext context)
    {
        var skip = AccessTools.Method("AutoArm.Jobs.JobGiver_PickUpBetterWeapon:ShouldSkipEvaluation");
        bool Skips(Pawn pawn) => (bool)skip.Invoke(null, new object[] { pawn, Find.TickManager.TicksGame });
        var pawn = DrillHolder(context, "MeleeWeapon_Mace");
        context.Check($"skipped with a mace beside the drill: {Carrying(pawn)}", Skips(pawn));
        pawn.inventory.DestroyAll();
        context.Check($"not skipped with the drill alone: {Carrying(pawn)}", !Skips(pawn));
        var memory = SidearmMemory(pawn);
        AccessTools.Method(memory.GetType(), "InformOfAddedPrimary").Invoke(memory, new object[] { pawn.equipment.Primary });
        context.Check("skipped with the drill as their chosen weapon", Skips(pawn));
        return Task.CompletedTask;
    }
}
