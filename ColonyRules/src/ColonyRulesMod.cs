using System;
using System.Collections.Generic;
using System.IO;
using Ordo.AllowedThings;
using Ordo.BillThings;
using Ordo.PolicyThings;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.ColonyRules;

// Which parts are on. Each part keeps the namespace and settings file name it had as a mod of its own, because saves and settings
// files name its classes.
public class ColonyRulesSettings : ModSettings
{
    public bool filters = true;
    public bool policies = true;
    public bool bills = true;
    public bool outfits = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref filters, "filters", true);
        Scribe_Values.Look(ref policies, "policies", true);
        Scribe_Values.Look(ref bills, "bills", true);
        Scribe_Values.Look(ref outfits, "outfits", true);
    }
}

// The one entry in the mod options. The parts' own Mod classes have no name there, and are drawn here as tabs.
public class ColonyRulesMod : Mod
{
    public const string HarmonyId = "Ordo.ColonyRules";

    private enum Page
    {
        Parts,
        Filters,
        Policies,
        Bills,
    }

    private readonly ColonyRulesSettings settings;
    private Page page;

    public ColonyRulesMod(
        ModContentPack content
    ) : base(content)
    {
        settings = GetSettings<ColonyRulesSettings>();
    }

    public override string SettingsCategory() => "Ordo_ColonyRules_SettingsCategory".Translate();

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var body = inRect;
        body.yMin += TabDrawer.TabHeight + 10f;
        var tabs = new List<TabRecord>();
        foreach (var choice in new[] { Page.Parts, Page.Filters, Page.Policies, Page.Bills })
            tabs.Add(new TabRecord(("Ordo_ColonyRules_Page" + choice).Translate(), () => page = choice, page == choice));
        TabDrawer.DrawTabs(body, tabs);
        body.yMin += 12f;
        switch (page)
        {
            case Page.Filters:
                LoadedModManager.GetMod<AllowedThingsMod>().DoSettingsWindowContents(body);
                break;
            case Page.Policies:
                LoadedModManager.GetMod<PolicyThingsMod>().DoSettingsWindowContents(body);
                break;
            case Page.Bills:
                LoadedModManager.GetMod<BillThingsMod>().DoSettingsWindowContents(body);
                break;
            default:
                DrawParts(body);
                break;
        }
    }

    private void DrawParts(
        Rect rect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(rect);
        listing.Label("Ordo_ColonyRules_PartsIntro".Translate());
        listing.Gap();
        Part("Filters", ref settings.filters);
        Part("Policies", ref settings.policies);
        Part("Bills", ref settings.bills);
        Part("Outfits", ref settings.outfits);
        if (settings.filters != Parts.Filters || settings.policies != Parts.Policies || settings.bills != Parts.Bills || settings.outfits != Parts.Outfits)
        {
            listing.Gap();
            listing.Label("Ordo_ColonyRules_NeedsRestart".Translate().Colorize(ColoredText.WarningColor));
        }

        listing.End();
        return;

        void Part(
            string name,
            ref bool on
        ) => listing.CheckboxLabeled(("Ordo_ColonyRules_Part" + name).Translate(), ref on, ("Ordo_ColonyRules_Part" + name + "Tip").Translate());
    }

    // The options window writes only the mod it shows
    public override void WriteSettings()
    {
        base.WriteSettings();
        LoadedModManager.GetMod<AllowedThingsMod>().WriteSettings();
        LoadedModManager.GetMod<PolicyThingsMod>().WriteSettings();
        LoadedModManager.GetMod<BillThingsMod>().WriteSettings();
    }

    // A part's settings from when it was a mod of its own, copied at the first start. The old file stays as it is.
    public static void BringSettings(
        ModContentPack content,
        string oldMod,
        string modClass
    )
    {
        var file = LoadedModManager.GetSettingsFilename(content.FolderName, modClass);
        var old = LoadedModManager.GetSettingsFilename(oldMod, modClass);
        if (File.Exists(file) || !File.Exists(old))
            return;
        try
        {
            File.Copy(old, file);
            Log.Message($"[ColonyRules] Brought the settings of {oldMod} over.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"[ColonyRules] Couldn't bring the settings of {oldMod} over: {e.Message}");
        }
    }
}

// The parts as they were when the game started, since their patches go in then. A part that's off still reads and writes what it
// has in a save, so nothing is lost while it is.
[StaticConstructorOnStartup]
public static class Parts
{
    public static readonly bool Filters;
    public static readonly bool Policies;
    public static readonly bool Bills;
    public static readonly bool Outfits;

    // The bills tab's changes, and the default bills shown in it, are to Nice Bill Tab. Nothing naming its types may run without it.
    public static readonly bool NiceBillTab = ModsConfig.IsActive("Andromeda.NiceBillTab");

    static Parts()
    {
        var settings = LoadedModManager.GetMod<ColonyRulesMod>().GetSettings<ColonyRulesSettings>();
        Filters = settings.filters;
        Policies = settings.policies;
        Bills = settings.bills;
        Outfits = settings.outfits;
        if (!Filters)
            Hide("Ordo_StorageOverview");
        if (!Outfits)
            Hide("Ordo_OutfitPlanner");
    }

    private static void Hide(
        string button
    )
    {
        if (DefDatabase<MainButtonDef>.GetNamedSilentFail(button) is { } def)
            def.buttonVisible = false;
    }
}
