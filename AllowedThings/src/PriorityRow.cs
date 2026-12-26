using System;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.AllowedThings;

/// <summary>The storage tab's priorities side by side, where there's room for them; otherwise the original button and menu.</summary>
public static class PriorityRow
{
    private const float MinTabWidth = 520f;
    private const float Gap = 4f;

    private static readonly Color SelectedColor = new(0.32f, 0.28f, 0.17f);
    private static readonly Color OtherColor = new(0.13f, 0.14f, 0.15f);
    private static readonly Color Outline = new(0.45f, 0.45f, 0.45f);

    private static readonly StoragePriority[] Priorities = Enum.GetValues(typeof(StoragePriority)).Cast<StoragePriority>()
        .Where(priority => priority != StoragePriority.Unstored).ToArray();

    // In place of the Widgets.ButtonText call in ITab_Storage.FillTab, whose menu opens when this returns true
    public static bool Button(
        Rect rect,
        string label,
        bool drawBackground,
        bool doMouseoverSound,
        bool active,
        TextAnchor? overrideTextAnchor,
        ITab_Storage tab
    )
    {
        if (tab.size.x < MinTabWidth || !TabResizer.Resizes(tab))
            return Widgets.ButtonText(rect, label, drawBackground, doMouseoverSound, active, overrideTextAnchor);

        var settings = tab.SelStoreSettingsParent.GetStoreSettings();
        string title = "Priority".Translate();
        var titleWidth = Text.CalcSize(title).x + 8f;
        using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
            Widgets.Label(new Rect(rect.x, rect.y, titleWidth, rect.height), title);

        // 20 for the tab's margins, and 16 to stay clear of its close button
        var width = (tab.size.x - 20f - 16f - titleWidth - Gap * (Priorities.Length - 1)) / Priorities.Length;
        var button = new Rect(rect.x + titleWidth, rect.y, width, rect.height);
        foreach (var priority in Priorities)
        {
            var selected = settings.Priority == priority;
            Widgets.DrawBoxSolidWithOutline(button, selected ? SelectedColor : OtherColor, selected ? Color.white : Outline);
            Widgets.DrawHighlightIfMouseover(button);
            using (new TextBlock(TextAnchor.MiddleCenter, selected ? Color.white : Color.gray))
                Widgets.Label(button, priority.Label().CapitalizeFirst().Truncate(button.width));
            if (Widgets.ButtonInvisible(button) && !selected)
            {
                settings.Priority = priority;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }

            button.x += width + Gap;
        }

        return false;
    }
}
