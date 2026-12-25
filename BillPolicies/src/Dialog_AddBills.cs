using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

// Every production bill on the player's maps, by workbench, each with a checkbox for whether it's under the policy.
// A bench's own checkbox puts all its listed bills on or off it. Changes apply at once.
public class Dialog_AddBills : Window
{
    private const float RowHeight = 26f;
    private readonly CraftingPolicy policy;
    private readonly QuickSearchWidget search = new();
    private Vector2 scroll;
    private bool onlyWithoutPolicy;

    public Dialog_AddBills(
        CraftingPolicy policy
    )
    {
        this.policy = policy;
        doCloseX = true;
        doCloseButton = true;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = true;
        forcePause = true;
    }

    public override Vector2 InitialSize => new(620f, 680f);

    private static CraftingPolicies Policies => CraftingPolicies.Instance;

    // Each player workbench with production bills, grouped by map when there's more than one
    public static List<(Map map, Thing bench, List<Bill_Production> bills)> Benches()
    {
        var result = new List<(Map, Thing, List<Bill_Production>)>();
        foreach (var map in Find.Maps)
        {
            foreach (var building in map.listerBuildings.allBuildingsColonist.OrderBy(building => building.LabelShort))
            {
                if (building is not IBillGiver giver || giver.BillStack == null)
                    continue;
                var bills = giver.BillStack.Bills.OfType<Bill_Production>().Where(CraftingPolicies.IsLive).ToList();
                if (bills.Count > 0)
                    result.Add((map, building, bills));
            }
        }

        return result;
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 34f), "Ordo_BillPolicies_AddBillsTitle".Translate(policy.label));
        var y = inRect.y + 38f;
        search.OnGUI(new Rect(inRect.x, y, inRect.width * 0.5f, 24f));
        // The search box leaves the font tiny
        Text.Font = GameFont.Small;
        var onlyRect = new Rect(inRect.x + inRect.width * 0.5f + 10f, y, inRect.width * 0.5f - 10f, 24f);
        Widgets.CheckboxLabeled(onlyRect, "Ordo_BillPolicies_OnlyWithoutPolicy".Translate(), ref onlyWithoutPolicy);
        y += 30f;

        var groups = Benches()
            .Select(group => (group.map, group.bench, bills: group.bills.Where(Matches).ToList()))
            .Where(group => group.bills.Count > 0)
            .ToList();
        var maps = groups.Select(group => group.map).Distinct().Count();
        var outRect = new Rect(inRect.x, y, inRect.width, inRect.yMax - y - CloseButSize.y - 10f);
        Widgets.DrawMenuSection(outRect);
        outRect = outRect.ContractedBy(4f);
        if (groups.Count == 0)
        {
            using (new TextBlock(TextAnchor.MiddleCenter, ColoredText.SubtleGrayColor))
                Widgets.Label(outRect, "Ordo_BillPolicies_NoBillsFound".Translate());
            return;
        }

        var height = groups.Sum(group => (group.bills.Count + 1) * RowHeight + 6f);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, height);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        var rowY = 0f;
        foreach (var (map, bench, bills) in groups)
        {
            var header = new Rect(0f, rowY, viewRect.width, RowHeight);
            Widgets.DrawLightHighlight(header);
            var allOn = bills.All(bill => Policies.PolicyOf(bill) == policy);
            var on = allOn;
            var label = bench.LabelShortCap + (maps > 1 && map.Parent != null ? "  " + map.Parent.LabelCap.Colorize(ColoredText.SubtleGrayColor) : "");
            using (new TextBlock(GameFont.Small))
                Widgets.CheckboxLabeled(header.ContractedBy(2f, 0f), label, ref on);
            if (on != allOn)
            {
                foreach (var bill in bills)
                    Policies.Assign(bill, on ? policy : Policies.PolicyOf(bill) == policy ? null : Policies.PolicyOf(bill));
            }

            rowY += RowHeight;
            foreach (var bill in bills)
            {
                var row = new Rect(20f, rowY, viewRect.width - 20f, RowHeight);
                Widgets.DrawHighlightIfMouseover(row);
                Widgets.DefIcon(new Rect(row.x, row.y + 1f, RowHeight - 2f, RowHeight - 2f), bill.recipe);
                var current = Policies.PolicyOf(bill);
                var billOn = current == policy;
                var billLabel = bill.LabelCap.ToString();
                if (current != null && current != policy)
                    billLabel += "  " + "Ordo_BillPolicies_CurrentPolicy".Translate(current.label).Colorize(ColoredText.SubtleGrayColor);
                var before = billOn;
                Widgets.CheckboxLabeled(new Rect(row.x + RowHeight + 4f, row.y, row.width - RowHeight - 6f, RowHeight), billLabel, ref billOn);
                if (billOn != before)
                    Policies.Assign(bill, billOn ? policy : null);
                rowY += RowHeight;
            }

            rowY += 6f;
        }

        Widgets.EndScrollView();
    }

    private bool Matches(
        Bill_Production bill
    )
    {
        var current = Policies.PolicyOf(bill);
        if (onlyWithoutPolicy && current != null && current != policy)
            return false;
        if (!search.filter.Active)
            return true;
        return search.filter.Matches(bill.LabelCap) || bill.billStack.billGiver is Thing bench && search.filter.Matches(bench.LabelShortCap);
    }
}
