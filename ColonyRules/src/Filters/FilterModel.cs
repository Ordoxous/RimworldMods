using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

public sealed class CategoryNode
{
    // Null for a root that holds several trees
    public ThingCategoryDef Def;
    public CategoryNode Parent;
    public int Depth;
    public readonly List<CategoryNode> Children = new();

    // This category's own items; All has its descendants' too, each once, and the undiscovered ones
    public readonly List<ThingDef> Items = new();
    public readonly List<ThingDef> Undiscovered = new();
    public readonly HashSet<ThingDef> All = new();

    // Without the items the conditions rule out
    public int Usable;
    public int Allowed;

    // The root category is named "Root"
    public string Label => Parent == null && (Def == null || Def == ThingCategoryDefOf.Root) ? "Ordo_AllowedThings_AllItems".Translate() : Def.LabelCap;

    public MultiCheckboxState State =>
        Allowed == 0 ? MultiCheckboxState.Off : Allowed == Usable ? MultiCheckboxState.On : MultiCheckboxState.Partial;

    public IEnumerable<CategoryNode> ThisAndDescendants() =>
        new[] { this }.Concat(Children.SelectMany(child => child.ThisAndDescendants()));
}

/// <summary>
/// The categories and items a filter offers, with counts. Vanilla works these out from every descendant of every category
/// drawn, each frame. Here they're kept, and counted again after an edit in the panel or every half second, as other code can
/// change a filter too.
/// </summary>
public sealed class FilterModel
{
    private const float RebuildSeconds = 5f;
    private const float RecountSeconds = 0.5f;

    public readonly ThingFilter Filter;
    public readonly ThingFilter Parent;
    public readonly CategoryNode Root;
    public readonly List<SpecialThingFilterDef> Conditions;

    // The sliders the screen shows
    public readonly bool HitPoints;
    public readonly bool Quality;
    public readonly bool MentalBreak;

    private readonly ThingCategoryDef rootDef;
    private readonly List<ThingCategoryDef> beside;
    private readonly HashSet<ThingDef> hiddenDefs;
    private readonly HashSet<ThingDef> blocked = new();
    private readonly Dictionary<CategoryNode, List<SpecialThingFilterDef>> relevant = new();
    private readonly float builtAt = Time.realtimeSinceStartup;
    private List<SpecialThingFilterDef> off;
    private float countedAt;
    private bool dirty = true;

    // Goes up when the items ruled out change, so lists made from the model know to be made again
    public int Version { get; private set; }
    public string Summary { get; private set; } = "";

    private static int counts;

    // New with every count, and never one that another model had
    public int Counted { get; private set; }
    public int BlockedCount => blocked.Count;

    // Every item ticked is ruled out by the conditions
    public bool AcceptsNothing { get; private set; }

    public FilterModel(
        FilterContext context
    )
    {
        Filter = context.Filter;
        Parent = context.Parent;
        HitPoints = context.HitPoints;
        Quality = context.Quality;
        MentalBreak = context.MentalBreak;
        hiddenDefs = context.HiddenDefs?.ToHashSet() ?? new HashSet<ThingDef>();
        rootDef = context.Root;
        beside = context.Beside;
        Root = beside == null ? Build(rootDef, null, 0, Parent) : BuildAll();

        var hidden = context.HiddenFilters?.ToHashSet() ?? new HashSet<SpecialThingFilterDef>();
        Conditions = context.Root.ParentsSpecialThingFilterDefs.Concat(context.Root.DescendantSpecialThingFilterDefs)
            .Distinct()
            .Where(def => def.configurable && !hidden.Contains(def) &&
                          (Parent == null || Parent.Allows(def) && !Parent.hiddenSpecialFilters.Contains(def)))
            .ToList();
    }

    // A storage that isn't open, with what its tab would list
    public static FilterModel For(
        StorageSettings settings
    )
    {
        var parent = settings.owner?.GetParentStoreSettings()?.filter;
        var model = new FilterModel(new FilterContext
        {
            Filter = settings.filter,
            Parent = parent,
            HiddenFilters = ModsConfig.IdeologyActive
                ? new[]
                {
                    SpecialThingFilterDefOf.AllowVegetarian, SpecialThingFilterDefOf.AllowCarnivore,
                    SpecialThingFilterDefOf.AllowCannibal, SpecialThingFilterDefOf.AllowInsectMeat
                }
                : null,
            HitPoints = parent == null || parent.allowedHitPointsConfigurable,
            Quality = parent == null || parent.allowedQualitiesConfigurable
        });
        model.Refresh();
        return model;
    }

