using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// GearForPsycastersAndMechanitors: psycaster gear only for psycasters, mechanitor gear only for mechanitors. A plain
// colonist, a mechanitor and (with Royalty) a psycaster are asked through EquipmentUtility.CanEquip, which ordered wear
// and equip go through, and JobGiver_OptimizeApparel.ApparelScoreRaw, which outfit policies go through. Ordinary gear,
// and gear that only lowers psychic sensitivity, stays open to everyone.
public static partial class TweaksScenarios
{
    private const string RoyaltyId = "Ludeon.RimWorld.Royalty";

    private const string GearKey = "GearForPsycastersAndMechanitors";

    private static Task GearForPsycastersAndMechanitorsScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(GearKey, on ? "true" : "false", () =>
        {
            var plain = context.Colonist(0, 0);
            var mechanitor = context.Mechanitor(2, 0);

            // Mechanitor gear: one flagged mechanitorApparel, and the mechlord suit, which only raises bandwidth
            CheckGear(context, on, "Apparel_ArmorHelmetMechlordHelmet", plain, allowed: false);
            CheckGear(context, on, "Apparel_MechlordSuit", plain, allowed: false);
            CheckGear(context, on, "Apparel_PackControl", plain, allowed: false);
            CheckGear(context, on, "Apparel_MechlordSuit", mechanitor, allowed: true);
            CheckGear(context, on, "Apparel_PackControl", mechanitor, allowed: true);

            // Ordinary gear
            CheckGear(context, on, "Apparel_FlakVest", plain, allowed: true);
            CheckGear(context, on, "Gun_Revolver", plain, allowed: true);

            if (ModsConfig.IsActive(RoyaltyId))
            {
                var psycaster = context.Colonist(4, 0);
                psycaster.ChangePsylinkLevel(1, sendLetter: false);
                context.Check($"the psycaster has a psylink ({psycaster.HasPsylink})", psycaster.HasPsylink);

                CheckGear(context, on, "Apparel_PsyfocusVest", plain, allowed: false);
                CheckGear(context, on, "Apparel_EltexSkullcap", plain, allowed: false);
                CheckGear(context, on, "MeleeWeapon_PsyfocusStaff", plain, allowed: false);
                CheckGear(context, on, "Apparel_PsyfocusVest", mechanitor, allowed: false);
                CheckGear(context, on, "Apparel_PsyfocusVest", psycaster, allowed: true);
                CheckGear(context, on, "MeleeWeapon_PsyfocusStaff", psycaster, allowed: true);
                CheckGear(context, on, "Apparel_MechlordSuit", psycaster, allowed: false);
                // Only lowers psychic sensitivity, which helps anyone
                CheckGear(context, on, "Apparel_PsychicFoilHelmet", plain, allowed: true);
            }

            if (on)
            {
                var notifyStarting = AccessTools.Method(typeof(JobDriver_UseOutfitStand), nameof(JobDriver_UseOutfitStand.Notify_Starting));
                var transpiled = Harmony.GetPatchInfo(notifyStarting)?.Transpilers.Any(p => p.owner == "Ordo.Tweaks") == true;
                context.Check($"outfit stand swaps check the gear too (transpiled: {transpiled})", transpiled);

                // Every restricted def, in the log, to look over for gear from other mods
                var describe = AccessTools.Method("Ordo.Tweaks.PsycasterMechanitorGear:Describe");
                Log.Message("[Tweaks gear] " + describe?.Invoke(null, null));
            }

            return Task.CompletedTask;
        });

    // With the setting off, everything is allowed; the vanilla outfit score of flagged mechanitor apparel isn't checked
    private static void CheckGear(
        ScenarioContext context,
        bool on,
        string defName,
        Pawn pawn,
        bool allowed
    )
    {
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        if (def == null)
        {
            context.Fail($"{defName} is missing");
            return;
        }

        var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        var expected = allowed || !on;
        var canEquip = EquipmentUtility.CanEquip(thing, pawn, out var reason);
        var who = pawn.HasPsylink ? "psycaster" : MechanitorUtility.IsMechanitor(pawn) ? "mechanitor" : "plain colonist";
        context.Check($"{who} {(expected ? "can" : "can't")} equip {defName} (CanEquip {canEquip}, reason \"{reason}\")",
            canEquip == expected && (expected || !reason.NullOrEmpty()));

        if (thing is Apparel apparel && (on || !def.apparel.mechanitorApparel))
        {
            var score = JobGiver_OptimizeApparel.ApparelScoreRaw(pawn, apparel);
            context.Check($"{who}'s outfit score for {defName} is {(expected ? "positive" : "-10")} ({score:F2})",
                expected ? score > 0f : score <= -10f);
        }

        thing.Destroy();
    }
}
