using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// The trade dialog: filters, groups of variants and their arrows, totals, the extra sorters, and the drag patch. A powered
// orbital trade beacon with two steel knives in range (poor and normal) and a trade ship holding an excellent one and
// some silver; the colony has silver and potatoes too, which a combat supplier won't buy. The dialog is built but never
// opened (nothing draws in a headless game), and its list is rebuilt with CacheTradeables as the dialog does.
public static partial class TweaksScenarios
{
    private const string TradeFiltersKey = "TradeListFilters";

    private sealed class TradeStage : IDisposable
    {
        public readonly Dialog_Trade Dialog;
        public readonly TradeShip Ship;
        public readonly ThingDef Knife;
        private readonly Map _map;

        public TradeStage(ScenarioContext context)
        {
            _map = context.Map;
            Knife = DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");
            var steel = ThingDefOf.Steel;
            context.Build(DefDatabase<ThingDef>.GetNamed("OrbitalTradeBeacon"), 0, 0, powered: true);
            Quality(context.Place(Knife, 1, 0, steel), QualityCategory.Poor);
            Quality(context.Place(Knife, 2, 0, steel), QualityCategory.Normal);
            context.Place(ThingDefOf.Silver, 0, 1, stackCount: 500);
            context.Place(DefDatabase<ThingDef>.GetNamed("RawPotatoes"), 1, 1, stackCount: 20);
            // A colonist incapable of social work has no trade price improvement, and pricing logs an error for them
            var negotiator = context.Colonist(0, -3);
            for (var tries = 0; negotiator.skills.GetSkill(SkillDefOf.Social).TotallyDisabled && tries < 20; tries++)
            {
                negotiator.Destroy();
                negotiator = context.Colonist(0, -3);
            }

            Ship = new TradeShip(DefDatabase<TraderKindDef>.GetNamed("Orbital_CombatSupplier"));
            _map.passingShipManager.AddShip(Ship);
            var excellent = ThingMaker.MakeThing(Knife, steel);
            Quality(excellent, QualityCategory.Excellent);
            Ship.GetDirectlyHeldThings().TryAdd(excellent);
            var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = 1000;
            Ship.GetDirectlyHeldThings().TryAdd(silver);

            Dialog = new Dialog_Trade(negotiator, Ship);
            Dialog.CacheTradeables();
        }

        private static void Quality(Thing thing, QualityCategory quality) =>
            thing.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);

        public List<Tradeable> Knives => TradeSession.deal.AllTradeables.Where(t => t.ThingDef == Knife).ToList();

        public Tradeable KnifeOf(QualityCategory quality) =>
            Knives.FirstOrDefault(t => t.AnyThing.TryGetQuality(out var q) && q == quality);

