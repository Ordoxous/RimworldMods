using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Verse;
using XmlExtensions;
using XmlExtensions.Setting;

namespace Ordo.Tweaks;

/// <summary>
/// A settings-menu container for the settings of a tweak that needs other mods. With them active, its settings are drawn
/// as usual; without, they're still listed, faded and unclickable, with a tooltip naming what's missing, so the menu
/// shows every tweak there is. A <c>MayRequire</c> would hide them instead.
/// <code>
/// &lt;li Class="Ordo.Tweaks.RequiresMods"&gt;
///   &lt;label&gt;TD Enhancement Pack&lt;/label&gt;      the name the tooltip gives, also matched by the search box
///   &lt;mods&gt;&lt;li&gt;MemeGoddess.TDPack&lt;/li&gt;&lt;/mods&gt;  package IDs, DLCs included
///   &lt;anyOf&gt;true&lt;/anyOf&gt;                    optional: one of them is enough (default: all are needed)
///   &lt;settings&gt;...&lt;/settings&gt;
/// &lt;/li&gt;
/// </code>
/// Every key is registered either way, so the code reading a setting gets the saved value, or the default, as before.
/// </summary>
public class RequiresMods : SettingContainer
{
    private const float FadedAlpha = 0.4f;

    public List<string> mods = [];

    public bool anyOf;

    public List<SettingContainer> settings = [];

    private bool? met;

    /// <summary>Whether the mods it needs are active. Mods can't change while the game runs, so it's worked out once.</summary>
    public bool Met => met ??= mods.Count == 0 || (anyOf ? mods.Any(ModsConfig.IsActive) : mods.All(ModsConfig.IsActive));

    public string MissingTip => "Ordo_Tweaks_NeedsMods".Translate(label ?? string.Join(", ", mods));

    protected override bool Init()
    {
        searchType = SearchType.SearchCustom;
        addDefaultSpacing = false;
        return InitializeContainers(settings, "settings");
    }

    protected override float CalculateHeight(float width) => CalculateHeightSettingsList(width, settings);

    protected override void DrawSettingContents(Rect inRect)
    {
        if (Met)
        {
            DrawSettingsList(inRect, settings);
            return;
        }

        // While GUI.enabled is off, every event but repaint and layout reads as ignored, so the settings still lay out
        // and draw, tooltips included, but nothing can be clicked, dragged or typed into. Anything that changes a value
        // anyway, such as a tool activating a control directly, is undone straight after
        TooltipHandler.TipRegion(inRect, MissingTip);
        var keys = Keys;
        var before = keys.Select(key => SettingsManager.TryGetSetting(modId, key, out var value) ? value : null).ToList();
        var enabled = GUI.enabled;
        GUI.enabled = false;
        try
        {
            DrawSettingsList(inRect, settings);
        }
        finally
        {
            GUI.enabled = enabled;
            for (var i = 0; i < keys.Count; i++)
            {
                if (before[i] != null && SettingsManager.TryGetSetting(modId, keys[i], out var after) && after != before[i])
                    SettingsManager.SetSetting(modId, keys[i], before[i]);
            }
        }

        // Faded by a veil of the window's own colour over them, not through GUI.color, which XML Extensions' slider sets
        // back to white after drawing, leaving whatever comes after it at full colour
        if (Event.current.type == EventType.Repaint)
            Widgets.DrawBoxSolid(inRect, Widgets.WindowBGFillColor with { a = 1f - FadedAlpha });
    }

    /// <summary>The keys of every setting inside, in lists nested at any depth (a ToggleableSettings' cases, say).</summary>
    public List<string> Keys => field ??= KeysIn(settings).Distinct().ToList();

    private static IEnumerable<string> KeysIn(IEnumerable<SettingContainer> list)
    {
        foreach (var setting in list ?? [])
        {
            if (setting == null)
                continue;

            if (setting.key != null)
                yield return setting.key;

            // Containers keep their settings in public list fields of their own, such as caseTrue and caseFalse
            for (var type = setting.GetType(); type != null && type != typeof(SettingContainer); type = type.BaseType)
            {
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.GetValue(setting) is IEnumerable<SettingContainer> nested)
                    {
                        foreach (var key in KeysIn(nested))
                            yield return key;
                    }
                }
            }
        }
    }

    protected override bool FilterSettingsCustom()
    {
        if (!FilterSettings(settings))
            return false;

        containedFiltered[settings] = true;
        return true;
    }
}
