using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Defaults;
using Defaults.WorkbenchBills;
using NiceBillTab;
using Ordo.BillPolicies;
using RimWorld;
using UnityEngine;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.BillThings;

public enum DefaultState
{
    Same,
    Differs,
    // The bench has no bill for the default
    NoBill,
    // The bill isn't one of the defaults
    NoDefault,
}

// A default bill beside the bench's bill for it. One of the two may be missing.
public class DefaultRow
{
    public BillTemplate Default;
    // The list Default is in
    public WorkbenchBillStore Store;
    public Bill_Production Bill;
    public List<string> Differences = new();

    public DefaultState State => Default == null ? DefaultState.NoDefault
        : Bill == null ? DefaultState.NoBill
        : Differences.Count > 0 ? DefaultState.Differs : DefaultState.Same;
}

// The bills 1trickPwnyta's Defaults gives each new workbench, compared with a bench's own, and made from them. Every method
// naming that mod's types is NoInlining and runs only while it's active, and no lambda here takes one: C# keeps such a lambda in
// a static field, which dev mode reads (see Conventions in the repo's README).
public static class DefaultBills
{
    private const float MaxAge = 1f;

    private static bool? active;
    private static readonly Dictionary<ThingDef, HashSet<ThingDef>> benchGroups = new();
    private static (Building_WorkTable bench, int bills, float time, List<DefaultRow> rows) last;

    public static bool Active => active ??= ModsConfig.IsActive("defaults.1trickPwnyta");

    public static bool Shown => Active && BillThingsMod.Settings.defaultBills;

    // The comparison as of the last second, for drawing
    public static List<DefaultRow> RowsOf(
        Building_WorkTable bench
    )
    {
        var now = Time.realtimeSinceStartup;
        if (last.bench != bench || last.bills != bench.BillStack.Count || now - last.time > MaxAge)
            last = (bench, bench.BillStack.Count, now, Compare(bench));
        return last.rows;
    }

    public static void Forget() => last = default;

