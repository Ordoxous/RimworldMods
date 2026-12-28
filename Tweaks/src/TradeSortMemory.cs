using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// The trade and transfer dialogs' "Sort by" choices, kept between dialogs and game restarts (<c>TradeRememberSort</c>).
/// Vanilla sets them back to category, then market value, each time a dialog opens. The trade dialog (and VFE Medieval's
/// barter dialog) share one pair; the one-way transfer windows (caravans, shuttles, transport pods, portals) share another.
/// A choice is noted whenever the list is rebuilt, which every change of sorter does, and saved to Tweaks' settings file
/// when it changes.
/// </summary>
[StaticConstructorOnStartup]
public static class TradeSortMemory
{
    private const string BarterType = "VFEMedieval.Dialog_Barter";

    static TradeSortMemory()
    {
        var harmony = new Harmony(typeof(TradeSortMemory).Namespace);
        harmony.TryPatch(
            AccessTools.Constructor(typeof(Dialog_Trade), [typeof(Pawn), typeof(ITrader), typeof(bool)]),
            "Dialog_Trade constructor",
            "the trade dialog doesn't keep its sort",
            postfix: new HarmonyMethod(Postfix_TradeCtor)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.CacheTradeables)),
            "Dialog_Trade.CacheTradeables",
            "the trade dialog doesn't keep its sort",
            postfix: new HarmonyMethod(Postfix_TradeCache)
        );
        harmony.TryPatch(
            AccessTools.GetDeclaredConstructors(typeof(TransferableOneWayWidget)).FirstOrDefault(),
            "TransferableOneWayWidget constructor",
            "the transfer windows don't keep their sort",
            postfix: new HarmonyMethod(Postfix_TransferCtor)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableOneWayWidget), nameof(TransferableOneWayWidget.CacheTransferables)),
            "TransferableOneWayWidget.CacheTransferables",
            "the transfer windows don't keep their sort",
            postfix: new HarmonyMethod(Postfix_TransferCache)
        );

        if (AccessTools.TypeByName(BarterType) is { } barter)
        {
            harmony.TryPatch(
                AccessTools.GetDeclaredConstructors(barter).FirstOrDefault(),
                $"{BarterType} constructor",
                "VFE Medieval's barter dialog doesn't keep its sort",
                postfix: new HarmonyMethod(Postfix_BarterCtor)
            );
            harmony.TryPatch(
                AccessTools.Method(barter, "CacheTradeables", []),
                $"{BarterType}.CacheTradeables",
                "VFE Medieval's barter dialog doesn't keep its sort",
                postfix: new HarmonyMethod(Postfix_BarterCache)
            );
        }
    }

    private static TweaksModSettings Settings => TweaksMod.Settings;

    // --- Trade ---

    public static void Postfix_TradeCtor(Dialog_Trade __instance)
    {
        if (TweaksSettings.TradeRememberSort)
            Restore(Settings.TradeSorter1, Settings.TradeSorter2, ref __instance.sorter1, ref __instance.sorter2);
    }

    public static void Postfix_TradeCache(Dialog_Trade __instance) =>
        Remember(__instance.sorter1, __instance.sorter2, ref Settings.TradeSorter1, ref Settings.TradeSorter2);

    // --- Transfer ---

    public static void Postfix_TransferCtor(TransferableOneWayWidget __instance)
    {
        if (TweaksSettings.TradeRememberSort)
            Restore(Settings.TransferSorter1, Settings.TransferSorter2, ref __instance.sorter1, ref __instance.sorter2);
    }

    public static void Postfix_TransferCache(TransferableOneWayWidget __instance) =>
        Remember(__instance.sorter1, __instance.sorter2, ref Settings.TransferSorter1, ref Settings.TransferSorter2);

    // --- VFE Medieval's barter dialog, by name, with the trade dialog's pair ---

    public static void Postfix_BarterCtor(object __instance)
    {
        if (!TweaksSettings.TradeRememberSort)
            return;
        var fields = Traverse.Create(__instance);
        var sorter1 = fields.Field("sorter1").GetValue<TransferableSorterDef>();
        var sorter2 = fields.Field("sorter2").GetValue<TransferableSorterDef>();
        Restore(Settings.TradeSorter1, Settings.TradeSorter2, ref sorter1, ref sorter2);
        fields.Field("sorter1").SetValue(sorter1);
        fields.Field("sorter2").SetValue(sorter2);
    }

    public static void Postfix_BarterCache(object __instance)
    {
        var fields = Traverse.Create(__instance);
        Remember(fields.Field("sorter1").GetValue<TransferableSorterDef>(), fields.Field("sorter2").GetValue<TransferableSorterDef>(),
            ref Settings.TradeSorter1, ref Settings.TradeSorter2);
    }

    // --- Shared ---

    // Nothing saved yet, or a saved sorter whose def is gone (its mod removed), leaves the dialog's own
    private static void Restore(string saved1, string saved2, ref TransferableSorterDef sorter1, ref TransferableSorterDef sorter2)
    {
        if (Named(saved1) is { } def1)
            sorter1 = def1;
        if (Named(saved2) is { } def2)
            sorter2 = def2;
    }

    // GetNamedSilentFail throws on null
    private static TransferableSorterDef Named(string defName) =>
        defName.NullOrEmpty() ? null : DefDatabase<TransferableSorterDef>.GetNamedSilentFail(defName);

    private static void Remember(TransferableSorterDef sorter1, TransferableSorterDef sorter2, ref string saved1, ref string saved2)
    {
        if (!TweaksSettings.TradeRememberSort || sorter1 == null || sorter2 == null)
            return;
        // Nothing saved is vanilla's pair, so a dialog left on it writes nothing
        if ((saved1 ?? TransferableSorterDefOf.Category.defName) == sorter1.defName
            && (saved2 ?? TransferableSorterDefOf.MarketValue.defName) == sorter2.defName)
            return;
        saved1 = sorter1.defName;
        saved2 = sorter2.defName;
        Settings.Write();
    }
}

/// <summary>What Tweaks keeps in its own settings file: state the game remembers for the player, not choices in the menu.</summary>
public class TweaksModSettings : ModSettings
{
    public string TradeSorter1;
    public string TradeSorter2;
    public string TransferSorter1;
    public string TransferSorter2;

    /// <summary>Def names of the items <see cref="Alert_ItemsWithNoStorage"/> leaves out, those of missing mods kept.</summary>
    public HashSet<string> NoStorageNeeded = [];

    public override void ExposeData()
    {
        Scribe_Values.Look(ref TradeSorter1, "tradeSorter1");
        Scribe_Values.Look(ref TradeSorter2, "tradeSorter2");
        Scribe_Values.Look(ref TransferSorter1, "transferSorter1");
        Scribe_Values.Look(ref TransferSorter2, "transferSorter2");
        Scribe_Collections.Look(ref NoStorageNeeded, "noStorageNeeded", LookMode.Value);
        NoStorageNeeded ??= [];
    }
}
