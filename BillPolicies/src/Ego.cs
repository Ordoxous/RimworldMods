using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Everybody_Gets_One;
using HarmonyLib;
using RimWorld;
using TD_Find_Lib;
using Verse;

namespace Ordo.BillPolicies;

// Everybody Gets One's person counter: the TD Find Lib search that says who counts as a person for its "X per person"
// and "Do until X plus per person" modes. A policy keeps it as XML of a copy with no maps, so it saves without EGO's
// types, and each bill gets a copy searching its own map. Every method naming EGO's or TD Find Lib's types is
// NoInlining and runs only while EGO is active; what holds a Type is typed as System.Type, which names neither.
public static class Ego
{
    public static bool Active => ModsConfig.IsActive("Memegoddess.EverybodyGetsOne");

    private static Type editorType;
    private static readonly Dictionary<string, string> descriptions = new();

    public static Type EditorType => editorType ??= AccessTools.TypeByName("Everybody_Gets_One.PersonCounterEditor");

    public static bool AnyEditorOpen()
    {
        var type = EditorType;
        return type != null && Find.WindowStack.Windows.Any(window => window.GetType() == type);
    }

    // Null when the bill has no counter of its own and uses EGO's default
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string Export(
        Bill_Production bill
    )
    {
        if (!bill.HasPersonCounter())
            return null;
        return ScribeXmlFromString.SaveAsString(bill.GetPersonCounter().CloneInactive());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Apply(
        Bill_Production bill,
        string xml
    )
    {
        if (xml == null)
        {
            bill.RemovePersonCounter();
            return;
        }

        var template = ScribeXmlFromString.LoadFromString<QuerySearch>(xml);
        if (template != null)
            bill.SetPersonCounter(template.CloneForUseSingle(bill.Map, "TD.PeopleForBill".Translate() + bill.LabelCap));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string Describe(
        string xml
    )
    {
        if (xml == null)
            return "Ordo_BillPolicies_CounterDefault".Translate();
        if (descriptions.TryGetValue(xml, out var description))
            return description;
        var search = ScribeXmlFromString.LoadFromString<QuerySearch>(xml);
        description = search == null
            ? "-"
            : "Ordo_BillPolicies_CounterCustom".Translate(search.Children.queries.Count).ToString();
        descriptions[xml] = description;
        return description;
    }

    // Opens EGO's editor on a copy of the policy's counter, or of a bill's when the policy has none yet. Returns the
    // search being edited, or null when there's nothing to start from.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static object OpenEditor(
        string xml,
        Bill_Production example
    )
    {
        QuerySearch template = null;
        if (xml != null)
            template = ScribeXmlFromString.LoadFromString<QuerySearch>(xml);
        else if (example != null)
            template = example.GetPersonCounter().CloneInactive();
        if (template == null)
            return null;
        var search = template.CloneForUseSingle(Find.CurrentMap, template.name);
        Find.WindowStack.Add(new PersonCounterEditor(search));
        return search;
    }

    // Gives bill a counter of its own, EGO's default, as opening its editor does
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void EnsureCounter(
        Bill_Production bill
    ) => bill.GetPersonCounter();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string ExportSearch(
        object search
    ) => ScribeXmlFromString.SaveAsString(((QuerySearch)search).CloneInactive());
}
