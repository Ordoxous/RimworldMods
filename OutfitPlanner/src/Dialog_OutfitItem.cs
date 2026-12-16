using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// An item's bill details, for rows too narrow to show them (720p): the minimum quality, which pieces count towards X
// (hit points, worn or not), with a button to give every item of the outfit the same
public class Dialog_OutfitItem : Window
{
    private readonly Outfit outfit;
    private readonly OutfitItem item;

    public override Vector2 InitialSize => new(420f, 210f);

    public Dialog_OutfitItem(
        Outfit outfit,
        OutfitItem item
    )
    {
        this.outfit = outfit;
        this.item = item;
        doCloseX = true;
        doCloseButton = false;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = false;
        forcePause = false;
        draggable = true;
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);
        Text.Font = GameFont.Medium;
        listing.Label(item.Thing?.LabelCap ?? item.thingDef);
        Text.Font = GameFont.Small;
        listing.Gap(6f);

        var quality = listing.GetRect(28f);
        Widgets.Label(quality.LeftHalf(), "Ordo.OutfitPlanner.MinQuality".Translate());
        if (Widgets.ButtonText(quality.RightHalf(), item.minQuality.GetLabel().CapitalizeFirst()))
        {
            QualityMenu(item);
        }

        TooltipHandler.TipRegion(quality, "Ordo.OutfitPlanner.MinQualityTip".Translate());
        listing.Gap(6f);

        var hp = listing.GetRect(28f);
        item.minHp = Widgets.HorizontalSlider(hp, item.minHp, 0f, 1f, middleAlignment: true,
            label: "Ordo.OutfitPlanner.MinHp".Translate(item.minHp.ToStringPercent()), roundTo: 0.05f);
        TooltipHandler.TipRegion(hp, "Ordo.OutfitPlanner.MinHpTip".Translate());
        listing.Gap(6f);

        listing.CheckboxLabeled("Ordo.OutfitPlanner.CountWorn".Translate(), ref item.countWorn, "Ordo.OutfitPlanner.CountWornTip".Translate());
        listing.Gap(10f);

        if (listing.ButtonText("Ordo.OutfitPlanner.ApplyToAll".Translate()))
        {
            ApplyToAll(outfit, item);
        }

        listing.End();
    }

    public static void QualityMenu(
        OutfitItem item
    )
    {
        var options = new System.Collections.Generic.List<FloatMenuOption>();
        foreach (var q in QualityUtility.AllQualityCategories)
        {
            options.Add(new FloatMenuOption(q.GetLabel().CapitalizeFirst(), () => item.minQuality = q));
        }

        Find.WindowStack.Add(new FloatMenu(options));
    }

    // Gives every item of the outfit this one's quality and counting
    public static void ApplyToAll(
        Outfit outfit,
        OutfitItem item
    )
    {
        foreach (var other in outfit.items)
        {
            other.minQuality = item.minQuality;
            other.minHp = item.minHp;
            other.countWorn = item.countWorn;
        }

        Messages.Message("Ordo.OutfitPlanner.AppliedToAll".Translate(outfit.items.Count), MessageTypeDefOf.TaskCompletion, historical: false);
    }
}
