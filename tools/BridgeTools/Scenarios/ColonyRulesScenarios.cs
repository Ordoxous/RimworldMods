using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.AllowedThings;
using Ordo.BillThings;
using Ordo.ColonyRules;
using Ordo.OutfitPlanner;
using Ordo.PolicyThings;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// What belongs to the mod as a whole. Each part's scenarios are in files of their own, with a suite for the part: filters,
// policies, crafting (the bills) or outfits.
public static class ColonyRulesScenarios
{
    public static readonly List<Scenario> All = new()
    {
        // The parts' old names are in their namespaces, so an error in one names it
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, ColonyRulesMod.HarmonyId, "AllowedThings", "PolicyThings", "DrugPolicyUi",
            "BillThings", "BillPolicies", "OutfitPlanner", "NiceBillTab")),
        new("setup_one_settings_entry", "setup", OneSettingsEntry),
        new("setup_parts", "setup", PartsOn),
        new("setup_old_settings_copied", "setup", OldSettingsCopied),
    };

    public static List<Scenario> Everything() => All
        .Concat(ColonyRulesFiltersScenarios.All).Concat(ColonyRulesFiltersDefaultsScenarios.All)
        .Concat(ColonyRulesPoliciesDrugScenarios.All).Concat(ColonyRulesPoliciesLoadingScenarios.All)
        .Concat(ColonyRulesPoliciesApparelScenarios.All).Concat(ColonyRulesPoliciesDefaultsScenarios.All)
        .Concat(ColonyRulesBillsPolicyScenarios.All).Concat(ColonyRulesBillsTabScenarios.All)
        .Concat(ColonyRulesBillsGroupScenarios.All).Concat(ColonyRulesBillsDefaultsScenarios.All)
        .Concat(ColonyRulesOutfitsScenarios.All).ToList();

    private static Task OneSettingsEntry(
        ScenarioContext context
    )
    {
        var mods = LoadedModManager.ModHandles.Where(mod => mod.GetType().Assembly == typeof(ColonyRulesMod).Assembly).ToList();
        var named = mods.Where(mod => !mod.SettingsCategory().NullOrEmpty()).ToList();
        context.Check($"every part's Mod class was made: {string.Join(", ", mods.Select(mod => mod.GetType().Name))}",
            new[] { typeof(ColonyRulesMod), typeof(AllowedThingsMod), typeof(PolicyThingsMod), typeof(BillThingsMod), typeof(OutfitPlannerMod) }.All(type => mods.Any(mod => mod.GetType() == type)));
        context.Check($"the mod options list one of them: {string.Join(", ", named.Select(mod => mod.SettingsCategory()))}", named.Count == 1 && named[0] is ColonyRulesMod);
        return Task.CompletedTask;
    }

    // With a part off in the profile's settings its patches must be missing, so this holds either way
    private static Task PartsOn(
        ScenarioContext context
    )
    {
        Check("filters", Parts.Filters, AccessTools.Method(typeof(ThingFilterUI), nameof(ThingFilterUI.DoThingFilterConfigWindow)), typeof(Ordo.AllowedThings.Patches));
        Check("policies", Parts.Policies, AccessTools.Method(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.TryGiveJob)), typeof(ApparelPatches));
        Check("bills", Parts.Bills, AccessTools.Method(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents)), typeof(Ordo.BillPolicies.PolicyPatches));
        Check("outfits", Parts.Outfits, AccessTools.Method(typeof(ITab_Bills), "FillTab"), typeof(OutfitPlannerStartup));
        Button("Ordo_StorageOverview", Parts.Filters);
        Button("Ordo_OutfitPlanner", Parts.Outfits);
        // Saving goes on with the parts off, or what they have in the save would be lost
        Check("saving the filters' own toggles", true, AccessTools.Method(typeof(ThingFilter), nameof(ThingFilter.ExposeData)), typeof(OwnToggles));
        Check("saving apparel exceptions", true, AccessTools.Method(typeof(ApparelPolicy), nameof(ApparelPolicy.ExposeData)), typeof(SavePatches));
        Check("saving which preset a storage follows", true, AccessTools.Method(typeof(StorageSettings), nameof(StorageSettings.ExposeData)), typeof(Following));
        Check("copying a bill's crafting policy", true, AccessTools.Method(typeof(BillStack), nameof(BillStack.AddBill)), typeof(Ordo.BillPolicies.PolicyPatches));
        return Task.CompletedTask;

        void Check(
            string part,
            bool on,
            System.Reflection.MethodBase target,
            Type from
        )
        {
            var info = Harmony.GetPatchInfo(target);
            var patched = info != null && info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers)
                .Any(patch => patch.owner == ColonyRulesMod.HarmonyId && patch.PatchMethod.DeclaringType == from);
            context.Check($"{part} {(on ? "on" : "off")}: {target.DeclaringType?.Name}.{target.Name} patched {patched}", patched == on);
        }

        void Button(
            string name,
            bool on
        ) => context.Check($"{name} shown: {on}", DefDatabase<MainButtonDef>.GetNamed(name).buttonVisible == on);
    }

    // Under names no mod has, so the profile's own settings are left alone
    private static Task OldSettingsCopied(
        ScenarioContext context
    )
    {
        const string oldMod = "OrdoTestOldMod";
        const string modClass = "OrdoTestMod";
        var old = LoadedModManager.GetSettingsFilename(oldMod, modClass);
        var file = LoadedModManager.GetSettingsFilename(LoadedModManager.GetMod<ColonyRulesMod>().Content.FolderName, modClass);
        try
        {
            File.WriteAllText(old, "old");
            ColonyRulesMod.BringSettings(LoadedModManager.GetMod<ColonyRulesMod>().Content, oldMod, modClass);
            context.Check("the old mod's settings file is copied", File.Exists(file) && File.ReadAllText(file) == "old");
            context.Check("and stays where it was", File.Exists(old));
            File.WriteAllText(file, "new");
            ColonyRulesMod.BringSettings(LoadedModManager.GetMod<ColonyRulesMod>().Content, oldMod, modClass);
            context.Check("settings already there aren't replaced", File.ReadAllText(file) == "new");
        }
        finally
        {
            File.Delete(old);
            File.Delete(file);
        }

        return Task.CompletedTask;
    }
}
