using UnityEngine;
using Verse;

namespace Ordo.Saddlebound;

public class SaddleboundMod : Mod
{
    public static SaddleboundSettings Settings;

    public SaddleboundMod(
        ModContentPack content
    ) : base(content)
    {
        Settings = GetSettings<SaddleboundSettings>();
    }

    public override string SettingsCategory() => "Saddlebound";

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var list = new Listing_Standard();
        list.Begin(inRect);
        list.CheckboxLabeled(
            "Ordo_Saddlebound_HordeRaids".Translate(),
            ref Settings.hordeRaids,
            "Ordo_Saddlebound_HordeRaidsTip".Translate(SaddleboundSettings.HordeMountChance)
        );
        list.CheckboxLabeled(
            "Ordo_Saddlebound_PleasureRides".Translate(),
            ref Settings.pleasureRides,
            "Ordo_Saddlebound_PleasureRidesTip".Translate()
        );
        list.End();
    }
}

public class SaddleboundSettings : ModSettings
{
    // The share of its pawns a Horde Riders faction tries to mount, raiders or visitors, in place of Giddy-Up's mount chances
    public const int HordeMountChance = 90;

    // Named for raids, which it first covered; kept so saved settings still load
    public bool hordeRaids = true;

    // Colonists may take a mount out for a ride as recreation
    public bool pleasureRides = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref hordeRaids, "hordeRaids", true);
        Scribe_Values.Look(ref pleasureRides, "pleasureRides", true);
    }
}
