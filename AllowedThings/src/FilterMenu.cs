using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>The panel's menus: presets, copy and paste, and the original panel.</summary>
public static class FilterMenu
{
    private const float IconSize = 24f;

    public static FilterSnapshot Clipboard;

    public static void Open(
        FilterModel model,
        string screen
    )
    {
        var canPaste = Clipboard != null && Clipboard.Fits(model);
        Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
        {
            new("Ordo_AllowedThings_PresetsMenu".Translate(), () => OpenPresets(model)),
            new("Ordo_AllowedThings_Copy".Translate(), () => Copy(model)),
            Tip(new FloatMenuOption(
                canPaste || Clipboard == null ? "Ordo_AllowedThings_Paste".Translate() : "Ordo_AllowedThings_PasteOther".Translate(),
                canPaste ? () => Apply(model, Clipboard) : null), "Ordo_AllowedThings_PasteTip".Translate()),
            new("Ordo_AllowedThings_UseClassic".Translate(),
                () => AllowedThingsMod.Set(AllowedThingsMod.Settings.classicScreens, screen, true))
        }));
    }

    public static void OpenPresets(
        FilterModel model
    )
    {
        var options = new List<FloatMenuOption>
        {
            new("Ordo_AllowedThings_SavePresetOption".Translate(), () => Find.WindowStack.Add(NameNew(model)))
        };
        // Those of other screens, such as an apparel preset for a food policy, would change nothing
        options.AddRange(Presets.All.Where(preset => preset.Snapshot.Fits(model)).Select(preset => Option(preset, model)));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    public static Dialog_PresetName NameNew(
        FilterModel model
    )
    {
        var snapshot = FilterSnapshot.Of(model);
        // "Meals" is a good name, a long list isn't
        var name = model.Summary.Length <= 25 ? model.Summary : "";
        return new Dialog_PresetName(null, name, chosen => Presets.Save(chosen, snapshot));
    }

    public static void Copy(
        FilterModel model
    )
    {
        Clipboard = FilterSnapshot.Of(model);
        Messages.Message("Ordo_AllowedThings_Copied".Translate(), MessageTypeDefOf.NeutralEvent, false);
    }

    public static void Apply(
        FilterModel model,
        FilterSnapshot snapshot
    ) => FilterHistory.For(model.Filter).Record(() => snapshot.Apply(model));

    private static FloatMenuOption Option(
        FilterPreset preset,
        FilterModel model
    ) => Tip(new FloatMenuOption(
        $"{preset.Name} ({preset.Snapshot.AllowedIn(model)}/{model.Root.All.Count})",
        () => Apply(model, preset.Snapshot),
        extraPartWidth: IconSize * 2f + 4f,
        extraPartOnGUI: rect => DrawPresetButtons(rect, preset)), "Ordo_AllowedThings_PresetTip".Translate());

    // Returns whether to close the menu
    private static bool DrawPresetButtons(
        Rect rect,
        FilterPreset preset
    )
    {
        var rename = new Rect(rect.x, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize);
        var delete = new Rect(rename.xMax + 4f, rename.y, IconSize, IconSize);
        TooltipHandler.TipRegionByKey(rename, "Ordo_AllowedThings_RenamePreset");
        TooltipHandler.TipRegionByKey(delete, "Ordo_AllowedThings_DeletePreset");
        if (Widgets.ButtonImage(rename.ContractedBy(2f), TexButton.Rename))
        {
            Find.WindowStack.Add(new Dialog_PresetName(preset, preset.Name, name => Presets.Rename(preset, name)));
            return true;
        }

        if (!Widgets.ButtonImage(delete.ContractedBy(4f), TexButton.Delete))
            return false;
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "Ordo_AllowedThings_ConfirmDelete".Translate(preset.Name), () => Presets.Delete(preset), true));
        return true;
    }

    private static FloatMenuOption Tip(
        FloatMenuOption option,
        string tip
    )
    {
        option.mouseoverGuiAction = rect => TooltipHandler.TipRegion(rect, tip);
        return option;
    }
}
