using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.DrugPolicyUi;

public class DrugPolicyUiMod : Mod
{
    public static DrugGroupsSettings Settings;

    public DrugPolicyUiMod(
        ModContentPack content
    ) : base(content)
    {
        Settings = GetSettings<DrugGroupsSettings>();
    }

    public override string SettingsCategory() => "Ordo_DrugPolicyUi_SettingsCategory".Translate();

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);
        listing.Label("Ordo_DrugPolicyUi_SettingsIntro".Translate());
        listing.Gap();
        foreach (var group in DrugGroups.All)
        {
            var members = group.members.Count == 0
                ? "Ordo_DrugPolicyUi_NoMembersLoaded".Translate().ToString()
                : string.Join(", ", group.members.Select(drug => drug.label));
            listing.Label($"<b>{group.LabelCap}</b>: {members}");
        }

        var deleted = Settings.groups.Where(saved => saved.deleted).Select(saved => DefDatabase<DrugGroupDef>.GetNamedSilentFail(saved.id)).Where(def => def != null).ToList();
        if (deleted.Count > 0)
            listing.Label("Ordo_DrugPolicyUi_DeletedGroups".Translate(string.Join(", ", deleted.Select(def => def.label))));
        listing.Gap();
        if (listing.ButtonText("Ordo_DrugPolicyUi_ResetAll".Translate(), widthPct: 0.4f))
        {
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("Ordo_DrugPolicyUi_ResetAllConfirm".Translate(), DrugGroups.ResetAll,
                destructive: true));
        }

        listing.End();
    }
}

// Policies built before groups existed, or loaded from a save, take their groups' settings once the game is up
public class GameComponent_DrugGroups : GameComponent
{
    public GameComponent_DrugGroups(
        Game game
    )
    {
    }

    public override void FinalizeInit() => PolicyGroups.SyncAllPolicies();
}

[StaticConstructorOnStartup]
public static class Patches
{
    public static readonly List<string> Failed = new();

    static Patches()
    {
        var harmony = new Harmony("Ordo.DrugPolicyUi");

        Patch(harmony, AccessTools.Method(typeof(DrugPolicy), nameof(DrugPolicy.ExposeData)), "DrugPolicy.ExposeData",
            "group settings aren't saved", postfix: nameof(ExposeData_Postfix));
        Patch(harmony, AccessTools.Method(typeof(DrugPolicy), nameof(DrugPolicy.CopyFrom)), "DrugPolicy.CopyFrom",
            "a copied policy starts its groups from the members' settings", postfix: nameof(CopyFrom_Postfix));
        Patch(harmony, AccessTools.Method(typeof(DrugPolicyDatabase), nameof(DrugPolicyDatabase.MakeNewDrugPolicy)),
            "DrugPolicyDatabase.MakeNewDrugPolicy", "a new policy's members may disagree with their group until it's edited",
            postfix: nameof(NewPolicy_Postfix));
        Patch(harmony, AccessTools.Method(typeof(DrugPolicyDatabase), "NewDrugPolicyFromDef"), "DrugPolicyDatabase.NewDrugPolicyFromDef",
            "a starting policy's members may disagree with their group until it's edited", postfix: nameof(NewPolicy_Postfix));

        Patch(harmony, AccessTools.Method(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.AllowedToTakeScheduledNow)),
            "Pawn_DrugPolicyTracker.AllowedToTakeScheduledNow", "group members don't share a cooldown or a tolerance limit",
            typeof(Scheduling), nameof(Scheduling.AllowedToTakeScheduledNow_Postfix));
        Patch(harmony, AccessTools.Method(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.ShouldTryToTakeScheduledNow)),
            "Pawn_DrugPolicyTracker.ShouldTryToTakeScheduledNow", "group members are timed through the day each on its own",
            typeof(Scheduling), nameof(Scheduling.ShouldTryToTakeScheduledNow_Postfix));
        Patch(harmony, AccessTools.Method(typeof(JobGiver_TakeDrugsForDrugPolicy), "TryGiveJob"), "JobGiver_TakeDrugsForDrugPolicy.TryGiveJob",
            "pawns take group members in the policy's order, not the group's", typeof(Scheduling),
            nameof(Scheduling.TakeDrugsForDrugPolicy_Postfix));
        Patch(harmony, AccessTools.Method(typeof(JoyGiver_Ingest), "CanIngestForJoy"), "JoyGiver_Ingest.CanIngestForJoy",
            "the tolerance limit doesn't apply to recreation", typeof(Scheduling), nameof(Scheduling.CanIngestForJoy_Postfix));

        const string noCarry = "group carry counts don't work";
        Patch(harmony, AccessTools.Method(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.AllowedToTakeToInventory)),
            "Pawn_DrugPolicyTracker.AllowedToTakeToInventory", noCarry, typeof(GroupCarry),
            nameof(GroupCarry.AllowedToTakeToInventory_Postfix));
        Patch(harmony, AccessTools.Method(typeof(DrugAIUtility), nameof(DrugAIUtility.IngestAndTakeToInventoryJob)),
            "DrugAIUtility.IngestAndTakeToInventoryJob", noCarry, typeof(GroupCarry), nameof(GroupCarry.IngestAndTakeToInventoryJob_Postfix));
        Patch(harmony, AccessTools.Method(typeof(JobGiver_MoveDrugsToInventory), nameof(JobGiver_MoveDrugsToInventory.GetPriority)),
            "JobGiver_MoveDrugsToInventory.GetPriority", noCarry, typeof(GroupCarry), nameof(GroupCarry.MoveDrugsToInventoryPriority_Postfix));
        Patch(harmony, AccessTools.Method(typeof(JobGiver_MoveDrugsToInventory), "TryGiveJob"), "JobGiver_MoveDrugsToInventory.TryGiveJob",
            noCarry, typeof(GroupCarry), nameof(GroupCarry.MoveDrugsToInventory_Postfix));

        Patch(harmony, AccessTools.Method(typeof(Dialog_ManageDrugPolicies), "DoContentsRect"), "Dialog_ManageDrugPolicies.DoContentsRect",
            "the drug policy window shows no groups", typeof(PolicyWindow), nameof(PolicyWindow.DoContentsRect_Prefix), prefix: true);
        Patch(harmony, AccessTools.Method(typeof(PawnColumnWorker_DrugPolicy), nameof(PawnColumnWorker_DrugPolicy.DoCell)),
            "PawnColumnWorker_DrugPolicy.DoCell", "the Assign tab doesn't show when groups are next due", typeof(CooldownReadout),
            nameof(CooldownReadout.DoCell_Postfix));
    }

    private static void Patch(
        Harmony harmony,
        System.Reflection.MethodBase original,
        string target,
        string lost,
        System.Type type,
        string method,
        bool prefix = false
    )
    {
        var patch = new HarmonyMethod(type, method);
        if (!harmony.TryPatch(original, target, lost, prefix: prefix ? patch : null, postfix: prefix ? null : patch))
            Failed.Add(target);
    }

    private static void Patch(
        Harmony harmony,
        System.Reflection.MethodBase original,
        string target,
        string lost,
        string postfix
    ) => Patch(harmony, original, target, lost, typeof(Patches), postfix);

    public static void ExposeData_Postfix(
        DrugPolicy __instance
    ) => PolicyGroups.Expose(__instance);

    public static void CopyFrom_Postfix(
        DrugPolicy __instance,
        Policy other
    )
    {
        if (other is DrugPolicy policy)
            PolicyGroups.CopyFrom(__instance, policy);
    }

    public static void NewPolicy_Postfix(
        DrugPolicy __result
    ) => PolicyGroups.Sync(__result);
}
