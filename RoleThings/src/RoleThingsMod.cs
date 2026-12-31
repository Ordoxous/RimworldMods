using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

public class RoleThingsSettings : ModSettings
{
    public bool rolesTab = true;
    public bool roleWindow = true;
    public bool portraitLevels = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref rolesTab, "rolesTab", true);
        Scribe_Values.Look(ref roleWindow, "roleWindow", true);
        Scribe_Values.Look(ref portraitLevels, "portraitLevels", true);
    }
}

public class RoleThingsMod : Mod
{
    public static RoleThingsSettings Settings;

    public RoleThingsMod(
        ModContentPack content
    ) : base(content)
    {
        Settings = GetSettings<RoleThingsSettings>();
    }

    public override string SettingsCategory() => "Role Things";

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var list = new Listing_Standard();
        list.Begin(inRect);
        list.CheckboxLabeled("Ordo_RoleThings_Setting_Tab".Translate(), ref Settings.rolesTab, "Ordo_RoleThings_Setting_TabDesc".Translate());
        list.CheckboxLabeled("Ordo_RoleThings_Setting_Window".Translate(), ref Settings.roleWindow, "Ordo_RoleThings_Setting_WindowDesc".Translate());
        list.CheckboxLabeled("Ordo_RoleThings_Setting_Portraits".Translate(), ref Settings.portraitLevels, "Ordo_RoleThings_Setting_PortraitsDesc".Translate());
        list.End();
    }
}