        public void Dispose()
        {
            TradeSession.Close();
            Ship.GetDirectlyHeldThings().ClearAndDestroyContents();
            _map.passingShipManager.RemoveShip(Ship);
            ResetTradeFilters();
        }
    }

    private static void ResetTradeFilters()
    {
        Tweaks.TradeDialog.ChangesOnly = false;
        Tweaks.TradeDialog.Side = Tweaks.TradeDialog.SideFilter.All;
        Tweaks.TradeDialog.HideWontTrade = false;
        Tweaks.TradeDialog.GroupVariants = false;
    }

    // Each filter keeps exactly the rows it says, and with the setting off none of them apply
    private static Task TradeFiltersScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(TradeFiltersKey, on ? "true" : "false", () =>
        {
            ResetTradeFilters();
            using var stage = new TradeStage(context);
            var dialog = stage.Dialog;
            var all = dialog.cachedTradeables.ToList();
            context.Check($"the list has the three knives ({stage.Knives.Count}) among {all.Count} rows",
                stage.Knives.Count == 3 && stage.Knives.All(all.Contains));

            Tweaks.TradeDialog.Side = Tweaks.TradeDialog.SideFilter.Colony;
            dialog.CacheTradeables();
            var colony = dialog.cachedTradeables.ToList();
            if (!on)
            {
                context.Check($"off, \"only the colony's items\" changes nothing ({colony.Count} of {all.Count} rows)", colony.Count == all.Count);
                context.Check("off, there's no grouped list", Tweaks.TradeDialog.Entries == null);
                return Task.CompletedTask;
            }

            context.Check($"only the colony's items: every row is held by the colony ({colony.Count} rows)",
                colony.Count > 0 && colony.All(t => t.CountHeldBy(Transactor.Colony) > 0));
            context.Check("only the colony's items: both colony knives, not the trader's",
                colony.Contains(stage.KnifeOf(QualityCategory.Poor)) && colony.Contains(stage.KnifeOf(QualityCategory.Normal))
                && !colony.Contains(stage.KnifeOf(QualityCategory.Excellent)));

            Tweaks.TradeDialog.Side = Tweaks.TradeDialog.SideFilter.Trader;
            dialog.CacheTradeables();
            var trader = dialog.cachedTradeables.ToList();
            context.Check($"only the trader's items: every row is held by the trader, the excellent knife among them ({trader.Count} rows)",
                trader.Count > 0 && trader.All(t => t.CountHeldBy(Transactor.Trader) > 0) && trader.Contains(stage.KnifeOf(QualityCategory.Excellent)));

            Tweaks.TradeDialog.Side = Tweaks.TradeDialog.SideFilter.All;
            Tweaks.TradeDialog.HideWontTrade = true;
            dialog.CacheTradeables();
            var willTrade = dialog.cachedTradeables.ToList();
            var wontTrade = all.Count(t => !t.TraderWillTrade);
            context.Check($"hiding what the trader won't trade: {willTrade.Count} rows left of {all.Count}, {wontTrade} it won't trade",
                willTrade.All(t => t.TraderWillTrade) && willTrade.Count == all.Count - wontTrade);

            Tweaks.TradeDialog.HideWontTrade = false;
            var poor = stage.KnifeOf(QualityCategory.Poor);
            poor.AdjustTo(poor.GetMinimumToTransfer());
            Tweaks.TradeDialog.ChangesOnly = true;
            dialog.CacheTradeables();
            context.Check($"only changes: just the poor knife being sold ({dialog.cachedTradeables.Count} rows, {poor.CountToTransfer})",
                dialog.cachedTradeables.Count == 1 && dialog.cachedTradeables[0] == poor && poor.CountToTransfer == -1);

            // A new trade starts with "only changes" off, as a deal starts empty
            dialog.PostOpen();
            context.Check("opening a trade turns \"only changes\" off", !Tweaks.TradeDialog.ChangesOnly);
            return Task.CompletedTask;
        });

    // Grouping folds the three knives under one header, collapsed until opened; the group's arrows move every knife at
    // once, back to 0 first when any are set the other way
    private static Task TradeGroupsScenario(
        ScenarioContext context
    ) =>
        WithSetting(TradeFiltersKey, "true", () =>
        {
            ResetTradeFilters();
            using var stage = new TradeStage(context);
            var dialog = stage.Dialog;
            Tweaks.TradeDialog.SetExpanded(stage.Knife, false);
            Tweaks.TradeDialog.GroupVariants = true;
            dialog.CacheTradeables();
            var entries = Tweaks.TradeDialog.Entries;
            var headers = entries?.Where(e => e.IsHeader).ToList() ?? [];
            var knives = headers.FirstOrDefault(e => e.Group.Def == stage.Knife).Group;
            context.Check($"one header for the knives, holding all three ({headers.Count} headers, {knives?.Members.Count ?? 0} members)",
                knives != null && knives.Members.Count == 3);
            if (knives == null)
                return Task.CompletedTask;
            context.Check("collapsed, no knife has a row of its own", !entries.Any(e => !e.IsHeader && e.Row.ThingDef == stage.Knife));
            context.Check($"every other row is still listed ({entries.Count} entries for {dialog.cachedTradeables.Count} rows)",
                entries.Count == dialog.cachedTradeables.Count - 3 + 1);

            Tweaks.TradeDialog.SetExpanded(stage.Knife, true);
            dialog.CacheTradeables();
            entries = Tweaks.TradeDialog.Entries;
            var at = entries.FindIndex(e => e.IsHeader && e.Group.Def == stage.Knife);
            context.Check("expanded, the three knives follow their header",
                at >= 0 && at + 3 < entries.Count + 0 && entries.Skip(at + 1).Take(3).All(e => e.InGroup && e.Row.ThingDef == stage.Knife));
            Tweaks.TradeDialog.SetExpanded(stage.Knife, false);

            var poor = stage.KnifeOf(QualityCategory.Poor);
            var normal = stage.KnifeOf(QualityCategory.Normal);
            var excellent = stage.KnifeOf(QualityCategory.Excellent);
            string Counts() => $"{poor.CountToTransfer}, {normal.CountToTransfer}, {excellent.CountToTransfer}";

            var canSell = Tweaks.TradeDialog.GroupMove(knives, 1, apply: false, out var label);
            context.Check($"the right arrow sells all ({canSell}, \"{label}\")", canSell && label == ">>");
            Tweaks.TradeDialog.GroupMove(knives, 1, apply: true, out _);
            context.Check($"both colony knives are sold, the trader's untouched ({Counts()})",
                poor.CountToTransfer == -1 && normal.CountToTransfer == -1 && excellent.CountToTransfer == 0);
            context.Check("nothing more to sell", !Tweaks.TradeDialog.GroupMove(knives, 1, apply: false, out _));

            Tweaks.TradeDialog.GroupMove(knives, -1, apply: false, out label);
            context.Check($"with knives sold, the left arrow is \"0\" (\"{label}\")", label == "0");
            Tweaks.TradeDialog.GroupMove(knives, -1, apply: true, out _);
            context.Check($"\"0\" sets them back, buying nothing ({Counts()})",
                poor.CountToTransfer == 0 && normal.CountToTransfer == 0 && excellent.CountToTransfer == 0);

            Tweaks.TradeDialog.GroupMove(knives, -1, apply: false, out label);
            Tweaks.TradeDialog.GroupMove(knives, -1, apply: true, out _);
            context.Check($"then \"<<\" buys the trader's knife (\"{label}\", {Counts()})",
                label == "<<" && excellent.CountToTransfer == 1 && poor.CountToTransfer == 0);
            return Task.CompletedTask;
        });

    // The totals add up what's sold and bought, at the prices the rows show
    private static Task TradeTotalsScenario(
        ScenarioContext context
    )
    {
        ResetTradeFilters();
        using var stage = new TradeStage(context);
        var none = Tweaks.TradeDialog.Totals.Of(TradeAction.PlayerSells);
        context.Check($"an empty deal sells nothing ({none.Count})", none.Count == 0 && none.Value == 0f);

        var poor = stage.KnifeOf(QualityCategory.Poor);
        var normal = stage.KnifeOf(QualityCategory.Normal);
        var excellent = stage.KnifeOf(QualityCategory.Excellent);
        poor.AdjustTo(-1);
        normal.AdjustTo(-1);
        excellent.AdjustTo(1);
        var sold = Tweaks.TradeDialog.Totals.Of(TradeAction.PlayerSells);
        var bought = Tweaks.TradeDialog.Totals.Of(TradeAction.PlayerBuys);
        var sellPrices = poor.GetPriceFor(TradeAction.PlayerSells) + normal.GetPriceFor(TradeAction.PlayerSells);
        var buyPrice = excellent.GetPriceFor(TradeAction.PlayerBuys);
        context.Check($"selling two knives: {sold.Count} items worth {sold.Value:0.00} (their prices: {sellPrices:0.00})",
            sold.Count == 2 && Math.Abs(sold.Value - sellPrices) < 0.01f);
        context.Check($"buying one: {bought.Count} item worth {bought.Value:0.00} (its price: {buyPrice:0.00})",
            bought.Count == 1 && Math.Abs(bought.Value - buyPrice) < 0.01f);
        var mass = Tweaks.TradeDialog.Totals.MassOf(TradeAction.PlayerSells);
        var knifeMass = poor.AnyThing.GetStatValue(StatDefOf.Mass) * 2;
        context.Check($"the knives sold weigh {mass:0.00} kg ({knifeMass:0.00})", Math.Abs(mass - knifeMass) < 0.01f);
        return Task.CompletedTask;
    }

    // The two extra sorters are in the "Sort by" choices and order rows as they say
    private static Task TradeSortersScenario(
        ScenarioContext context
    )
    {
        var perMass = DefDatabase<TransferableSorterDef>.GetNamedSilentFail("Ordo_ValuePerMass");
        var stack = DefDatabase<TransferableSorterDef>.GetNamedSilentFail("Ordo_StackValue");
        context.Check($"both sorters are loaded ({perMass != null}, {stack != null})", perMass != null && stack != null);
        if (perMass == null || stack == null)
            return Task.CompletedTask;

        ResetTradeFilters();
        using var stage = new TradeStage(context);
        var silver = TradeSession.deal.AllTradeables.First(t => t.IsCurrency);
        var knife = stage.KnifeOf(QualityCategory.Normal);
        var potatoes = TradeSession.deal.AllTradeables.First(t => t.ThingDef?.defName == "RawPotatoes");
        // Silver: 1 per 0.008 kg, 125 a kg; potatoes: about 1 per 0.03 kg. 1500 silver against one knife.
        context.Check($"silver is worth more per kg than potatoes ({Tweaks.TransferableComparer_ValuePerMass.ValuePerMass(silver):0} " +
                      $"against {Tweaks.TransferableComparer_ValuePerMass.ValuePerMass(potatoes):0})",
            perMass.Comparer.Compare(silver, potatoes) > 0);
        context.Check($"1500 silver is worth more than one knife ({Tweaks.TransferableComparer_StackValue.StackValue(silver):0} " +
                      $"against {Tweaks.TransferableComparer_StackValue.StackValue(knife):0})",
            stack.Comparer.Compare(silver, knife) > 0);
        return Task.CompletedTask;
    }

    // A sorter chosen in one dialog is there in the next one of its kind (TradeSortMemory): trade and transfer each keep their
    // own pair, and with the setting off a new dialog starts from vanilla's category, then market value
    private static async Task TradeSortMemoryScenario(
        ScenarioContext context
    )
    {
        var settings = Tweaks.TweaksMod.Settings;
        var saved = (settings.TradeSorter1, settings.TradeSorter2, settings.TransferSorter1, settings.TransferSorter2);
        var stack = DefDatabase<TransferableSorterDef>.GetNamed("Ordo_StackValue");
        var perMass = DefDatabase<TransferableSorterDef>.GetNamed("Ordo_ValuePerMass");
        ResetTradeFilters();
        try
        {
            using (var first = new TradeStage(context))
            {
                first.Dialog.sorter1 = stack;
                first.Dialog.sorter2 = perMass;
                first.Dialog.CacheTradeables();
            }

            using (var second = new TradeStage(context))
                context.Check($"the next trade dialog sorts by {second.Dialog.sorter1.defName}, then {second.Dialog.sorter2.defName}",
                    second.Dialog.sorter1 == stack && second.Dialog.sorter2 == perMass);

            var widget = new TransferableOneWayWidget([], null, null, null);
            widget.sorter1 = perMass;
            widget.CacheTransferables();
            var next = new TransferableOneWayWidget([], null, null, null);
            context.Check($"the next transfer list sorts by {next.sorter1.defName}, then {next.sorter2.defName}",
                next.sorter1 == perMass && next.sorter2 == TransferableSorterDefOf.MarketValue);
            context.Check($"the trade dialog's pair is its own ({settings.TradeSorter1}, {settings.TradeSorter2})",
                settings.TradeSorter1 == stack.defName && settings.TradeSorter2 == perMass.defName);

            await WithSetting("TradeRememberSort", "false", () =>
            {
                var vanilla = new TransferableOneWayWidget([], null, null, null);
                context.Check($"with the setting off, a new list sorts by {vanilla.sorter1.defName}, then {vanilla.sorter2.defName}",
                    vanilla.sorter1 == TransferableSorterDefOf.Category && vanilla.sorter2 == TransferableSorterDefOf.MarketValue);
                return Task.CompletedTask;
            });
        }
        finally
        {
            (settings.TradeSorter1, settings.TradeSorter2, settings.TransferSorter1, settings.TransferSorter2) = saved;
            settings.Write();
        }
    }

    // The arrows reach TradeDrag: a prefix and finalizer on DoCountAdjustInterfaceInternal, which mark the row being drawn,
    // and a prefix on the ButtonText its arrows call. Also lists every other patch on the two, infixes (such as Drag
    // Select's) included, which Harmony keeps in their own lists.
    private static Task TradeDragPatchedScenario(
        ScenarioContext context
    )
    {
        var adjust = AccessTools.Method(typeof(TransferableUIUtility), nameof(TransferableUIUtility.DoCountAdjustInterfaceInternal));
        var buttonText = AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonText),
            [typeof(UnityEngine.Rect), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(UnityEngine.TextAnchor?)]);
        var adjustInfo = Harmony.GetPatchInfo(adjust);
        var buttonInfo = Harmony.GetPatchInfo(buttonText);
        context.Check("Tweaks marks the row DoCountAdjustInterfaceInternal draws",
            adjustInfo?.Prefixes.Any(p => p.owner == ModId) == true && adjustInfo.Finalizers.Any(p => p.owner == ModId));
        context.Check("Tweaks has a prefix on Widgets.ButtonText", buttonInfo?.Prefixes.Any(p => p.owner == ModId) == true);
        Log.Message($"[trade_drag_patched] patches on DoCountAdjustInterfaceInternal: {DescribePatches(adjustInfo)}");
        Log.Message($"[trade_drag_patched] patches on Widgets.ButtonText: {DescribePatches(buttonInfo)}");
        return Task.CompletedTask;
    }

    // Drag Select patches the trade arrows with an infix: an inner postfix on each ButtonText call that reads the row from
    // the outer method and replaces the button's result. This applies the same kind of patch to a probe and checks both
    // halves, so a failure says which part of infixes this game's Harmony doesn't do.
    private static Task HarmonyInfixProbeScenario(
        ScenarioContext context
    )
    {
        var harmony = new Harmony("Ordo.BridgeTools.InfixProbe");
        try
        {
            harmony.CreateClassProcessor(typeof(HarmonyInfixProbePatch)).Patch();
            HarmonyInfixProbe.Calls = 0;
            HarmonyInfixProbe.SeenOuter = 0;
            var result = HarmonyInfixProbe.Outer(7);
            context.Check($"the inner postfix runs ({HarmonyInfixProbe.Calls} calls)", HarmonyInfixProbe.Calls == 1);
            context.Check($"it reads the outer method's argument ({HarmonyInfixProbe.SeenOuter}, expected 7)", HarmonyInfixProbe.SeenOuter == 7);
            context.Check($"its ref __result replaces the inner call's result ({result}, expected True)", result);
        }
        catch (Exception e)
        {
            context.Fail($"patching the probe threw: {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
        }

        return Task.CompletedTask;
    }

    // Every list of patches Harmony's Patches has (prefixes, postfixes, transpilers, finalizers, and in Harmony 3 the
    // infixes' inner ones), as "kind: owner, owner"
    private static string DescribePatches(Patches info)
    {
        if (info == null)
            return "none";
        var parts = new List<string>();
        foreach (var member in typeof(Patches).GetFields().Cast<System.Reflection.MemberInfo>().Concat(typeof(Patches).GetProperties()))
        {
            var value = member switch
            {
                System.Reflection.FieldInfo field => field.GetValue(info),
                System.Reflection.PropertyInfo property when property.GetIndexParameters().Length == 0 => property.GetValue(info),
                _ => null
            };
            if (value is not System.Collections.IEnumerable list || value is string)
                continue;
            var owners = list.OfType<Patch>().Select(p => $"{p.owner} ({p.PatchMethod.DeclaringType?.Name}.{p.PatchMethod.Name})").ToList();
            if (owners.Count > 0)
                parts.Add($"{member.Name}: {string.Join(", ", owners)}");
        }

        return parts.Count == 0 ? "none" : string.Join("; ", parts);
    }
}

