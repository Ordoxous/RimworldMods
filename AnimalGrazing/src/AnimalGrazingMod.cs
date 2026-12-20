using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

public class AnimalGrazingSettings : ModSettings
{
    public bool recallOnThreat = true;
    public bool recallWhenGrazedOut = true;
    public float grazedOutDays = 0.5f;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref recallOnThreat, "recallOnThreat", true);
        Scribe_Values.Look(ref recallWhenGrazedOut, "recallWhenGrazedOut", true);
        Scribe_Values.Look(ref grazedOutDays, "grazedOutDays", 0.5f);
    }
}

public class AnimalGrazingMod : Mod
{
    public static AnimalGrazingSettings Settings;

    public AnimalGrazingMod(ModContentPack content)
        : base(content)
    {
        Settings = GetSettings<AnimalGrazingSettings>();
    }

    public override string SettingsCategory() => "Animal Grazing";

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect.LeftPartPixels(Mathf.Min(inRect.width, 520f)));
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallOnThreat".Translate(), ref Settings.recallOnThreat, "Ordo_AnimalGrazing_SettingRecallOnThreatDesc".Translate());
        listing.Gap();
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallWhenGrazedOut".Translate(), ref Settings.recallWhenGrazedOut, "Ordo_AnimalGrazing_SettingRecallWhenGrazedOutDesc".Translate());
        if (Settings.recallWhenGrazedOut)
        {
            listing.Label("Ordo_AnimalGrazing_SettingGrazedOutDays".Translate(Settings.grazedOutDays.ToString("0.##")));
            Settings.grazedOutDays = Mathf.Round(listing.Slider(Settings.grazedOutDays, 0.25f, 3f) * 4f) / 4f;
        }
        listing.End();
    }
}
