using System.Linq;
using System.Threading;
using RimBridgeServer.Sdk;
using Verse;
using XmlExtensions;

namespace Ordo.BridgeTools.Scenarios;

public sealed class TweaksTools
{
    [Tool("ordo/open_tweaks_settings", Description = "Open XML Extensions' settings window on Tweaks' page, for looking at it. Returns the saved value of each key the page names, so a click can be checked against them.")]
    public static object OpenTweaksSettings(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken
    )
    {
        var menu = DefDatabase<SettingsMenuDef>.GetNamedSilentFail("Ordo_TweaksSettings");
        if (menu == null)
        {
            return new { success = false, message = "No Ordo_TweaksSettings menu" };
        }

        Find.WindowStack.TryRemove(typeof(ModSettingsWindow));
        Find.WindowStack.Add(new ModSettingsWindow(menu));
        return new { success = true, values = Values() };
    }

    [Tool("ordo/tweaks_setting_values", Description = "The saved value of every Tweaks setting key.")]
    public static object TweaksSettingValues(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken
    ) => new { success = true, values = Values() };

    private static object Values() =>
        new[]
            {
                "ArmorIndicators", "DeteriorationAlertSkipTainted", "ShutdownZonesAcrossLevels", "SmallUpgradesAtAdvancedAssembler",
                "MechExtraWorkTypes", "ReplaceSubstructure", "SubstructureUnderLowWalls", "ToolsSwitchForWork", "ToolsFetch", "LimitHemogenFarming"
            }
            .ToDictionary(key => key, key => SettingsManager.TryGetSetting("Ordo.Tweaks", key, out var value) ? value : null);
}