// Whether this game's Harmony runs an infix as Drag Select relies on: an inner postfix on a call inside a method, which
// reads an argument of the outer method ([HarmonyOuter]) and replaces the inner call's result (ref __result)
public static class HarmonyInfixProbe
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static bool Inner(int value) => value < 0;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static bool Outer(int outerValue)
    {
        var result = Inner(outerValue);
        return result;
    }

    public static int Calls;
    public static int SeenOuter;
}

[HarmonyPatch(typeof(HarmonyInfixProbe), nameof(HarmonyInfixProbe.Outer))]
public static class HarmonyInfixProbePatch
{
    [HarmonyInfix(typeof(HarmonyInfixProbe), nameof(HarmonyInfixProbe.Inner))]
    [HarmonyPostfix]
    public static void InnerPostfix([HarmonyOuter] int outerValue, ref bool __result)
    {
        HarmonyInfixProbe.Calls++;
        HarmonyInfixProbe.SeenOuter = outerValue;
        __result = true;
    }
}

public static partial class TweaksScenarios
{
    // A window that, on its first repaint, runs a list of made-up mouse events through TradeDrag.Button for five rows
    // of four arrows each ("<<" and "<" left of the middle, ">" and ">>" right of it), as the dialogs draw them, and keeps
    // which rows each event pressed. The events stand in for Event.current one after another, inside a real draw, so
    // GUI.Button behaves as it does in the game. Waylith reports a mouse event as "ignore" while the real mouse is
    // outside the current clip and no control is hot, and the real mouse is on another screen, so a dummy hot control
    // is held for the length of the run.
    private sealed class DragProbeWindow : Window
    {
        public readonly List<(string Event, List<string> Pressed)> Results = [];
        private readonly List<(string Name, Event Event)> _events;
        public bool Done;

