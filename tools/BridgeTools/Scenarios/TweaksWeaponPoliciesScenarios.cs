using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;
using Ordo.Tweaks;

namespace Ordo.BridgeTools.Scenarios;

// SplitWeaponPolicies: Auto Arm's weapons move from apparel policies to weapon policies. Auto Arm's own check
// (Scoring.OutfitDisallows, which its scoring and enforcement use) is called directly, with an apparel policy and a weapon
// policy that disagree on the revolver and the knife.
public static partial class TweaksScenarios
{
    private const string AutoArmId = "Snues.AutoArm";
    private const string WeaponPoliciesKey = "SplitWeaponPolicies";

    private static bool OutfitDisallows(Pawn pawn, ThingWithComps weapon) =>
        (bool)AccessTools.Method("AutoArm.Scoring:OutfitDisallows").Invoke(null, new object[] { pawn, weapon });

    private static Task WeaponPoliciesScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(WeaponPoliciesKey, on ? "true" : "false", () =>
        {
            var pawn = context.Colonist(0, 0);
            var revolver = MakeWeapon("Gun_Revolver");
            var knife = MakeWeapon("MeleeWeapon_Knife");
            var database = GameComponent_WeaponPolicies.Instance;
            context.Check("the game has the weapon policy component", database != null);
            if (database == null)
                return Task.CompletedTask;

            // The apparel policy allows the revolver and not the knife; the weapon policy the other way round
            var apparel = Current.Game.outfitDatabase.MakeNewOutfit();
            apparel.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
            apparel.filter.SetAllow(knife.def, false);
            var weapons = database.MakeNewPolicy();
            weapons.filter.SetAllow(revolver.def, false);
            pawn.outfits.CurrentApparelPolicy = apparel;
            WeaponPolicies.Set(pawn.outfits, weapons);
            try
            {
                var read = WeaponPolicies.ForWeapons(pawn.outfits);
                context.Check($"Auto Arm reads the {(on ? "weapon" : "apparel")} policy ({read?.label})", read == (on ? weapons : apparel));
                context.Check($"the revolver is {(on ? "disallowed" : "allowed")} by Auto Arm", OutfitDisallows(pawn, revolver) == on);
                context.Check($"the knife is {(on ? "allowed" : "disallowed")} by Auto Arm", OutfitDisallows(pawn, knife) == !on);

                var outfitDisallows = AccessTools.Method("AutoArm.Scoring:OutfitDisallows");
                var transpiled = Harmony.GetPatchInfo(outfitDisallows)?.Transpilers.Any(p => p.owner == "Ordo.Tweaks") == true;
                context.Check($"Auto Arm's check is transpiled ({transpiled})", transpiled);
                var collects = AccessTools.GetDeclaredMethods(AccessTools.TypeByName("AutoArm.Jobs.JobGiver_PickUpBetterWeapon"))
                    .Count(m => Harmony.GetPatchInfo(m)?.Transpilers.Any(p => p.owner == "Ordo.Tweaks") == true);
                context.Check($"Auto Arm's pickup job reads it too ({collects} methods transpiled)", collects > 0);
                var cell = AccessTools.Method("AutoArm.Patches.PawnColumnWorker_Outfit_DoCell_Patch:Prefix");
                var cellTranspiled = Harmony.GetPatchInfo(cell)?.Transpilers.Any(p => p.owner == "Ordo.Tweaks") == true;
                context.Check("Auto Arm's apparel cell still shows the apparel policy (not transpiled)", !cellTranspiled);

                var column = DefDatabase<PawnColumnDef>.GetNamedSilentFail("Ordo_WeaponPolicy");
                context.Check($"the weapon policy column is {(on ? "shown" : "hidden")}", column != null && column.Worker.VisibleCurrently == on);
                var columns = PawnTableDefOf.Assign.columns;
                var outfitAt = columns.FindIndex(c => c.defName == "Outfit");
                context.Check($"the Assign tab has it after the apparel policy ({string.Join(", ", columns.Select(c => c?.defName ?? "null"))})",outfitAt >= 0 && outfitAt + 2 < columns.Count && columns[outfitAt + 2] == column);

                if (on)
                {
                    var refused = database.TryDelete(weapons);
                    context.Check($"a weapon policy in use can't be deleted ({refused.Reason})", !refused.Accepted);
                    WeaponPoliciesSaveRoundTrip(context, pawn, weapons);
                }
            }
            finally
            {
                pawn.outfits.CurrentApparelPolicy = Current.Game.outfitDatabase.DefaultOutfit();
                WeaponPolicies.Set(pawn.outfits, null);
                context.Check("the weapon policy is deleted once unused", database.TryDelete(weapons).Accepted);
                Current.Game.outfitDatabase.TryDelete(apparel);
            }

            return Task.CompletedTask;
        });

