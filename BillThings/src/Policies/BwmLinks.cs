using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ImprovedWorkbenches;
using RimWorld;
using Verse;

namespace Ordo.BillPolicies;

// Better Workbench Management's pasted and linked bills. It keeps linked ones the same as each other. Only call these when it's loaded.
public static class BwmLinks
{
    private static FieldInfo setsField;

    // Copies one bill's settings to another
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static MethodInfo MirrorBills() => AccessTools.Method(typeof(ExtendedBillDataStorage), nameof(ExtendedBillDataStorage.MirrorBills));

    // Every set of linked bills, or null
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IList All()
    {
        setsField ??= AccessTools.Field(typeof(ExtendedBillDataStorage), "_linkedBillsSets");
        var storage = Find.World?.GetComponent<ExtendedBillDataStorage>();
        return storage == null ? null : setsField?.GetValue(storage) as IList;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IList<Bill_Production> BillsOf(
        object set
    ) => ((LinkedBillsSet)set).Bills;

    // The bills linked to bill, itself included, or null
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IList<Bill_Production> With(
        Bill_Production bill
    ) => Find.World?.GetComponent<ExtendedBillDataStorage>()?.GetBillSetContaining(bill)?.Bills;
}
