using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

// Extra choices for the trade and transfer dialogs' "Sort by" buttons, declared in Defs/TradeSorters.xml. Vanilla already
// has name, market value, category, quality, mass and hit points.

/// <summary>Market value per kilogram, for what's worth carrying in a caravan.</summary>
public class TransferableComparer_ValuePerMass : TransferableComparer
{
    public override int Compare(Transferable lhs, Transferable rhs) => ValuePerMass(lhs).CompareTo(ValuePerMass(rhs));

    public static float ValuePerMass(Transferable t) =>
        t.AnyThing.MarketValue / Mathf.Max(t.AnyThing.GetStatValue(StatDefOf.Mass), 0.001f);
}

/// <summary>The market value of the whole row: one item's value times how many there are on both sides.</summary>
public class TransferableComparer_StackValue : TransferableComparer
{
    public override int Compare(Transferable lhs, Transferable rhs) => StackValue(lhs).CompareTo(StackValue(rhs));

    public static float StackValue(Transferable t) => t.AnyThing.MarketValue * Count(t);

    private static int Count(Transferable t) => t switch
    {
        Tradeable tradeable => tradeable.CountHeldBy(Transactor.Colony) + tradeable.CountHeldBy(Transactor.Trader),
        TransferableOneWay oneWay => oneWay.MaxCount,
        _ => 1
    };
}
