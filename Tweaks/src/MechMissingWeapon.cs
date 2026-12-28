using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Mechs without a weapon get one again when they're repaired or resurrected, with Mecha Weapon Changer. Its prefix on
/// <see cref="MechRepairUtility.IsMissingWeapon"/> is meant to count any weapon as good enough, so a mech keeps the one it was
/// given. But it asks for the mech as <c>__instance</c>, which Harmony leaves null for a static method, so it answers "not
/// missing" for every mech and skips vanilla's check. This postfix still runs then, and corrects the answer for mechs that hold
/// nothing.
/// </summary>
[StaticConstructorOnStartup]
public static class MechMissingWeapon
{
    public static readonly bool Active = ModsConfig.IsActive("drilledhead.MechaWeaponChanger");

    static MechMissingWeapon()
    {
        if (!Active)
            return;

        new Harmony(typeof(MechMissingWeapon).Namespace).TryPatch(
            AccessTools.Method(typeof(MechRepairUtility), nameof(MechRepairUtility.IsMissingWeapon)),
            "MechRepairUtility.IsMissingWeapon",
            "with Mecha Weapon Changer, unarmed mechs still get no weapon when repaired or resurrected",
            postfix: new HarmonyMethod(Postfix_IsMissingWeapon)
        );
    }

    // Any weapon will do, as the mod intends. Kinds without weapon tags never had one.
    public static void Postfix_IsMissingWeapon(Pawn mech, ref bool __result)
    {
        if (!__result && mech?.equipment is { Primary: null } && !mech.kindDef.weaponTags.NullOrEmpty() && TweaksSettings.MechsRegainWeapons)
            __result = true;
    }
}
