using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Better Autocast casts a drafted pawn's combat buffs whenever they're missing, so drafting someone only to move them
/// spends psyfocus. Here those buffs wait until the pawn is in a fight: an active threat is near, on any MultiFloors level
/// of the stack, or the pawn is attacking someone. Deathshield isn't held, being an emergency cast, and neither is
/// anything cast by undrafted pawns or by hand.
///
/// Better Autocast is patched by name, so Tweaks needs no reference to it or to Vanilla Expanded Framework.
/// </summary>
[StaticConstructorOnStartup]
public static class CombatOnlyAutocast
{
    /// <summary>How near a threat must be, in cells. Beyond most weapons' range, so the buffs are up before the shooting.</summary>
    public const float ThreatRadius = 40f;

    private const string TargetName = "BetterAutocastVPE.PsycastingHandler:HandleAbility";

    public static readonly bool Active = ModsConfig.IsActive("dev.tobot.vpe.betterautocast");

    private static readonly HashSet<string> CombatBuffs =
    [
        "VPE_AdrenalineRush",
        "VPE_BladeFocus",
        "VPE_ControlledFrenzy",
        "VPE_FireShield",
        "VPE_FiringFocus",
        "VPE_Ghostwalk",
        "VPE_GuidedShot",
        "VPE_IceShield",
        "VPE_Invisibility",
        "VPE_Overshield",
        "VPE_SpeedBoost",
        "VPE_StaticAura",
    ];

    // VEF.Abilities.Ability.def
    private static readonly FieldInfo AbilityDefField;

    static CombatOnlyAutocast()
    {
        if (!Active)
            return;

        const string Lost = "drafted psycasters autocast combat buffs with no enemy near";
        AbilityDefField = AccessTools.Field(AccessTools.TypeByName("VEF.Abilities.Ability"), "def");
        if (AbilityDefField == null)
        {
            Log.Warning($"[Tweaks] Couldn't find VEF.Abilities.Ability.def, so {Lost}.");
            return;
        }

        new Harmony(typeof(CombatOnlyAutocast).Namespace).TryPatch(
            AccessTools.Method(TargetName),
            TargetName,
            Lost,
            prefix: new HarmonyMethod(typeof(CombatOnlyAutocast), nameof(Prefix_HandleAbility))
        );
    }

    // False is Better Autocast's own answer for "not cast", after which it tries the pawn's next psycast
    public static bool Prefix_HandleAbility(Pawn pawn, object ability, ref bool __result)
    {
        if (pawn is not { Drafted: true } || ability == null || !TweaksSettings.CombatOnlyAutocast
            || AbilityDefField.GetValue(ability) is not Def def || !CombatBuffs.Contains(def.defName) || InCombat(pawn))
        {
            return true;
        }

        __result = false;
        return false;
    }

    public static bool InCombat(Pawn pawn) => pawn.Spawned && (IsAttacking(pawn) || ThreatNear(pawn));

    private static bool ThreatNear(Pawn pawn)
    {
        // Levels share coordinates, so a threat upstairs is as near as its cell is
        foreach (var map in MultiFloorsStack.WithLevels(pawn.Map))
        {
            foreach (var target in map.attackTargetsCache.TargetsHostileToColony)
            {
                if (target.Thing.Position.InHorDistOf(pawn.Position, ThreatRadius) && GenHostility.IsActiveThreatToPlayer(target))
                    return true;
            }
        }

        return false;
    }

    // For a target further off than the radius, or one that isn't hostile yet, such as an animal
    private static bool IsAttacking(Pawn pawn)
    {
        if (pawn.CurJob is { } job && (job.def == JobDefOf.AttackStatic || job.def == JobDefOf.AttackMelee) && CanFightBack(job.targetA.Thing))
            return true;

        // Firing at will has no attack job. A psycast's own warmup is a busy stance too, so only weapons count
        return pawn.stances?.curStance is Stance_Busy { verb: { } verb } stance
            && (verb.IsMeleeAttack || verb.EquipmentSource != null)
            && CanFightBack(stance.focusTarg.Thing);
    }

    // Not a wall or console being shot to pieces
    private static bool CanFightBack(Thing target) => target switch
    {
        Pawn pawn => !pawn.Dead && !pawn.Downed && pawn.Faction != Faction.OfPlayer,
        IAttackTarget building => GenHostility.IsActiveThreatToPlayer(building),
        _ => false,
    };
}
