using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>Shows how far a tied animal reaches while the post is being placed.</summary>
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
}
