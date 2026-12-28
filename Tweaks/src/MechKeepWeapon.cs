using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Colony mechs keep hold of their weapon when damage leaves them without Manipulation, so a weapon given to one with Mecha
/// Weapon Changer isn't lost. Vanilla's <c>Pawn_HealthTracker.CheckForStateChange</c> takes the weapon of any standing pawn
/// without Manipulation. It destroys a mech's, which repair replaces; with Mecha Weapon Changer it's dropped instead, and Non
/// Uno Pinata doesn't cover this case. Nothing in vanilla stops a pawn without Manipulation firing a weapon, since it never has
/// one, so the weapon's verbs are unavailable until the mech is repaired.
///
/// Some mechs' bodies have no Manipulation at all. They keep a weapon they were given too, and can use it as before.
/// </summary>
[StaticConstructorOnStartup]
public static class MechKeepWeapon
{
    public static readonly bool Active = ModsConfig.IsActive("drilledhead.MechaWeaponChanger");

    static MechKeepWeapon()
    {
        if (!Active)
            return;

        var harmony = new Harmony(typeof(MechKeepWeapon).Namespace);
        const string lost = "colony mechs still drop their weapon when they lose Manipulation";
        if (!harmony.TryPatch(
                AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.CheckForStateChange)),
                "Pawn_HealthTracker.CheckForStateChange", lost,
                transpiler: new HarmonyMethod(typeof(MechKeepWeapon), nameof(Transpiler_CheckForStateChange))
            ))
            return;

        const string fires = "colony mechs without Manipulation can still use the weapon they kept";
        harmony.TryPatch(
            AccessTools.Method(typeof(Verb), nameof(Verb.Available)), "Verb.Available", fires,
            postfix: new HarmonyMethod(Postfix_Available)
        );
        // The one override that doesn't call the base method
        harmony.TryPatch(
            AccessTools.Method(typeof(Verb_Spray), nameof(Verb_Spray.Available)), "Verb_Spray.Available", fires,
            postfix: new HarmonyMethod(Postfix_Available)
        );
    }

    // The first read of the pawn's equipment after the Manipulation check is the null check around taking the weapon
    public static IEnumerable<CodeInstruction> Transpiler_CheckForStateChange(IEnumerable<CodeInstruction> instructions)
    {
        var manipulation = AccessTools.Field(typeof(PawnCapacityDefOf), nameof(PawnCapacityDefOf.Manipulation));
        var equipment = AccessTools.Field(typeof(Pawn), nameof(Pawn.equipment));
        var checksManipulation = false;
        var replaced = false;
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(manipulation))
            {
                checksManipulation = true;
            }
            else if (checksManipulation && !replaced && instruction.LoadsField(equipment))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MechKeepWeapon), nameof(EquipmentToTake));
                replaced = true;
            }

            yield return instruction;
        }

        if (!replaced)
            Log.Warning("[Tweaks] Pawn_HealthTracker.CheckForStateChange no longer takes weapons as expected, so colony mechs still drop theirs when they lose Manipulation.");
    }

    // Null means there's nothing to take
    public static Pawn_EquipmentTracker EquipmentToTake(Pawn pawn) => Keeps(pawn) ? null : pawn.equipment;

    public static void Postfix_Available(Verb __instance, ref bool __result)
    {
        if (__result && __instance.caster is Pawn { equipment.Primary: { } weapon } pawn && Keeps(pawn) && __instance.EquipmentSource == weapon
            && !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
            && PawnCapacityDefOf.Manipulation.Worker.CanHaveCapacity(pawn.RaceProps.body))
            __result = false;
    }

    private static bool Keeps(Pawn pawn) =>
        pawn.RaceProps.IsMechanoid && pawn.Faction == Faction.OfPlayer && TweaksSettings.MechsKeepWeaponWithoutManipulation;
}
