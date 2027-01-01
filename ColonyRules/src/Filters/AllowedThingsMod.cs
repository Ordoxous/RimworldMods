using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

// Screens are named by their window's or inspect tab's type name (FilterContext.CurrentScreen)
public class AllowedThingsSettings : ModSettings
{
    public HashSet<string> classicScreens = new();
    public HashSet<string> allConditionsScreens = new();
    public HashSet<string> iconScreens = new();
    public HashSet<string> stockScreens = new();
    public HashSet<string> collapsedScreens = new();
    public Dictionary<string, Vector2> sizes = new();

    // How much of the panel the conditions can take
    public Dictionary<string, float> conditionShares = new();

    // With 1trickPwnyta's Defaults
    public bool storageDefaults = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref storageDefaults, "storageDefaults", true);
        Scribe_Collections.Look(ref classicScreens, "classicScreens", LookMode.Value);
        Scribe_Collections.Look(ref allConditionsScreens, "allConditionsScreens", LookMode.Value);
        Scribe_Collections.Look(ref iconScreens, "iconScreens", LookMode.Value);
        Scribe_Collections.Look(ref stockScreens, "stockScreens", LookMode.Value);
        Scribe_Collections.Look(ref collapsedScreens, "collapsedScreens", LookMode.Value);
        Scribe_Collections.Look(ref conditionShares, "conditionShares", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref sizes, "sizes", LookMode.Value, LookMode.Value);
        classicScreens ??= new HashSet<string>();
        allConditionsScreens ??= new HashSet<string>();
        iconScreens ??= new HashSet<string>();
        stockScreens ??= new HashSet<string>();
        collapsedScreens ??= new HashSet<string>();
        conditionShares ??= new Dictionary<string, float>();
        sizes ??= new Dictionary<string, Vector2>();
    }
}

public class AllowedThingsMod : Mod
{
    public static AllowedThingsSettings Settings;

    public AllowedThingsMod(
        ModContentPack content
    ) : base(content)
    {
        Ordo.ColonyRules.ColonyRulesMod.BringSettings(content, "AllowedThings", nameof(AllowedThingsMod));
        Settings = GetSettings<AllowedThingsSettings>();
        // Not with the others in Patches: Defaults loads its filters in a class like that one, which runs before it
        OwnToggles.Patch(new Harmony(Ordo.ColonyRules.ColonyRulesMod.HarmonyId));
    }

    // Saved at once, so a crash doesn't lose it
    public static void Set(
        HashSet<string> screens,
        string screen,
        bool on
    )
    {
        if (on ? screens.Add(screen) : screens.Remove(screen))
            Settings.Write();
    }

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);
        if (ModDefaults.Active)
        {
            listing.CheckboxLabeled("Ordo_AllowedThings_SettingDefaults".Translate(), ref Settings.storageDefaults, "Ordo_AllowedThings_SettingDefaultsTip".Translate());
            listing.Gap();
        }

        listing.Label("Ordo_AllowedThings_ClassicHeader".Translate());
        if (Settings.classicScreens.Count == 0)
            listing.Label("Ordo_AllowedThings_ClassicEmpty".Translate());
        foreach (var screen in Settings.classicScreens.OrderBy(name => name).ToList())
        {
            var classic = true;
            listing.CheckboxLabeled(screen, ref classic);
            if (!classic)
                Set(Settings.classicScreens, screen, false);
        }

        listing.End();
    }
}
