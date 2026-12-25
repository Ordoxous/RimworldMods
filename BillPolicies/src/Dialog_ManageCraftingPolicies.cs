using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

// The vanilla policy manager, as for apparel and drugs, with three pages for the selected policy: its settings (each
// value editable here, and shared or per bill), the bills that use it (with any that can't take a setting flagged),
// and which new bills it's given to. Vanilla's "make default" button opens the last page.
public class Dialog_ManageCraftingPolicies : Dialog_ManagePolicies<CraftingPolicy>
{
    public enum Page
    {
        Settings,
        Bills,
        NewBills,
    }

    private const float RowHeight = 28f;
    private const float SharedWidth = 64f;
    private const float WarningWidth = 22f;
    private static readonly Color WarningColor = new(1f, 0.7f, 0.3f);

    public Page page = Page.Settings;
    private Vector2 settingsScroll;
    private Vector2 billScroll;
    private Vector2 newBillScroll;
    private CraftingPolicy buffersFor;
    private readonly Dictionary<PolicyField, string> buffers = new();
    private readonly List<(PolicyField field, string reason)> mismatches = new();

    public Dialog_ManageCraftingPolicies(
        CraftingPolicy policy
    ) : base(policy)
    {
    }

    public override string TitleKey => "Ordo_BillPolicies_ManageTitle";

    public override string TipKey => "Ordo_BillPolicies_ManageTip";

    public override Vector2 InitialSize => new(820f, 700f);

    private static CraftingPolicies Policies => CraftingPolicies.Instance;

    public override CraftingPolicy CreateNewPolicy() => Policies.MakeNew();

    // There's no one default: scopes on the New bills page say which new bills get which policy
    public override CraftingPolicy GetDefaultPolicy() => null;

    public override void SetDefaultPolicy(
        CraftingPolicy policy
    ) => page = Page.NewBills;

    public override AcceptanceReport TryDeletePolicy(
        CraftingPolicy policy
    )
    {
        Policies.Delete(policy);
        return AcceptanceReport.WasAccepted;
    }

    public override List<CraftingPolicy> GetPolicies() => Policies.All;

    public override void DoContentsRect(
        Rect rect
    )
    {
        var policy = SelectedPolicy;
        if (buffersFor != policy)
        {
            buffers.Clear();
            buffersFor = policy;
        }

        var pageRect = rect;
        pageRect.yMin += TabDrawer.TabHeight + 4f;
        var tabs = new List<TabRecord>
        {
            new("Ordo_BillPolicies_PageSettings".Translate(), () => page = Page.Settings, page == Page.Settings),
            new("Ordo_BillPolicies_PageBills".Translate(policy.bills.Count(CraftingPolicies.IsLive)), () => page = Page.Bills, page == Page.Bills),
            new("Ordo_BillPolicies_PageNewBills".Translate(), () => page = Page.NewBills, page == Page.NewBills),
        };
        Widgets.DrawMenuSection(pageRect);
        TabDrawer.DrawTabs(pageRect, tabs);
        var inner = pageRect.ContractedBy(8f);
        switch (page)
        {
            case Page.Settings: DoSettingsPage(inner, policy); break;
            case Page.Bills: DoBillsPage(inner, policy); break;
            case Page.NewBills: DoNewBillsPage(inner, policy); break;
        }
    }

