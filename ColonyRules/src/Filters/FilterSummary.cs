using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>What a filter accepts, in a line: "Meals, Raw food except Human meat".</summary>
public static class FilterSummary
{
    private const int NamedItems = 2;

    public static string Describe(
        FilterModel model
    )
    {
        if (model.Root.Allowed == 0)
            return "Ordo_AllowedThings_Nothing".Translate();
        if (model.Root.State == MultiCheckboxState.On)
            return "Ordo_AllowedThings_Everything".Translate();

        var parts = new List<string>();
        Add(model, model.Root, parts);
        return string.Join("; ", parts);
    }

    private static void Add(
        FilterModel model,
        CategoryNode node,
        List<string> parts
    )
    {
        switch (node.State)
        {
            case MultiCheckboxState.Off:
                return;
            case MultiCheckboxState.On:
                parts.Add(node.Label);
                return;
        }

        // Mostly allowed, with a few left out: shorter to name those. Undiscovered items aren't named.
        var forbidden = model.Unblocked(node.All).Where(def => !model.Filter.Allows(def)).ToList();
        if (node.Parent != null && forbidden.Count <= 3 && node.Allowed > forbidden.Count && !Undiscovered(node, forbidden))
        {
            parts.Add("Ordo_AllowedThings_Except".Translate(node.Label, Names(forbidden)));
            return;
        }

        var own = node.Items.Where(def => !model.Blocked(def) && model.Filter.Allows(def)).ToList();
        if (own.Count > 0)
            parts.Add(Names(own));
        foreach (var child in node.Children)
            Add(model, child, parts);
    }

    private static bool Undiscovered(
        CategoryNode node,
        List<ThingDef> defs
    ) => node.ThisAndDescendants().Any(child => child.Undiscovered.Any(defs.Contains));

    public static string Names(
        List<ThingDef> defs
    )
    {
        if (defs.Count <= NamedItems + 1)
            return string.Join(", ", defs.Select(def => def.LabelCap.ToString()));
        return "Ordo_AllowedThings_More".Translate(
            string.Join(", ", defs.Take(NamedItems).Select(def => def.LabelCap.ToString())), defs.Count - NamedItems);
    }
}
