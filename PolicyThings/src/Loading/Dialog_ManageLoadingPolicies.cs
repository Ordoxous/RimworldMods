using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

// The game's policy window, as for apparel: the item filter, with the loading options above it
public class Dialog_ManageLoadingPolicies : Dialog_ManagePolicies<LoadingPolicy>
{
    private const float RowHeight = 28f;

    private readonly ThingFilterUI.UIState filterState = new();

    public Dialog_ManageLoadingPolicies(
        LoadingPolicy policy
    ) : base(policy)
    {
    }

    public override string TitleKey => "Ordo_PolicyThings_ManageTitle";

    public override string TipKey => "Ordo_PolicyThings_ManageTip";

    public override Vector2 InitialSize => new(760f, 700f);

    private static LoadingPolicies Policies => LoadingPolicies.Instance;

    public override void PreOpen()
    {
        base.PreOpen();
        filterState.quickSearch.Reset();
    }

    // Edits reach the shuttles when the window closes, not at every click
    public override void PreClose()
    {
        base.PreClose();
        Policies.version++;
    }

    public override LoadingPolicy CreateNewPolicy() => Policies.MakeNew();

    public override LoadingPolicy GetDefaultPolicy() => Policies.forNewShuttles;

    public override void SetDefaultPolicy(
        LoadingPolicy policy
    ) => Policies.forNewShuttles = policy;

    public override AcceptanceReport TryDeletePolicy(
        LoadingPolicy policy
    )
    {
        Policies.Delete(policy);
        return AcceptanceReport.WasAccepted;
    }

    public override List<LoadingPolicy> GetPolicies() => Policies.All;

    public override void DoContentsRect(
        Rect rect
    )
    {
        var policy = SelectedPolicy;
        var row = new Rect(rect.x, rect.y, rect.width, RowHeight);
        var users = LoadingPolicies.Users(policy).Select(comp => comp.parent.LabelShortCap).ToList();
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
        {
            Widgets.LabelEllipses(row, users.Count == 0
                ? "Ordo_PolicyThings_NoUsers".Translate()
                : "Ordo_PolicyThings_Users".Translate(string.Join(", ", users)));
        }

        row.y += RowHeight;
        Widgets.CheckboxLabeled(row, "Ordo_PolicyThings_StoredOnly".Translate(), ref policy.storedOnly);
        TooltipHandler.TipRegion(row, "Ordo_PolicyThings_StoredOnlyTip".Translate());

        row.y += RowHeight;
        var forNew = Policies.forNewShuttles == policy;
        var before = forNew;
        Widgets.CheckboxLabeled(row, "Ordo_PolicyThings_ForNew".Translate(), ref forNew);
        TooltipHandler.TipRegion(row, "Ordo_PolicyThings_ForNewTip".Translate());
        if (forNew != before)
            Policies.forNewShuttles = forNew ? policy : null;

        row.y += RowHeight;
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft))
            Widgets.Label(row.LeftHalf(), "Ordo_PolicyThings_FreeMass".Translate(policy.freeMass.ToString("F0")));
        policy.freeMass = Widgets.HorizontalSlider(row.RightHalf(), policy.freeMass, 0f, LoadingPolicy.MaxFreeMass, middleAlignment: true, roundTo: 10f);
        TooltipHandler.TipRegion(row, "Ordo_PolicyThings_FreeMassTip".Translate());

        var filterRect = new Rect(rect.x, row.yMax + 8f, rect.width, rect.yMax - row.yMax - 8f);
        ThingFilterUI.DoThingFilterConfigWindow(filterRect, filterState, policy.filter, LoadingPolicies.Loadable, 1);
    }
}
