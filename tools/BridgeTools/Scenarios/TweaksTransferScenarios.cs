using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// The transfer windows (TransferDialog): a transport pod's loading dialog with a poor, a normal and an excellent steel knife
// and 30 steel in a stockpile, and two colonists. The dialog is built but not opened (nothing draws headless), and its
// widgets' lists are rebuilt with CacheTransferables as the widget does.
public static partial class TweaksScenarios
{
    private sealed class TransferStage : IDisposable
    {
        public readonly Dialog_LoadTransporters Dialog;
        public readonly ThingDef Knife;
        private readonly CompTransporter _transporter;
        private readonly Zone_Stockpile _stockpile;

        public TransferStage(ScenarioContext context)
        {
            Knife = DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");
            var pod = context.Build(DefDatabase<ThingDef>.GetNamed("TransportPod"), -6, -6);
            _transporter = pod.TryGetComp<CompTransporter>();
            _stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
            context.Map.zoneManager.RegisterZone(_stockpile);
            foreach (var cell in CellRect.CenteredOn(context.Cell(-2, -6), 1))
                _stockpile.AddCell(cell);
            Quality(context.Place(Knife, -3, -7, ThingDefOf.Steel), QualityCategory.Poor);
            Quality(context.Place(Knife, -2, -7, ThingDefOf.Steel), QualityCategory.Normal);
            Quality(context.Place(Knife, -1, -7, ThingDefOf.Steel), QualityCategory.Excellent);
            context.Place(ThingDefOf.Steel, -2, -5, stackCount: 30);
            context.Colonist(-6, 0);
            context.Colonist(-6, 2);

            Dialog = new Dialog_LoadTransporters(context.Map, [_transporter]);
            Recache();
        }

        // As opening the dialog does (PostOpen makes new rows and widgets); then the widgets' lists, which they otherwise
        // only make when first drawn
        public void Recache()
        {
            Dialog.CalculateAndRecacheTransferables();
            Items.CacheTransferables();
            Pawns.CacheTransferables();
        }

        private static void Quality(Thing thing, QualityCategory quality) =>
            thing.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);

        public TransferableOneWayWidget Items => Dialog.itemsTransfer;
        public TransferableOneWayWidget Pawns => Dialog.pawnsTransfer;

        public List<TransferableOneWay> Rows(TransferableOneWayWidget widget) =>
            widget.sections.SelectMany(section => section.cachedTransferables).ToList();

        public List<TransferableOneWay> Knives => Dialog.transferables.Where(t => t.ThingDef == Knife).ToList();
        public TransferableOneWay Steel => Dialog.transferables.First(t => t.ThingDef == ThingDefOf.Steel);

