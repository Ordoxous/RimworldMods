using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>
/// While a post is being placed: shows how far a tied animal reaches, and refuses a spot with nothing
/// in reach for animals to eat.
/// </summary>
public class PlaceWorker_GrazingReach : PlaceWorker
{
    public override void DrawGhost(
        ThingDef def,
        IntVec3 center,
        Rot4 rot,
        Color ghostCol,
        Thing thing = null
    )
    {
        GenDraw.DrawRadiusRing(center, GrazingReport.Reach);
    }

    public override AcceptanceReport AllowsPlacing(
        BuildableDef checkingDef,
        IntVec3 loc,
        Rot4 rot,
        Map map,
        Thing thingToIgnore = null,
        Thing thing = null
    )
    {
        if (!GrazingReport.ForFood(map, loc, null).HasFood)
            return "Ordo_AnimalGrazing_NoFoodInReach".Translate();
        return true;
    }
}