        public DragProbeWindow(List<(string, Event)> events)
        {
            _events = events;
            doCloseX = false;
            absorbInputAroundWindow = false;
        }

        public override UnityEngine.Vector2 InitialSize => new(320f, 260f);

        public override void DoWindowContents(UnityEngine.Rect inRect)
        {
            if (Done || Event.current.type != EventType.Repaint)
                return;
            Done = true;
            var real = Event.current;
            var hot = GUIUtility.hotControl;
            GUIUtility.hotControl = 0x0D0;
            try
            {
                foreach (var (name, ev) in _events)
                {
                    Event.current = ev;
                    var pressed = new List<string>();
                    for (var row = 0; row < 5; row++)
                    {
                        var y = row * 30f;
                        foreach (var (x, label) in Arrows)
                        {
                            if (Tweaks.TradeDrag.Button(new UnityEngine.Rect(x, y, 30f, 30f), label, Rows[row], 100f))
                                pressed.Add($"{row}{label}");
                        }
                    }

                    Results.Add((name, pressed));
                }
            }
            finally
            {
                Event.current = real;
                GUIUtility.hotControl = hot;
            }
        }

        private static readonly object[] Rows = [new(), new(), new(), new(), new()];

        // Each row's arrows, in the order DoCountAdjustInterfaceInternal draws them: the doubles outside, the singles
        // inside, around a middle at 100
        private static readonly (float X, string Label)[] Arrows = [(0f, "<<"), (30f, "<"), (140f, ">"), (170f, ">>")];
    }

