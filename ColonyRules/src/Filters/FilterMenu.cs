using System;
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
        var options = new List<FloatMenuOption>
        {
            new("Ordo_AllowedThings_PresetsMenu".Translate(), () => OpenPresets(model)),
            new("Ordo_AllowedThings_Copy".Translate(), () => Copy(model)),
            Tip(new FloatMenuOption(
                canPaste || Clipboard == null ? "Ordo_AllowedThings_Paste".Translate() : "Ordo_AllowedThings_PasteOther".Translate(),
                canPaste ? () => Apply(model, Clipboard) : null), "Ordo_AllowedThings_PasteTip".Translate())
        };
        if (Current.ProgramState == ProgramState.Playing)
        {
            var screens = AllowedThingsMod.Settings.stockScreens;
            var stock = screens.Contains(screen);
            options.Add(Tip(new FloatMenuOption((stock ? "Ordo_AllowedThings_StockAndOthers" : "Ordo_AllowedThings_StockOnly").Translate(),
                () => AllowedThingsMod.Set(screens, screen, !stock)), "Ordo_AllowedThings_StockTip".Translate()));
            options.Add(new FloatMenuOption("Ordo_AllowedThings_OpenOverview".Translate(), Dialog_StorageOverview.Open));
        }

        options.Add(new FloatMenuOption("Ordo_AllowedThings_UseClassic".Translate(),
            () => AllowedThingsMod.Set(AllowedThingsMod.Settings.classicScreens, screen, true)));
        Find.WindowStack.Add(new FloatMenu(options));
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
        var fitting = Presets.All.Where(preset => preset.Snapshot.Fits(model)).ToList();
        if (StoredHere.SelectedWith(model.Filter)?.Settings is { } storage)
        {
            if (Following.PresetOf(storage) is { } followed)
                options.Add(new FloatMenuOption("Ordo_AllowedThings_StopFollowing".Translate(followed.Name), () => Following.Stop(storage)));
            if (fitting.Count > 0)
                options.Add(Tip(new FloatMenuOption("Ordo_AllowedThings_FollowMenu".Translate(), () => Find.WindowStack.Add(new FloatMenu(
                    fitting.Select(preset => Tip(new FloatMenuOption(preset.Name, () => Following.Follow(storage, preset)),
                        () => Changes(preset, model))).ToList()))), "Ordo_AllowedThings_FollowTip".Translate()));
        }

        options.AddRange(fitting.Select(preset => Option(preset, model)));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    // Which kind of stockpile to change, its own first
    public static void OpenKinds(
        Compat.DefaultedStorage storage,
        FilterModel model
    )
    {
        var options = new List<FloatMenuOption>();
        foreach (var kind in storage.Defaults)
        {
            var change = Compat.StorageDefaults.Compare(storage, kind, model);
            options.Add(change.None
                ? new FloatMenuOption("Ordo_AllowedThings_KindSame".Translate(kind.Label), null)
                : Tip(new FloatMenuOption("Ordo_AllowedThings_UpdateKind".Translate(kind.Label), () => UpdateDefault(storage, kind, model)),
                    () => change.Describe(false)));
        }

        options.Add(Tip(new FloatMenuOption("Ordo_AllowedThings_NewKind".Translate(),
            () => Find.WindowStack.Add(new Compat.Dialog_NameStockpileKind(storage))), "Ordo_AllowedThings_NewKindTip".Translate()));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    public static void UpdateDefault(
        Compat.DefaultedStorage storage,
        Compat.StorageDefault updated,
        FilterModel model
    )
    {
        Compat.StorageDefaults.Update(storage, updated, model);
        Messages.Message("Ordo_AllowedThings_DefaultSet".Translate(updated.Label), MessageTypeDefOf.PositiveEvent, false);
    }

    // What a right-click on an item opens
    public static void OpenFor(
        FilterModel model,
        ThingDef def
    ) => Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
    {
        Only(model, def.LabelCap, new HashSet<ThingDef> { def }),
        new("Ordo_AllowedThings_Information".Translate(), () => Find.WindowStack.Add(new Dialog_InfoCard(def)))
    }));

    public static void OpenFor(
        FilterModel model,
        CategoryNode node
    ) => Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption> { Only(model, node.Label, node.All) }));

    private static FloatMenuOption Only(
        FilterModel model,
        string label,
        HashSet<ThingDef> kept
    ) => Tip(new FloatMenuOption("Ordo_AllowedThings_AllowOnly".Translate(label), () =>
    {
        FilterHistory.For(model.Filter).Record(() => FilterEditor.SetOnly(model, kept));
        model.MarkDirty();
    }), "Ordo_AllowedThings_AllowOnlyTip".Translate());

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
        extraPartOnGUI: rect => DrawPresetButtons(rect, preset)), () => Changes(preset, model) + "\n\n" + "Ordo_AllowedThings_PresetTip".Translate());

    private static string Changes(
        FilterPreset preset,
        FilterModel model
    ) => preset.Snapshot.Compare(model).Describe();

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
    ) => Tip(option, () => tip);

    // Worked out once, when it's pointed at
    private static FloatMenuOption Tip(
        FloatMenuOption option,
        Func<string> tip
    )
    {
        string text = null;
        option.mouseoverGuiAction = rect => TooltipHandler.TipRegion(rect, text ??= tip());
        return option;
    }
}