    // The benches that share a list: those with the same recipes, as Defaults groups them
    public static HashSet<ThingDef> GroupOf(
        ThingDef bench
    )
    {
        if (benchGroups.TryGetValue(bench, out var group))
            return group;
        var recipes = bench.AllRecipes.ToHashSet();
        group = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => typeof(Building_WorkTable).IsAssignableFrom(def.thingClass) && recipes.SetEquals(def.AllRecipes)).ToHashSet();
        return benchGroups[bench] = group;
    }

    // The defaults in their order, then the bills that aren't one
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<DefaultRow> Compare(
        Building_WorkTable bench
    )
    {
        var rows = new List<DefaultRow>();
        foreach (var store in Settings.Get<List<WorkbenchBillStore>>(Settings.WORKBENCH_BILLS))
        {
            if (!store.workbenchGroup.Contains(bench.def))
                continue;
            foreach (var template in store.bills)
                rows.Add(new DefaultRow { Default = template, Store = store });
        }

        // A bench can have several bills of a recipe: the same ones are paired first, then those of the same name, then the rest
        var bills = bench.BillStack.Bills.OfType<Bill_Production>().ToList();
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var row in rows)
            {
                if (row.Bill != null)
                    continue;
                for (var i = 0; i < bills.Count; i++)
                {
                    if (bills[i].recipe != row.Default.recipe || pass == 1 && bills[i].RenamableLabel != row.Default.name)
                        continue;
                    var differences = Differences(row.Default, bills[i]);
                    if (pass == 0 && differences.Count > 0)
                        continue;
                    row.Bill = bills[i];
                    row.Differences = differences;
                    bills.RemoveAt(i);
                    break;
                }
            }
        }

        foreach (var bill in bills)
            rows.Add(new DefaultRow { Bill = bill });
        return rows;
    }

    // What updating the default from the bill would change. Settings that do nothing in the bill's repeat mode are left out.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<string> Differences(
        BillTemplate old,
        Bill_Production bill
    )
    {
        var now = From(bill, old);
        var found = new List<string>();
        Note("Ordo_BillThings_Default_Name", old.name, now.name);
        Field(PolicyField.RepeatMode, old.repeatMode.LabelCap, now.repeatMode.LabelCap);
        if (now.repeatMode == BillRepeatModeDefOf.RepeatCount)
            Field(PolicyField.RepeatCount, old.repeatCount, now.repeatCount);
        else if (now.repeatMode != BillRepeatModeDefOf.Forever)
        {
            Field(PolicyField.TargetCount, old.targetCount, now.targetCount);
            Field(PolicyField.PauseWhenSatisfied, YesNo(old.pauseWhenSatisfied), YesNo(now.pauseWhenSatisfied));
            if (now.pauseWhenSatisfied)
                Field(PolicyField.UnpauseWhenYouHave, old.unpauseWhenYouHave, now.unpauseWhenYouHave);
            Field(PolicyField.CountEquipped, YesNo(old.includeEquipped), YesNo(now.includeEquipped));
            Field(PolicyField.CountTainted, YesNo(old.includeTainted), YesNo(now.includeTainted));
            Field(PolicyField.HitPoints, Percents(old.hpRange), Percents(now.hpRange));
            Field(PolicyField.Quality, Qualities(old.qualityRange), Qualities(now.qualityRange));
            Note("LimitToAllowedStuff", YesNo(old.limitToAllowedStuff), YesNo(now.limitToAllowedStuff));
            Field(PolicyField.CountAway, YesNo(old.betterWorkbenchOptions.CountWhenAway), YesNo(now.betterWorkbenchOptions.CountWhenAway));
            Changed("Ordo_BillThings_Default_CountItems", now.betterWorkbenchOptions.CountAdditionalItems.Except(old.betterWorkbenchOptions.CountAdditionalItems),
                old.betterWorkbenchOptions.CountAdditionalItems.Except(now.betterWorkbenchOptions.CountAdditionalItems));
        }

        Field(PolicyField.StoreMode, old.storeMode.LabelCap, now.storeMode.LabelCap);
        Field(PolicyField.Worker, Worker(old), Worker(now));
        Field(PolicyField.SkillRange, old.allowedSkillRange.ToString(), now.allowedSkillRange.ToString());
        Field(PolicyField.IngredientRadius, Radius(old.ingredientSearchRadius), Radius(now.ingredientSearchRadius));

        // Only what the recipe can use: the filters may differ in the rest, and it changes nothing
        var usable = bill.recipe.fixedIngredientFilter;
        var (oldFilter, newFilter) = (old.ingredientFilter, now.ingredientFilter);
        Changed("Ordo_BillThings_Default_Ingredients", newFilter.AllowedThingDefs.Where(def => usable.Allows(def) && !oldFilter.Allows(def)),
            oldFilter.AllowedThingDefs.Where(def => usable.Allows(def) && !newFilter.Allows(def)));
        foreach (var special in Defaults.WorkbenchBills.BillUtility.GetAllSpecialThingFilterDefs(bill.recipe))
        {
            if (special.configurable)
                Note(special.LabelCap, YesNo(oldFilter.Allows(special)), YesNo(newFilter.Allows(special)));
        }

        Note("Ordo_BillThings_Default_IngredientHitPoints", Percents(oldFilter.AllowedHitPointsPercents), Percents(newFilter.AllowedHitPointsPercents));
        Note("Ordo_BillThings_Default_IngredientQuality", Qualities(oldFilter.AllowedQualityLevels), Qualities(newFilter.AllowedQualityLevels));
        return found;

        void Field(
            PolicyField field,
            object before,
            object after
        ) => Note("Ordo_BillThings_Field_" + field, before, after);

        void Note(
            string label,
            object before,
            object after
        )
        {
            var (from, to) = (before.ToString(), after.ToString());
            if (from != to)
                found.Add("Ordo_BillThings_Default_Difference".Translate(label.CanTranslate() ? label.Translate().ToString() : label, from, to));
        }

        void Changed(
            string label,
            IEnumerable<ThingDef> added,
            IEnumerable<ThingDef> removed
        )
        {
            var changes = added.Select(def => "+" + def.label).Concat(removed.Select(def => "-" + def.label)).ToList();
            if (changes.Count == 0)
                return;
            var text = changes.Take(5).ToCommaList();
            if (changes.Count > 5)
                text += " " + "Ordo_BillThings_Default_More".Translate(changes.Count - 5);
            found.Add(label.Translate() + ": " + text);
        }
    }

    private static string YesNo(
        bool value
    ) => (value ? "Yes" : "No").Translate();

    private static string Percents(
        FloatRange range
    ) => range.min.ToStringPercent() + " - " + range.max.ToStringPercent();

    private static string Qualities(
        QualityRange range
    ) => range.min.GetLabel() + " - " + range.max.GetLabel();

    private static string Radius(
        float radius
    ) => radius >= Bill.MaxIngredientSearchRadius ? "Unlimited".TranslateSimple() : radius.ToString("F0");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Worker(
        BillTemplate template
    ) => (template.slavesOnly ? "AnySlave" : template.mechsOnly ? "AnyMech" : template.nonMechsOnly ? "AnyNonMech" : "AnyWorker").Translate();

    // The bill as a default, in place of old when there is one
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static BillTemplate From(
        Bill_Production bill,
        BillTemplate old
    )
    {
        var template = BillTemplate.FromBill(bill);
        // The count goes down as the bill is worked on, so a lower one isn't a choice
        template.repeatCount = Mathf.Max(template.repeatCount, old is { } && old.repeatMode == BillRepeatModeDefOf.RepeatCount ? old.repeatCount : 1);
        if (old == null)
            return template;
        // Both belong to the default alone: whether new benches get it, and whether it takes ingredients from mods added later
        template.use = old.use;
        template.locked = old.locked;
        return template;
    }

    // Makes the row's bill its default, or a new one. Changes stay in memory until Save.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Update(
        DefaultRow row,
        Building_WorkTable bench
    )
    {
        var template = From(row.Bill, row.Default);
        if (row.Default == null)
        {
            row.Store = WorkbenchBillStore.Get(GroupOf(bench.def));
            row.Store.bills.Add(template);
        }
        else
            row.Store.bills[row.Store.bills.IndexOf(row.Default)] = template;
        row.Default = template;
        row.Differences.Clear();
        Forget();
    }

    // Updates the defaults that differ and adds the bills that aren't one. Defaults the bench has no bill for stay.
    public static int UpdateAll(
        Building_WorkTable bench
    )
    {
        var rows = Compare(bench).Where(row => row.State is DefaultState.Differs or DefaultState.NoDefault).ToList();
        foreach (var row in rows)
            Update(row, bench);
        return rows.Count;
    }

    // The bench's bills, in their order, and nothing else
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Replace(
        Building_WorkTable bench
    )
    {
        var rows = Compare(bench);
        var queue = rows.Where(row => row.Bill != null).OrderBy(row => bench.BillStack.IndexOf(row.Bill)).ToList();
        var templates = new List<BillTemplate>();
        foreach (var row in queue)
            templates.Add(From(row.Bill, row.Default));
        foreach (var row in rows)
            row.Store?.bills.Remove(row.Default);
        WorkbenchBillStore.Get(GroupOf(bench.def)).bills.AddRange(templates);
        Forget();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Remove(
        DefaultRow row
    )
    {
        row.Store.bills.Remove(row.Default);
        Forget();
    }

    public static bool CanAddBill(
        Building_WorkTable bench
    ) => bench.BillStack.Count < BillStack.MaxCount || !Limited();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Limited() => Settings.GetValue<bool>(Settings.LIMIT_BILLS_TO_15);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void AddBill(
        DefaultRow row,
        Building_WorkTable bench
    )
    {
        bench.BillStack.AddBill(row.Default.ToBill());
        TabBillsDrawer.shouldRefreshFilter = true;
        Forget();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void OpenEditor(
        DefaultRow row
    ) => Find.WindowStack.Add(new Dialog_Bill(row.Default));

    // Defaults' own list, where they can be put in another order
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void OpenOwnList(
        Building_WorkTable bench
    ) => Find.WindowStack.Add(new Dialog_BillMaker(GroupOf(bench.def)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Save() => DefaultsMod.SaveSettings();

    // ---- For drawing a row, without naming the types in the window ----

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string Label(
        DefaultRow row
    ) => row.Default == null ? row.Bill.LabelCap : row.Default.name.CapitalizeFirst();

    public static RecipeDef Recipe(
        DefaultRow row
    ) => row.Bill?.recipe ?? RecipeOfDefault(row);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RecipeDef RecipeOfDefault(
        DefaultRow row
    ) => row.Default.recipe;

    // Such as "Do until you have X: 10", for the default, or the bill when there's none
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string Amount(
        DefaultRow row
    )
    {
        var mode = row.Default == null ? row.Bill.repeatMode : row.Default.repeatMode;
        if (mode == BillRepeatModeDefOf.Forever)
            return mode.LabelCap;
        if (mode == BillRepeatModeDefOf.RepeatCount)
            return (row.Default == null ? row.Bill.repeatCount : row.Default.repeatCount) + "x";
        return mode.LabelCap + ": " + (row.Default == null ? row.Bill.targetCount : row.Default.targetCount);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Used(
        DefaultRow row
    ) => row.Default.use;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SetUsed(
        DefaultRow row,
        bool used
    ) => row.Default.use = used;
}