    private static Event MouseEvent(EventType type, float x, float y) =>
        new() { type = type, rawType = type, button = 0, mousePosition = new UnityEngine.Vector2(x, y) };

    // Pressing "<" on row 0 and dragging down presses whichever left arrow ("<" or "<<") the mouse is over on each row
    // passed over, once each, and never a right one; the starting row gets the arrow it started on; a small wobble
    // before that is still a click; with the setting off, a drag presses nothing; a plain click still
    // works. Needs a window: headless, nothing draws, so this passes without testing anything.
    private static Task TradeDragEventsScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting("TradeDragAcrossRows", on ? "true" : "false", async () =>
        {
            if (UI.screenHeight < 480)
            {
                context.Check("headless: nothing draws, so this needs a windowed profile", true);
                return;
            }

            var events = new List<(string, Event)>
            {
                ("down on row 0 <", MouseEvent(EventType.MouseDown, 45f, 15f)),
                ("wobble 4 px", MouseEvent(EventType.MouseDrag, 45f, 19f)),
                ("drag to row 1 <", MouseEvent(EventType.MouseDrag, 45f, 45f)),
                ("drag to row 2 <<", MouseEvent(EventType.MouseDrag, 15f, 75f)),
                ("back over row 1 <<", MouseEvent(EventType.MouseDrag, 15f, 45f)),
                ("over row 3 >", MouseEvent(EventType.MouseDrag, 155f, 105f)),
                ("over row 3 >>", MouseEvent(EventType.MouseDrag, 185f, 105f)),
                ("drag to row 3 <", MouseEvent(EventType.MouseDrag, 45f, 105f)),
                ("on to row 3 <<", MouseEvent(EventType.MouseDrag, 15f, 105f)),
                ("up on row 3", MouseEvent(EventType.MouseUp, 15f, 105f)),
                ("move over row 4, no button", MouseEvent(EventType.MouseDrag, 45f, 135f)),
                ("down on row 4 >", MouseEvent(EventType.MouseDown, 155f, 135f)),
                ("up on row 4 >", MouseEvent(EventType.MouseUp, 155f, 135f))
            };
            var window = new DragProbeWindow(events);
            Find.WindowStack.Add(window);
            try
            {
                for (var frames = 0; frames < 120 && !window.Done; frames++)
                    await Task.Delay(16);
            }
            finally
            {
                window.Close(false);
            }

            context.Check("the probe window drew", window.Done);
            if (!window.Done)
                return;

            string Pressed(string name) => string.Join(" ", window.Results.First(r => r.Event == name).Pressed);
            var expected = on
                ? new Dictionary<string, string>
                {
                    ["down on row 0 <"] = "",
                    ["wobble 4 px"] = "",
                    // Row 0 gets the "<" it started on, not the "<<" drawn before it
                    ["drag to row 1 <"] = "0< 1<",
                    ["drag to row 2 <<"] = "2<<",
                    ["back over row 1 <<"] = "",
                    ["over row 3 >"] = "",
                    ["over row 3 >>"] = "",
                    ["drag to row 3 <"] = "3<",
                    ["on to row 3 <<"] = "",
                    ["up on row 3"] = "",
                    ["move over row 4, no button"] = "",
                    ["down on row 4 >"] = "",
                    ["up on row 4 >"] = "4>"
                }
                : new Dictionary<string, string>
                {
                    ["drag to row 1 <"] = "",
                    ["drag to row 2 <<"] = "",
                    ["drag to row 3 <"] = "",
                    ["up on row 3"] = "",
                    ["up on row 4 >"] = "4>"
                };
            foreach (var (name, want) in expected)
            {
                var got = Pressed(name);
                context.Check($"{name}: pressed [{got}], expected [{want}]", got == want);
            }
        });

