using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>The post's animal filter, drawn as the pen marker's Animals tab draws its own.</summary>
public class ITab_GrazingPostAnimals : ITab
{
    private static readonly Vector2 WinSize = new(300f, 480f);

    private readonly ThingFilterUI.UIState filterState = new();

    public ITab_GrazingPostAnimals()
    {
        size = WinSize;
        labelKey = "Ordo_AnimalGrazing_TabAnimals";
    }

    private CompGrazingPost SelectedPost => SelThing?.TryGetComp<CompGrazingPost>();

    public override bool IsVisible => SelectedPost != null;

    public override void OnOpen()
    {
        base.OnOpen();
        filterState.quickSearch.Reset();
    }

    public override void FillTab()
    {
        var post = SelectedPost;
        if (post == null)
            return;
        new Rect(0f, 0f, WinSize.x, WinSize.y).ContractedBy(10f).SplitHorizontally(18f, out _, out var bottom);
        ThingFilterUI.DoThingFilterConfigWindow(bottom, filterState, post.AnimalFilter, AnimalPenUtility.GetFixedAnimalFilter(), map: post.parent.Map);
    }
}
