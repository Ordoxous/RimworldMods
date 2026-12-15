using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

// Auto Arm's "temporary colonist" check (JobHelper.IsTemporary) looks at the home and host factions and at borrowed pawns.
// A quest lodger has joined the player's faction, so it passed as permanent, and Auto Arm gave lodgers weapons and tools
// from storage as sidearms. The gear tab locks everything in a lodger's inventory, so the player couldn't take them back,
// and the lodger leaves with them when the quest ends. Counted as temporary, they follow Auto Arm's own "allow temporary
// colonists" setting. Patched by name: Tweaks doesn't reference Auto Arm.
[StaticConstructorOnStartup]
public static class AutoArmQuestLodgers
{
    static AutoArmQuestLodgers()
    {
        if (!AutoArmForced.Active)
        {
            return;
        }

        new Harmony(typeof(AutoArmQuestLodgers).Namespace).TryPatch(
            AccessTools.Method("AutoArm.Jobs.JobHelper:IsTemporary"),
            "Auto Arm's JobHelper.IsTemporary",
            "Auto Arm gives quest lodgers weapons and tools, which their locked inventory then keeps",
            postfix: new HarmonyMethod(typeof(AutoArmQuestLodgers), nameof(Postfix_IsTemporary))
        );
    }

    public static void Postfix_IsTemporary(Pawn pawn, ref bool __result)
    {
        if (!__result && pawn != null && pawn.IsQuestLodger())
        {
            __result = true;
        }
    }
}
