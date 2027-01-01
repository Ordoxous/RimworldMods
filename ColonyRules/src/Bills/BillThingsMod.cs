using System.Collections.Generic;
using System.IO;
using Ordo.BillPolicies;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

public class BillThingsSettings : ModSettings
{
    public bool explainStatus = true;
    public bool compactFinished = true;
    public bool progressBar = true;
    public bool workProgress = true;
    public bool hoverControls = true;
    public bool queuedMarks = true;
    public bool showStock = true;
    public bool makeableFilter = true;
    public bool mergeBatches = true;
    public bool iconBadges = true;
    public bool queueGroups = true;
    public bool recipeTypes = true;
    public bool defaultBills = true;

    // Chosen above the queue, not in the settings window
    public QueueGrouping grouping = QueueGrouping.Mine;

    // Crafting policies kept for every save
    public List<LibraryEntry> library = new();

    // With all of these off, Nice Bill Tab draws its own cards
    public bool AnyCardChange => explainStatus || compactFinished || progressBar || workProgress || hoverControls || iconBadges;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref explainStatus, "explainStatus", true);
        Scribe_Values.Look(ref compactFinished, "compactFinished", true);
        Scribe_Values.Look(ref progressBar, "progressBar", true);
        Scribe_Values.Look(ref workProgress, "workProgress", true);
        Scribe_Values.Look(ref hoverControls, "hoverControls", true);
        Scribe_Values.Look(ref queuedMarks, "queuedMarks", true);
        Scribe_Values.Look(ref showStock, "showStock", true);
        Scribe_Values.Look(ref makeableFilter, "makeableFilter", true);
        Scribe_Values.Look(ref mergeBatches, "mergeBatches", true);
        Scribe_Values.Look(ref iconBadges, "iconBadges", true);
        Scribe_Values.Look(ref queueGroups, "queueGroups", true);
        Scribe_Values.Look(ref recipeTypes, "recipeTypes", true);
        Scribe_Values.Look(ref defaultBills, "defaultBills", true);
        Scribe_Values.Look(ref grouping, "grouping", QueueGrouping.Mine);
        Library.Look(ref library);
    }
}

public class BillThingsMod : Mod
{
    public const string HarmonyId = Ordo.ColonyRules.ColonyRulesMod.HarmonyId;

    private static BillThingsMod instance;
    private static BillThingsSettings settings;

    public BillThingsMod(
        ModContentPack content
    ) : base(content)
    {
        instance = this;
        Ordo.ColonyRules.ColonyRulesMod.BringSettings(content, "BillThings", nameof(BillThingsMod));
    }

    // Read at first use, once the game's defs are there, not in the constructor: a library entry names its repeat and
    // store modes by def, and would lose them
    public static BillThingsSettings Settings => settings ??= Load();

    private static BillThingsSettings Load()
    {
        var folder = instance.Content.FolderName;
        var first = !File.Exists(LoadedModManager.GetSettingsFilename(folder, nameof(BillThingsMod)));
        var loaded = instance.GetSettings<BillThingsSettings>();
        if (first && File.Exists(LoadedModManager.GetSettingsFilename("BillPolicies", "BillPoliciesMod")))
        {
            loaded.library = LoadedModManager.ReadModSettings<BillPoliciesSettings>("BillPolicies", "BillPoliciesMod").library;
            loaded.Write();
            Log.Message($"[ColonyRules] Brought {loaded.library.Count} policies over from Crafting Policies' library.");
        }

        return loaded;
    }

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);
        listing.Label("Ordo_BillThings_QueueHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
        Checkbox(nameof(Settings.explainStatus), ref Settings.explainStatus);
        Checkbox(nameof(Settings.compactFinished), ref Settings.compactFinished);
        Checkbox(nameof(Settings.progressBar), ref Settings.progressBar);
        Checkbox(nameof(Settings.workProgress), ref Settings.workProgress);
        Checkbox(nameof(Settings.hoverControls), ref Settings.hoverControls);
        Checkbox(nameof(Settings.queueGroups), ref Settings.queueGroups);
        if (DefaultBills.Active)
            Checkbox(nameof(Settings.defaultBills), ref Settings.defaultBills);
        listing.Gap();
        listing.Label("Ordo_BillThings_RecipesHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
        Checkbox(nameof(Settings.queuedMarks), ref Settings.queuedMarks);
        Checkbox(nameof(Settings.showStock), ref Settings.showStock);
        Checkbox(nameof(Settings.makeableFilter), ref Settings.makeableFilter);
        Checkbox(nameof(Settings.mergeBatches), ref Settings.mergeBatches);
        Checkbox(nameof(Settings.iconBadges), ref Settings.iconBadges);
        Checkbox(nameof(Settings.recipeTypes), ref Settings.recipeTypes);
        listing.Gap();
        listing.Label("Ordo_BillThings_LibraryHeader".Translate().Colorize(ColoredText.TipSectionTitleColor));
        var top = inRect.y + listing.CurHeight;
        listing.End();
        Library.Draw(new Rect(inRect.x, top, inRect.width, inRect.yMax - top));
        return;

        void Checkbox(
            string name,
            ref bool value
        ) => listing.CheckboxLabeled(("Ordo_BillThings_" + name).Translate(), ref value);
    }
}
