using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

public enum ThreatRecall
{
    Off,
    NearPosts,
    AnywhereOnMap
}

public class AnimalGrazingSettings : ModSettings
{
    public ThreatRecall threatRecall = ThreatRecall.NearPosts;
    public int threatRadius = 40;
    public bool resumeAfterThreat = true;
    public bool recallInBadTemperature = true;
    public bool recallInBadWeather = true;
    public bool recallSick = true;
    public bool resumeAfterRegrowth = true;
    public bool recallWhenGrazedOut = true;
    public float grazedOutDays = 0.5f;
    public bool recallBeforeLaunch = true;
    public float defaultReach = RopeReach.Vanilla;

    public override void ExposeData()
    {
        // Before 2026-12-21 threats were a single switch, recalling every post for a hostile anywhere on the map
        var recallOnThreat = true;
        Scribe_Values.Look(ref recallOnThreat, "recallOnThreat", true);
        Scribe_Values.Look(ref threatRecall, "threatRecall", recallOnThreat ? ThreatRecall.NearPosts : ThreatRecall.Off);
        Scribe_Values.Look(ref threatRadius, "threatRadius", 40);
        Scribe_Values.Look(ref resumeAfterThreat, "resumeAfterThreat", true);
        Scribe_Values.Look(ref recallInBadTemperature, "recallInBadTemperature", true);
        Scribe_Values.Look(ref recallInBadWeather, "recallInBadWeather", true);
        Scribe_Values.Look(ref recallSick, "recallSick", true);
        Scribe_Values.Look(ref resumeAfterRegrowth, "resumeAfterRegrowth", true);
        Scribe_Values.Look(ref recallWhenGrazedOut, "recallWhenGrazedOut", true);
        Scribe_Values.Look(ref grazedOutDays, "grazedOutDays", 0.5f);
        Scribe_Values.Look(ref recallBeforeLaunch, "recallBeforeLaunch", true);
        Scribe_Values.Look(ref defaultReach, "defaultReach", RopeReach.Vanilla);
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
        listing.Begin(inRect.LeftPartPixels(Mathf.Min(inRect.width, 560f)));

        listing.Label("Ordo_AnimalGrazing_SettingThreats".Translate());
        foreach (var mode in new[] { ThreatRecall.NearPosts, ThreatRecall.AnywhereOnMap, ThreatRecall.Off })
        {
            if (listing.RadioButton(("Ordo_AnimalGrazing_SettingThreat_" + mode).Translate(), Settings.threatRecall == mode, 12f, ("Ordo_AnimalGrazing_SettingThreat_" + mode + "Desc").Translate()))
                Settings.threatRecall = mode;
        }
        if (Settings.threatRecall == ThreatRecall.NearPosts)
        {
            listing.Label("Ordo_AnimalGrazing_SettingThreatRadius".Translate(Settings.threatRadius));
            Settings.threatRadius = Mathf.RoundToInt(listing.Slider(Settings.threatRadius, 10f, 100f) / 5f) * 5;
        }
        listing.Gap(6f);
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallInBadTemperature".Translate(), ref Settings.recallInBadTemperature, "Ordo_AnimalGrazing_SettingRecallInBadTemperatureDesc".Translate());
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallInBadWeather".Translate(), ref Settings.recallInBadWeather, "Ordo_AnimalGrazing_SettingRecallInBadWeatherDesc".Translate());
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingResumeAfterThreat".Translate(), ref Settings.resumeAfterThreat, "Ordo_AnimalGrazing_SettingResumeAfterThreatDesc".Translate());
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallSick".Translate(), ref Settings.recallSick, "Ordo_AnimalGrazing_SettingRecallSickDesc".Translate());

        listing.GapLine();
        listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallWhenGrazedOut".Translate(), ref Settings.recallWhenGrazedOut, "Ordo_AnimalGrazing_SettingRecallWhenGrazedOutDesc".Translate());
        if (Settings.recallWhenGrazedOut)
        {
            listing.Label("Ordo_AnimalGrazing_SettingGrazedOutDays".Translate(Settings.grazedOutDays.ToString("0.##")));
            Settings.grazedOutDays = Mathf.Round(listing.Slider(Settings.grazedOutDays, 0.25f, 3f) * 4f) / 4f;
            listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingResumeAfterRegrowth".Translate(), ref Settings.resumeAfterRegrowth, "Ordo_AnimalGrazing_SettingResumeAfterRegrowthDesc".Translate());
        }

        if (ModsConfig.OdysseyActive)
        {
            listing.GapLine();
            listing.CheckboxLabeled("Ordo_AnimalGrazing_SettingRecallBeforeLaunch".Translate(), ref Settings.recallBeforeLaunch, "Ordo_AnimalGrazing_SettingRecallBeforeLaunchDesc".Translate());
        }

        listing.GapLine();
        listing.Label("Ordo_AnimalGrazing_SettingDefaultReach".Translate(Settings.defaultReach.ToString("0")), tooltip: "Ordo_AnimalGrazing_SettingDefaultReachDesc".Translate());
        Settings.defaultReach = Mathf.Round(listing.Slider(Settings.defaultReach, RopeReach.Min, RopeReach.Max));

        listing.End();
    }
}