    // Settings: name, editor and shared switch for each field, and the library buttons at the top
    private void DoSettingsPage(
        Rect rect,
        CraftingPolicy policy
    )
    {
        var toolbar = new Rect(rect.x, rect.y, rect.width, 28f);
        var fromLibrary = new Rect(toolbar.xMax - 170f, toolbar.y, 170f, 28f);
        var toLibrary = new Rect(fromLibrary.x - 174f, toolbar.y, 170f, 28f);
        if (Widgets.ButtonText(toLibrary, "Ordo_BillPolicies_SaveToLibrary".Translate()))
        {
            BillPoliciesMod.Settings.Save(policy);
            Messages.Message("Ordo_BillPolicies_SavedToLibrary".Translate(policy.label), MessageTypeDefOf.TaskCompletion, false);
        }

        TooltipHandler.TipRegion(toLibrary, "Ordo_BillPolicies_SaveToLibraryTip".Translate());
        if (Widgets.ButtonText(fromLibrary, "Ordo_BillPolicies_AddFromLibrary".Translate()))
            Find.WindowStack.Add(new FloatMenu(LibraryOptions()));
        TooltipHandler.TipRegion(fromLibrary, "Ordo_BillPolicies_AddFromLibraryTip".Translate());

        var y = toolbar.yMax + 6f;
        var labelWidth = rect.width * 0.3f;
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
        {
            Widgets.Label(new Rect(rect.x, y, labelWidth, 24f), "Ordo_BillPolicies_SettingHeader".Translate());
            Widgets.Label(new Rect(rect.x + labelWidth, y, rect.width - labelWidth - SharedWidth, 24f), "Ordo_BillPolicies_ValueHeader".Translate());
            using (new TextBlock(TextAnchor.MiddleCenter))
                Widgets.Label(new Rect(rect.xMax - SharedWidth - 16f, y, SharedWidth, 24f), "Ordo_BillPolicies_SharedHeader".Translate());
        }

        y += 24f;
        Widgets.DrawLineHorizontal(rect.x, y, rect.width);
        y += 2f;
        var fields = BillSettings.AllFields.Where(BillSettings.Exists).ToList();
        var outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, fields.Count * RowHeight);
        Widgets.BeginScrollView(outRect, ref settingsScroll, viewRect);
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var row = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);
            var shared = policy.Shares(field);
            using (new TextBlock(TextAnchor.MiddleLeft))
                Widgets.Label(new Rect(row.x + 6f, row.y, labelWidth - 6f, RowHeight), ("Ordo_BillPolicies_Field_" + field).Translate());
            var labelRect = new Rect(row.x, row.y, labelWidth, RowHeight);
            TooltipHandler.TipRegion(labelRect, ("Ordo_BillPolicies_FieldTip_" + field).Translate());

            var valueRect = new Rect(row.x + labelWidth, row.y + 1f, row.width - labelWidth - SharedWidth - 8f, RowHeight - 2f);
            if (shared)
            {
                if (PolicyEditors.Draw(valueRect, policy, field, buffers))
                    Policies.SetValue(policy, field);
            }
            else
            {
                using (new TextBlock(TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
                    Widgets.Label(valueRect, "Ordo_BillPolicies_PerBill".Translate());
            }

            var before = shared;
            var sharedRect = new Rect(row.xMax - SharedWidth + (SharedWidth - 24f) / 2f, row.y + 2f, 24f, 24f);
            Widgets.Checkbox(sharedRect.position, ref shared);
            TooltipHandler.TipRegion(sharedRect, (shared ? "Ordo_BillPolicies_SharedTip" : "Ordo_BillPolicies_PerBillTip").Translate());
            if (shared != before)
            {
                Policies.SetShared(policy, field, shared);
                buffers.Remove(field);
            }
        }

        Widgets.EndScrollView();
    }

    private List<FloatMenuOption> LibraryOptions()
    {
        var library = BillPoliciesMod.Settings.library;
        if (library.Count == 0)
            return new List<FloatMenuOption> { new("Ordo_BillPolicies_LibraryEmpty".Translate(), null) };
        return library.Select(entry => new FloatMenuOption(entry.label, () => SelectedPolicy = Policies.AddFromLibrary(entry))).ToList();
    }

    // Bills: each bill under the policy, flagged when a shared setting can't go on it, with the bulk picker on top
    private void DoBillsPage(
        Rect rect,
        CraftingPolicy policy
    )
    {
        var addRect = new Rect(rect.x, rect.y, 170f, 28f);
        if (Widgets.ButtonText(addRect, "Ordo_BillPolicies_AddBills".Translate()))
            Find.WindowStack.Add(new Dialog_AddBills(policy));
        TooltipHandler.TipRegion(addRect, "Ordo_BillPolicies_AddBillsTip".Translate());
        var reapplyRect = new Rect(addRect.xMax + 4f, rect.y, 170f, 28f);
        if (Widgets.ButtonText(reapplyRect, "Ordo_BillPolicies_ReapplyAll".Translate()))
        {
            foreach (var bill in policy.bills.Where(CraftingPolicies.IsLive).ToList())
                Policies.Reapply(bill);
        }

        TooltipHandler.TipRegion(reapplyRect, "Ordo_BillPolicies_ReapplyTip".Translate());

        var bills = policy.bills.Where(CraftingPolicies.IsLive).ToList();
        var outRect = new Rect(rect.x, addRect.yMax + 8f, rect.width, rect.yMax - addRect.yMax - 8f);
        if (bills.Count == 0)
        {
            using (new TextBlock(TextAnchor.UpperCenter, ColoredText.SubtleGrayColor))
                Widgets.Label(outRect, "Ordo_BillPolicies_NoBills".Translate());
            return;
        }

        const float billRow = 26f;
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, bills.Count * billRow);
        Widgets.BeginScrollView(outRect, ref billScroll, viewRect);
        for (var i = 0; i < bills.Count; i++)
            DoBillRow(new Rect(0f, i * billRow, viewRect.width, billRow), bills[i], i);
        Widgets.EndScrollView();
    }

    private void DoBillRow(
        Rect row,
        Bill_Production bill,
        int index
    )
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(row);
        Widgets.DrawHighlightIfMouseover(row);
        Widgets.DefIcon(new Rect(row.x + 2f, row.y + 1f, row.height - 2f, row.height - 2f), bill.recipe);
        var removeRect = new Rect(row.xMax - row.height, row.y + 1f, row.height - 2f, row.height - 2f);
        Policies.Mismatches(bill, mismatches);
        var right = removeRect.x - 4f;
        if (mismatches.Count > 0)
        {
            // Re-applying helps only a setting that can go on the bill and just differs
            var policy = Policies.PolicyOf(bill);
            if (mismatches.Any(entry => policy.settings.CanApply(bill, entry.field, out _)))
            {
                var reapply = new Rect(right - 80f, row.y + 1f, 80f, row.height - 2f);
                if (Widgets.ButtonText(reapply, "Ordo_BillPolicies_Reapply".Translate()))
                    Policies.Reapply(bill);
                TooltipHandler.TipRegion(reapply, "Ordo_BillPolicies_ReapplyTip".Translate());
                right = reapply.x - 4f;
            }

            var warning = new Rect(right - WarningWidth, row.y, WarningWidth, row.height);
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter, WarningColor))
                Widgets.Label(warning, "(!)");
            TooltipHandler.TipRegion(warning, MismatchTip(mismatches));
            right = warning.x - 4f;
        }

        var labelRect = new Rect(row.x + row.height + 6f, row.y, right - row.x - row.height - 6f, row.height);
        var giver = bill.billStack.billGiver as Thing;
        var where = giver == null ? "" : giver.LabelShortCap + (giver.MapHeld != null && giver.MapHeld != Find.CurrentMap
            ? ", " + giver.MapHeld.Parent?.LabelCap
            : "");
        using (new TextBlock(TextAnchor.MiddleLeft))
            Widgets.LabelEllipses(labelRect, bill.LabelCap + (where.NullOrEmpty() ? "" : "  " + where.Colorize(ColoredText.SubtleGrayColor)));
        TooltipHandler.TipRegion(labelRect, "Ordo_BillPolicies_BillRowTip".Translate());
        if (Widgets.ButtonInvisible(labelRect) && giver != null)
        {
            Close();
            if (giver.MapHeld != null && giver.Spawned)
                CameraJumper.TryJumpAndSelect(giver);
            Find.WindowStack.Add(new Dialog_BillConfig(bill, giver.PositionHeld));
        }

        if (Widgets.ButtonImage(removeRect, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
            Policies.Assign(bill, null);
        TooltipHandler.TipRegion(removeRect, "Ordo_BillPolicies_RemoveBillTip".Translate());
    }

    public static string MismatchTip(
        List<(PolicyField field, string reason)> mismatches
    ) => "Ordo_BillPolicies_MismatchTip".Translate() + "\n\n" + string.Join("\n",
        mismatches.Select(entry => "- " + ("Ordo_BillPolicies_Field_" + entry.field).Translate() + ": " + entry.reason));

    // New bills: the scopes this policy owns. A scope another policy owns can be taken from it.
    private void DoNewBillsPage(
        Rect rect,
        CraftingPolicy policy
    )
    {
        var intro = "Ordo_BillPolicies_NewBillsIntro".Translate();
        var introHeight = Text.CalcHeight(intro, rect.width);
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, introHeight), intro);

        var scopes = new List<(string header, string scope)> { (null, NewBillScope.Any) };
        foreach (var kind in (ProductKind[])System.Enum.GetValues(typeof(ProductKind)))
            scopes.Add(("Ordo_BillPolicies_ByProduct".Translate(), NewBillScope.ForKind(kind)));
        foreach (var bench in Benches(policy))
            scopes.Add(("Ordo_BillPolicies_ByBench".Translate(), NewBillScope.ForBench(bench)));

        var outRect = new Rect(rect.x, rect.y + introHeight + 6f, rect.width, rect.yMax - rect.y - introHeight - 6f);
        var headers = scopes.Select(entry => entry.header).Distinct().Count(header => header != null);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, scopes.Count * 26f + headers * 30f);
        Widgets.BeginScrollView(outRect, ref newBillScroll, viewRect);
        var y = 0f;
        string lastHeader = null;
        foreach (var (header, scope) in scopes)
        {
            if (header != null && header != lastHeader)
            {
                y += 6f;
                using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
                    Widgets.Label(new Rect(0f, y, viewRect.width, 24f), header);
                y += 24f;
                lastHeader = header;
            }

            var row = new Rect(0f, y, viewRect.width, 26f);
            var owner = Policies.ScopeOwner(scope);
            var on = owner == policy;
            var label = NewBillScope.Label(scope);
            if (owner != null && owner != policy)
                label += "  " + "Ordo_BillPolicies_ScopeOwner".Translate(owner.label).Colorize(ColoredText.SubtleGrayColor);
            var before = on;
            Widgets.CheckboxLabeled(row, label, ref on);
            if (on != before)
                Policies.SetScope(policy, scope, on);
            y += 26f;
        }

        Widgets.EndScrollView();
    }

    // Workbenches the colony has, and any this policy already names
    private static IEnumerable<ThingDef> Benches(
        CraftingPolicy policy
    )
    {
        var benches = new HashSet<ThingDef>();
        foreach (var map in Find.Maps)
        {
            foreach (var building in map.listerBuildings.allBuildingsColonist)
            {
                if (building is IBillGiver && building.def.AllRecipes.Any(recipe => recipe.ProducedThingDef != null || recipe.products.Count > 0))
                    benches.Add(building.def);
            }
        }

        foreach (var scope in policy.newBills.Where(scope => scope.StartsWith("bench:")))
        {
            var def = DefDatabase<ThingDef>.GetNamedSilentFail(scope.Substring(6));
            if (def != null)
                benches.Add(def);
        }

        return benches.OrderBy(def => def.label);
    }
}