    public bool Fits(
        FilterContext context
    ) => Filter == context.Filter && Parent == context.Parent && rootDef == context.Root && SameCategories(beside, context.Beside) &&
         Time.realtimeSinceStartup - builtAt < RebuildSeconds;

    public void MarkDirty() => dirty = true;

    public bool Blocked(
        ThingDef def
    ) => blocked.Contains(def);

    public IEnumerable<ThingDef> Unblocked(
        IEnumerable<ThingDef> defs
    ) => blocked.Count == 0 ? defs : defs.Where(def => !blocked.Contains(def));

    public CategoryNode Find(
        ThingCategoryDef def
    ) => def == null ? null : Root.ThisAndDescendants().FirstOrDefault(node => node.Def == def);

    /// <summary>The conditions that can apply to an item in the category.</summary>
    public List<SpecialThingFilterDef> ConditionsFor(
        CategoryNode node
    )
    {
        if (!relevant.TryGetValue(node, out var list))
            relevant[node] = list = Conditions.Where(condition => node.All.Any(def => ConditionRules.CanApply(condition, def))).ToList();
        // One that's off always shows, to be turned on again
        return list.Where(condition => !Filter.Allows(condition) || !ConditionRules.PointlessAlone(condition, list)).ToList();
    }

    public void Refresh()
    {
        if (!dirty && Time.realtimeSinceStartup - countedAt < RecountSeconds)
            return;

        dirty = false;
        Counted = ++counts;
        countedAt = Time.realtimeSinceStartup;
        if (off == null || !off.SequenceEqual(Filter.disallowedSpecialFilters))
        {
            off = Filter.disallowedSpecialFilters.ToList();
            blocked.Clear();
            if (off.Count > 0)
                blocked.UnionWith(Root.All.Where(def => ConditionRules.RulesOut(off, def)));
            Version++;
        }

        foreach (var node in Root.ThisAndDescendants())
        {
            node.Usable = node.All.Count(def => !blocked.Contains(def));
            node.Allowed = node.All.Count(def => !blocked.Contains(def) && Filter.Allows(def));
        }

        AcceptsNothing = Root.Allowed == 0 && blocked.Any(Filter.Allows);
        Summary = FilterSummary.Describe(this);
    }

    /// <summary>The labels of the turned off conditions that rule an item out.</summary>
    public string BlockedBy() => off == null
        ? ""
        : off.Where(condition => blocked.Any(def => ConditionRules.CanApply(condition, def)))
            .Select(ConditionRules.ShortLabel).Distinct().ToCommaList();

    private static bool SameCategories(
        List<ThingCategoryDef> a,
        List<ThingCategoryDef> b
    ) => a == null || b == null ? a == b : a.SequenceEqual(b);

    // The panel's own tree and the ones beside it, under a root of no category
    private CategoryNode BuildAll()
    {
        var root = new CategoryNode();
        AddChild(root, Build(rootDef, root, 1, Parent));
        foreach (var def in beside)
            AddChild(root, Build(def, root, 1, null));
        return root;
    }

    private static void AddChild(
        CategoryNode node,
        CategoryNode child
    )
    {
        if (child.All.Count == 0)
            return;
        node.Children.Add(child);
        node.All.UnionWith(child.All);
    }

    private CategoryNode Build(
        ThingCategoryDef def,
        CategoryNode parent,
        int depth,
        ThingFilter limit
    )
    {
        var node = new CategoryNode { Def = def, Parent = parent, Depth = depth };
        foreach (var item in (IEnumerable<ThingDef>)def.SortedChildThingDefs ?? def.childThingDefs)
        {
            if (!Visible(item, limit))
                continue;
            (Undiscovered(item) ? node.Undiscovered : node.Items).Add(item);
            node.All.Add(item);
        }

        foreach (var childDef in def.childCategories)
        {
            AddChild(node, Build(childDef, node, depth + 1, limit));
        }

        return node;
    }

    // The mod settings of some mods show the panel with no game loaded
    private static bool Undiscovered(
        ThingDef def
    ) => Current.Game != null && Verse.Find.HiddenItemsManager.Hidden(def);

    // As Listing_TreeThingFilter.Visible(ThingDef)
    private bool Visible(
        ThingDef def,
        ThingFilter limit
    ) => def.PlayerAcquirable && def.virtualDefParent == null && !hiddenDefs.Contains(def) &&
         (limit == null || limit.Allows(def) && !limit.IsAlwaysDisallowedDueToSpecialFilters(def));
}