        public void Dispose()
        {
            Dialog.Close(false);
            _transporter.CancelLoad();
            _stockpile.Delete();
            ResetTradeFilters();
        }
    }

    // "Only selected" keeps the selected rows; grouping folds the knives under one header, collapsed until opened, and its
    // arrows select all of them, then set them back to 0. With the setting off, neither applies.
    private static Task TransferFiltersScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(TradeFiltersKey, on ? "true" : "false", () =>
        {
            ResetTradeFilters();
            using var stage = new TransferStage(context);
            var widget = stage.Items;
            var state = Tweaks.TransferDialog.StateOf(widget);
            var all = stage.Rows(widget);
            context.Check($"the items list has the three knives ({stage.Knives.Count}) and the steel among {all.Count} rows",
                stage.Knives.Count == 3 && stage.Knives.All(all.Contains) && all.Contains(stage.Steel));

            stage.Steel.AdjustTo(5);
            state.ChangesOnly = true;
            widget.CacheTransferables();
            var selected = stage.Rows(widget);
            if (!on)
            {
                context.Check($"off, \"only selected\" changes nothing ({selected.Count} of {all.Count} rows)", selected.Count == all.Count);
                Tweaks.TradeDialog.GroupVariants = true;
                widget.CacheTransferables();
                context.Check("off, there's no grouped list", state.Entries == null);
                return Task.CompletedTask;
            }

            context.Check($"only selected: just the steel ({string.Join(", ", selected.Select(t => t.Label))})",
                selected.Count == 1 && selected[0] == stage.Steel);
            context.Check("the pawns list has its own \"only selected\", off", !Tweaks.TransferDialog.StateOf(stage.Pawns).ChangesOnly);

            state.ChangesOnly = false;
            Tweaks.TradeDialog.GroupVariants = true;
            widget.CacheTransferables();
            var entries = state.Entries?.SelectMany(section => section).ToList() ?? [];
            var header = entries.FirstOrDefault(e => e.IsHeader && e.Group.Def == stage.Knife);
            context.Check($"grouping folds the knives under one header, collapsed ({header.Group?.Members.Count} members, {entries.Count} entries)",
                header.Group is { Members.Count: 3 } && !entries.Any(e => e.Row != null && e.Row.ThingDef == stage.Knife));

            Tweaks.TradeDialog.SetExpanded(stage.Knife, true);
            widget.CacheTransferables();
            entries = state.Entries.SelectMany(section => section).ToList();
            context.Check($"opened, the three knives follow the header ({entries.Count(e => e.InGroup)} in the group)",
                entries.Count(e => e.InGroup && e.Row.ThingDef == stage.Knife) == 3);
            Tweaks.TradeDialog.SetExpanded(stage.Knife, false);

            var members = header.Group.Members;
            var canSelect = Tweaks.TradeDialog.GroupMove(members, 1, apply: false, out var right);
            Tweaks.TradeDialog.GroupMove(members, 1, apply: true, out _);
            context.Check($"the right arrow (\"{right}\") selects every knife ({string.Join(", ", members.Select(m => m.CountToTransfer))})",
                canSelect && right == ">>" && members.All(m => m.CountToTransfer == m.MaxCount));
            Tweaks.TradeDialog.GroupMove(members, -1, apply: false, out var left);
            Tweaks.TradeDialog.GroupMove(members, -1, apply: true, out _);
            context.Check($"then the left arrow reads \"0\" and sets them back (\"{left}\", {string.Join(", ", members.Select(m => m.CountToTransfer))})",
                left == "0" && members.All(m => m.CountToTransfer == 0));
            return Task.CompletedTask;
        });

    // The totals add up what's selected, searched or not; a section title gets "selected/there"
    private static Task TransferTotalsScenario(
        ScenarioContext context
    )
    {
        ResetTradeFilters();
        using var stage = new TransferStage(context);
        var none = Tweaks.TransferDialog.Totals.Of(stage.Items);
        context.Check($"nothing selected, nothing counted: {none}", none.Count == 0 && none.Value == 0f);

        stage.Steel.AdjustTo(10);
        var knife = stage.Knives[0];
        knife.AdjustTo(1);
        var totals = Tweaks.TransferDialog.Totals.Of(stage.Items);
        var value = stage.Steel.AnyThing.MarketValue * 10 + knife.AnyThing.MarketValue;
        var mass = stage.Steel.AnyThing.GetStatValue(StatDefOf.Mass) * 10 + knife.AnyThing.GetStatValue(StatDefOf.Mass);
        context.Check($"10 steel and a knife: {totals}, expected 11, {value:0.##}, {mass:0.##}",
            totals.Count == 11 && Mathf.Abs(totals.Value - value) < 0.01f && Mathf.Abs(totals.Mass - mass) < 0.01f);

        var title = "ColonistsSection".Translate().Resolve();
        var colonists = stage.Pawns.sections.First(section => section.title == title).transferables.ToList();
        colonists[0].AdjustTo(1);
        var shown = Tweaks.TransferDialog.SectionTitle(stage.Pawns, title);
        var expected = "Ordo_Tweaks_TransferSectionCount".Translate(title, 1, colonists.Count).Resolve();
        context.Check($"the colonists' title counts the one chosen: \"{shown}\", expected \"{expected}\"", shown == expected && colonists.Count >= 2);
        context.Check("a title no section has is left alone", Tweaks.TransferDialog.SectionTitle(stage.Pawns, "Nothing") == "Nothing");
        return Task.CompletedTask;
    }

    // The real dialog on its items tab, open for a few seconds with the knives grouped and opened and two selected, so the
    // header, the tints, the totals and the Filters button are drawn on real frames (an error drawing them fails the
    // scenario), and a screenshot saved. Headless, nothing draws.
    private static Task TransferDialogDrawsScenario(
        ScenarioContext context
    ) =>
        WithSetting(TradeFiltersKey, "true", async () =>
        {
            ResetTradeFilters();
            using var stage = new TransferStage(context);
            Tweaks.TradeDialog.GroupVariants = true;
            Tweaks.TradeDialog.SetExpanded(stage.Knife, true);
            stage.Dialog.tab = Dialog_LoadTransporters.Tab.Items;
            // Opening makes new rows and widgets, so the choices are made after it
            Find.WindowStack.Add(stage.Dialog);
            try
            {
                stage.Knives[0].AdjustTo(1);
                stage.Steel.AdjustTo(10);
                stage.Items.CacheTransferables();
                context.Check("the items list has the knives' group", Tweaks.TransferDialog.StateOf(stage.Items).Entries?
                    .Any(section => section.Any(e => e.IsHeader && e.Group.Def == stage.Knife)) == true);
                if (UI.screenHeight < 480)
                    return;

                await Task.Delay(1500);
                var suppress = ScreenshotTaker.suppressMessage;
                ScreenshotTaker.suppressMessage = true;
                ScreenshotTaker.TakeNonSteamShot("transfer_dialog");
                await Task.Delay(1500);
                ScreenshotTaker.suppressMessage = suppress;
            }
            finally
            {
                Tweaks.TradeDialog.SetExpanded(stage.Knife, false);
            }
        });
}