    // A pawn's weapon policy is saved in its outfit tracker, as a reference to the policy
    private static void WeaponPoliciesSaveRoundTrip(
        ScenarioContext context,
        Pawn pawn,
        WeaponPolicy policy
    )
    {
        var tracker = new Pawn_OutfitTracker(pawn);
        WeaponPolicies.Set(tracker, policy);
        var path = Path.Combine(Path.GetTempPath(), "ordo_weaponpolicies_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref policy, "policy");
            Scribe_Deep.Look(ref tracker, "outfits", pawn);
            Scribe.saver.FinalizeSaving();

            WeaponPolicy loadedPolicy = null;
            Pawn_OutfitTracker loadedTracker = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loadedPolicy, "policy");
            Scribe_Deep.Look(ref loadedTracker, "outfits", pawn);
            Scribe.loader.FinalizeLoading();

            context.Check($"the policy loads with its filter ({loadedPolicy?.label})",
                loadedPolicy != null && loadedPolicy.label == policy.label && !loadedPolicy.filter.Allows(ThingDef.Named("Gun_Revolver")));
            context.Check("the loaded tracker refers to the loaded policy",
                loadedTracker != null && loadedPolicy != null && WeaponPolicies.Get(loadedTracker) == loadedPolicy);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Copying from the apparel policies, done once per game: each gets a weapon policy of its name and weapons, and each pawn
    // the copy of its apparel policy. Run on a fresh component, so the game's own policies are left alone.
    private static Task WeaponPoliciesCopyScenario(
        ScenarioContext context
    )
    {
        var pawn = context.Colonist(0, 0);
        var apparel = Current.Game.outfitDatabase.MakeNewOutfit();
        apparel.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
        apparel.filter.SetAllow(ThingDef.Named("MeleeWeapon_Knife"), false);
        apparel.filter.AllowedQualityLevels = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
        pawn.outfits.CurrentApparelPolicy = apparel;
        // Copying assigns every pawn, so each one's policy is put back afterwards
        var before = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Where(p => p.outfits != null)
            .ToDictionary(p => p, p => WeaponPolicies.Get(p.outfits));
        try
        {
            var fresh = new GameComponent_WeaponPolicies(Current.Game);
            AccessTools.Method(typeof(GameComponent_WeaponPolicies), "CopyFromApparelPolicies").Invoke(fresh, null);
            context.Check($"one weapon policy per apparel policy ({fresh.AllPolicies.Count}/{Current.Game.outfitDatabase.AllOutfits.Count})",
                fresh.AllPolicies.Count == Current.Game.outfitDatabase.AllOutfits.Count);
            var copy = fresh.AllPolicies.FirstOrDefault(p => p.label == apparel.label);
            context.Check($"the copy has the apparel policy's name ({copy?.label})", copy != null);
            if (copy == null)
                return Task.CompletedTask;

            context.Check("its ids are apart from apparel policies'", fresh.AllPolicies.All(p => p.id >= GameComponent_WeaponPolicies.FirstId));
            context.Check("it allows the revolver and not the knife",
                copy.filter.Allows(ThingDef.Named("Gun_Revolver")) && !copy.filter.Allows(ThingDef.Named("MeleeWeapon_Knife")));
            context.Check("it allows no apparel", !copy.filter.Allows(ThingDef.Named("Apparel_Parka")));
            context.Check($"it has the quality range ({copy.filter.AllowedQualityLevels})",
                copy.filter.AllowedQualityLevels == apparel.filter.AllowedQualityLevels);
            context.Check("the pawn gets the copy of its apparel policy", WeaponPolicies.Get(pawn.outfits) == copy);
        }
        finally
        {
            foreach (var (other, policy) in before)
                WeaponPolicies.Set(other.outfits, policy);
            pawn.outfits.CurrentApparelPolicy = Current.Game.outfitDatabase.DefaultOutfit();
            Current.Game.outfitDatabase.TryDelete(apparel);
        }

        return Task.CompletedTask;
    }
}