    // With Drag Select active, its trade-arrow postfix is skipped while Tweaks' drag is on
    private static Task TradeDragSelectSkippedScenario(
        ScenarioContext context
    )
    {
        var method = AccessTools.Method("DragSelect.HarmonyPatch_TransferableUIUtility:DraggableButtonText");
        context.Check("Drag Select's trade-arrow postfix exists", method != null);
        context.Check("Tweaks has a prefix on it",
            method != null && Harmony.GetPatchInfo(method)?.Prefixes.Any(p => p.owner == ModId) == true);
        return Task.CompletedTask;
    }
}

public static partial class TweaksScenarios
{
    // The real dialog, open for a few seconds with the knives grouped and expanded, two sold and one bought, so drawing
    // the group header, the tints, the totals and the Filters button runs on real frames (an error drawing them fails
    // the scenario), and a screenshot can be taken meanwhile. Headless, nothing draws.
    private static Task TradeDialogDrawsScenario(
        ScenarioContext context
    ) =>
        WithSetting(TradeFiltersKey, "true", async () =>
        {
            ResetTradeFilters();
            using var stage = new TradeStage(context);
            Tweaks.TradeDialog.GroupVariants = true;
            Tweaks.TradeDialog.SetExpanded(stage.Knife, true);
            stage.KnifeOf(QualityCategory.Poor).AdjustTo(-1);
            stage.KnifeOf(QualityCategory.Normal).AdjustTo(-1);
            stage.KnifeOf(QualityCategory.Excellent).AdjustTo(1);
            Find.WindowStack.Add(stage.Dialog);
            try
            {
                context.Check("the dialog lists the knives' group", Tweaks.TradeDialog.Entries?.Any(e => e.IsHeader && e.Group.Def == stage.Knife) == true);
                if (UI.screenHeight < 480)
                    return;

                // A screenshot in the profile's Screenshots folder, to look at the layout
                await Task.Delay(1500);
                var suppress = ScreenshotTaker.suppressMessage;
                ScreenshotTaker.suppressMessage = true;
                ScreenshotTaker.TakeNonSteamShot("trade_dialog");
                await Task.Delay(1500);
                ScreenshotTaker.suppressMessage = suppress;
            }
            finally
            {
                stage.Dialog.Close(false);
                Tweaks.TradeDialog.SetExpanded(stage.Knife, false);
            }
        });

