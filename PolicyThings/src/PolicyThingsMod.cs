using System.IO;
using System.Linq;
using Ordo.DrugPolicyUi;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

public class PolicyThingsMod : Mod
{
    public const string HarmonyId = "Ordo.PolicyThings";

    // Only the drug groups are kept outside saves. Loading policies are part of a save, as apparel policies are.
    public static DrugGroupsSettings Settings;

    public PolicyThingsMod(
        ModContentPack content
    ) : base(content)
    {
        var first = !File.Exists(LoadedModManager.GetSettingsFilename(content.FolderName, nameof(PolicyThingsMod)));
        Settings = GetSettings<DrugGroupsSettings>();
        if (first)
            ImportDrugGroups(Settings);
    }

    // Grouped Drug Policies (Ordo.DrugPolicyUi) became part of this mod: its groups come along at the first start, and its
    // settings file stays as it is
    public static bool ImportDrugGroups(
        DrugGroupsSettings into
    )
    {
        if (!File.Exists(LoadedModManager.GetSettingsFilename("DrugPolicyUi", "DrugPolicyUiMod")))
            return false;
        var old = LoadedModManager.ReadModSettings<DrugGroupsSettings>("DrugPolicyUi", "DrugPolicyUiMod");
        into.groups = old.groups;
        into.nextCustomId = old.nextCustomId;
        into.Write();
        Log.Message($"[PolicyThings] Brought {into.groups.Count} changed drug groups over from Grouped Drug Policies.");
        return true;
    }

    public override string SettingsCategory() => "Ordo_PolicyThings_SettingsCategory".Translate();

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);
        listing.Label("Ordo_PolicyThings_LoadingHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
        listing.Label("Ordo_PolicyThings_LoadingIntro".Translate());
        listing.Gap();
        listing.Label("Ordo_PolicyThings_ApparelHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
        listing.Label("Ordo_PolicyThings_ApparelIntro".Translate());
        listing.Gap();
        listing.Label("Ordo_PolicyThings_DrugsHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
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
