using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.BillPolicies;

// A named set of bill settings that several bills share. Fields in perBill aren't shared: each bill keeps its own.
public class CraftingPolicy : Policy
{
    public static readonly HashSet<PolicyField> DefaultPerBill = new()
    {
        PolicyField.RepeatCount,
        PolicyField.TargetCount,
        PolicyField.UnpauseWhenYouHave,
    };

    public BillSettings settings = new();
    public HashSet<PolicyField> perBill = new(DefaultPerBill);

    // Which new bills start under this policy (see NewBillScope). Each scope belongs to at most one policy.
    public HashSet<string> newBills = new();

    // The bills that use this policy. Kept in step by CraftingPolicies; deleted bills are dropped as they're found.
    public List<Bill_Production> bills = new();

    public CraftingPolicy()
    {
    }

    public CraftingPolicy(
        int id,
        string label
    ) : base(id, label)
    {
    }

    public override string LoadKey => "Ordo_CraftingPolicy";

    public bool Shares(
        PolicyField field
    ) => BillSettings.Exists(field) && !perBill.Contains(field);

    public IEnumerable<PolicyField> SharedFields => BillSettings.AllFields.Where(Shares);

    // A copy takes the settings but not the bills, nor the new-bill scopes, which stay with the original
    public override void CopyFrom(
        Policy other
    )
    {
        if (other is not CraftingPolicy policy)
            return;
        settings.CopyFrom(policy.settings);
        perBill = new HashSet<PolicyField>(policy.perBill);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.Saving)
            bills.RemoveAll(bill => !CraftingPolicies.IsLive(bill));
        Scribe_Deep.Look(ref settings, "settings");
        var perBillList = perBill.ToList();
        Scribe_Collections.Look(ref perBillList, "perBill", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            perBill = perBillList != null ? new HashSet<PolicyField>(perBillList) : new HashSet<PolicyField>(DefaultPerBill);
        var newBillList = newBills.ToList();
        Scribe_Collections.Look(ref newBillList, "newBills", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            newBills = newBillList != null ? new HashSet<string>(newBillList) : new HashSet<string>();
        Scribe_Collections.Look(ref bills, "bills", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            settings ??= new BillSettings();
            bills ??= new List<Bill_Production>();
            bills.RemoveAll(bill => bill == null);
        }
    }
}

public enum ProductKind
{
    Apparel,
    Weapons,
    Meals,
    Drugs,
    Medicine,
    Furniture,
    Other,
}

// Which new bills a policy is given to: "any", "kind:<ProductKind>" for what the recipe makes, or "bench:<defName>"
// for the workbench it's on. A bench scope beats a kind scope, which beats "any".
public static class NewBillScope
{
    public const string Any = "any";

    public static string ForKind(
        ProductKind kind
    ) => "kind:" + kind;

    public static string ForBench(
        ThingDef bench
    ) => "bench:" + bench.defName;

    public static ProductKind KindOf(
        RecipeDef recipe
    )
    {
        var product = recipe.ProducedThingDef;
        if (product == null)
            return ProductKind.Other;
        if (product.IsApparel)
            return ProductKind.Apparel;
        if (product.IsWeapon)
            return ProductKind.Weapons;
        if (product.IsMedicine)
            return ProductKind.Medicine;
        if (product.IsDrug)
            return ProductKind.Drugs;
        if (product.IsIngestible && product.ingestible.IsMeal)
            return ProductKind.Meals;
        if (product.Minifiable || product.building != null)
            return ProductKind.Furniture;
        return ProductKind.Other;
    }

    // The scopes a new bill matches, most specific first
    public static IEnumerable<string> For(
        Bill_Production bill
    )
    {
        if (bill.billStack?.billGiver is Thing bench)
            yield return ForBench(bench.def);
        yield return ForKind(KindOf(bill.recipe));
        yield return Any;
    }

    public static string Label(
        string scope
    )
    {
        if (scope == Any)
            return "Ordo_BillPolicies_ScopeAny".Translate();
        if (scope.StartsWith("kind:"))
            return ("Ordo_BillPolicies_Kind_" + scope.Substring(5)).Translate();
        if (scope.StartsWith("bench:"))
            return DefDatabase<ThingDef>.GetNamedSilentFail(scope.Substring(6))?.LabelCap ?? scope.Substring(6);
        return scope;
    }
}