    // TradeFromTransporters: a transport pod in the beacon's range, holding 300 silver and a steel knife, and one out of range
    // holding a knife too. On, the trader sees the near pod's things and not the far one's, a sale takes the knife out of the
    // pod, and a fee bigger than the 500 silver on the beacon's cells takes the rest from the pod. Off, the pod is ignored.
    private static Task TradeFromTransportersScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting("TradeFromTransporters", on ? "true" : "false", () =>
        {
            ResetTradeFilters();
            using var stage = new TradeStage(context);
            var podDef = DefDatabase<ThingDef>.GetNamed("TransportPod");
            var near = context.Build(podDef, 3, 2).GetComp<CompTransporter>();
            var far = context.Build(podDef, 14, 14).GetComp<CompTransporter>();
            var podSilver = ThingMaker.MakeThing(ThingDefOf.Silver);
            podSilver.stackCount = 300;
            near.innerContainer.TryAdd(podSilver);
            var podKnife = ThingMaker.MakeThing(stage.Knife, ThingDefOf.Steel);
            near.innerContainer.TryAdd(podKnife);
            var farKnife = ThingMaker.MakeThing(stage.Knife, ThingDefOf.Steel);
            far.innerContainer.TryAdd(farKnife);

            var launchable = TradeUtility.AllLaunchableThingsForTrade(context.Map, stage.Ship).ToList();
            if (!on)
            {
                context.Check("off, the pod's silver and knife aren't offered", !launchable.Contains(podSilver) && !launchable.Contains(podKnife));
                return Task.CompletedTask;
            }

            context.Check("the near pod's silver and knife are offered", launchable.Contains(podSilver) && launchable.Contains(podKnife));
            context.Check("the far pod's knife isn't", !launchable.Contains(farKnife));

            TradeSession.deal.Reset();
            var row = TradeSession.deal.AllTradeables.FirstOrDefault(t => t.thingsColony.Contains(podKnife));
            context.Check("the deal has a row for the pod's knife", row != null);
            if (row != null)
            {
                foreach (var other in TradeSession.deal.AllTradeables)
                    other.AdjustTo(0);
                row.AdjustTo(-row.thingsColony.Sum(t => t.stackCount));
                TradeSession.deal.TryExecute(out var traded);
                context.Check($"selling it trades ({traded}), and it's now the ship's, out of the pod",
                    traded && !near.innerContainer.Contains(podKnife) && stage.Ship.Goods.Any(t => t.def == stage.Knife && t.Stuff == ThingDefOf.Steel));
            }

            var podSilverBefore = near.innerContainer.TotalStackCountOfDef(ThingDefOf.Silver);
            var cellSilver = context.Map.listerThings.ThingsOfDef(ThingDefOf.Silver).Where(t => t.Spawned).Sum(t => t.stackCount);
            var fee = cellSilver + 200;
            context.Check($"the colony has enough silver for a {fee} fee", TradeUtility.ColonyHasEnoughSilver(context.Map, fee));
            TradeUtility.LaunchSilver(context.Map, fee);
            var podSilverAfter = near.innerContainer.TotalStackCountOfDef(ThingDefOf.Silver);
            var cellSilverAfter = context.Map.listerThings.ThingsOfDef(ThingDefOf.Silver).Where(t => t.Spawned).Sum(t => t.stackCount);
            context.Check($"the fee took {cellSilver - cellSilverAfter} of {cellSilver} lying silver and {podSilverBefore - podSilverAfter} from the pod",
                cellSilverAfter == 0 && podSilverBefore - podSilverAfter == 200);
            return Task.CompletedTask;
        });
}
