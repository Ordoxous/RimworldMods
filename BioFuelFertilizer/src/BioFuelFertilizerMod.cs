using UnityEngine;
using Verse;

namespace Ordo.BioFuelFertilizer;

public class BioFuelFertilizerSettings : ModSettings
{
    public float FertilityMultiplier = 1.5f;
    public float FuelCapacityPerCell = 2.5f;
    // One biopack per cell every 10 days
    public float FuelConsumptionRatePerCell = 0.1f;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref FertilityMultiplier, nameof(FertilityMultiplier), 1.5f);
        Scribe_Values.Look(ref FuelCapacityPerCell, nameof(FuelCapacityPerCell), 2.5f);
        Scribe_Values.Look(ref FuelConsumptionRatePerCell, nameof(FuelConsumptionRatePerCell), 0.1f);
    }
}

public class BioFuelFertilizerMod : Mod
{
    public static BioFuelFertilizerSettings Settings { get; private set; }

    public BioFuelFertilizerMod(
        ModContentPack content
    ) : base(content)
    {
        Settings = GetSettings<BioFuelFertilizerSettings>();
    }

    public override string SettingsCategory()
    {
        return "BioFuelFertilizer";
    }

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);

        Settings.FertilityMultiplier = Slider(
            listing,
            "Ordo_BioFuelFertilizer_FertilityMultiplier".Translate(Settings.FertilityMultiplier.ToStringByStyle(ToStringStyle.FloatOne, ToStringNumberSense.Factor)),
            Settings.FertilityMultiplier, 1f, 5f, 0.1f
        );
        Settings.FuelCapacityPerCell = Slider(
            listing,
            "Ordo_BioFuelFertilizer_FuelCapacityPerCell".Translate(Settings.FuelCapacityPerCell.ToString("0.#")),
            Settings.FuelCapacityPerCell, 1f, 50f, 0.5f
        );
        Settings.FuelConsumptionRatePerCell = Slider(
            listing,
            "Ordo_BioFuelFertilizer_FuelConsumptionRatePerCell".Translate(Settings.FuelConsumptionRatePerCell.ToString("0.##")),
            Settings.FuelConsumptionRatePerCell, 0.01f, 1f, 0.01f
        );

        listing.End();
    }

    public override void WriteSettings()
    {
        base.WriteSettings();
        BiopackFertilizer.ApplySettings();
    }

    private static float Slider(
        Listing_Standard listing,
        string label,
        float value,
        float min,
        float max,
        float roundTo
    )
    {
        listing.Label(label);
        value = Widgets.HorizontalSlider(listing.GetRect(22f), value, min, max, roundTo: roundTo);
        listing.Gap(listing.verticalSpacing);
        return value;
    }
}
