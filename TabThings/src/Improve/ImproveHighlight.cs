using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.ImproveTab;

// Outlines a hovered row's pieces on the map: marked for improvement in yellow, the rest in white. A hovered piece's row
// outlines just that piece. When none are on screen, an arrow at the screen edge points to the nearest.
public static class ImproveHighlight
{
    private static readonly Color MarkedColor = new(1f, 0.9f, 0.2f);
    private static readonly Color OtherColor = new(1f, 1f, 1f, 0.7f);
    private static readonly List<IntVec3> MarkedCells = new();
    private static readonly List<IntVec3> OtherCells = new();

    public static void Draw(
        FurnitureGroup group,
        FurnitureItem only,
        Map map)
    {
        MarkedCells.Clear();
        OtherCells.Clear();
        CellRect view = Find.CameraDriver.CurrentViewRect;
        IntVec3 center = view.CenterCell;
        bool anyOnScreen = false;
        Thing nearest = null;
        int nearestDist = int.MaxValue;

        foreach (FurnitureItem item in group.items)
        {
            if (only != null && item != only)
                continue;
            Thing thing = item.thing;
            if (!thing.Spawned || thing.Map != map)
                continue;
            List<IntVec3> cells = item.marked ? MarkedCells : OtherCells;
            foreach (IntVec3 cell in thing.OccupiedRect())
                cells.Add(cell);
            if (thing.OccupiedRect().Overlaps(view))
            {
                anyOnScreen = true;
                continue;
            }
            int dist = (thing.Position - center).LengthHorizontalSquared;
            if (dist < nearestDist)
            {
                nearestDist = dist;
                nearest = thing;
            }
        }

        if (OtherCells.Count > 0)
            GenDraw.DrawFieldEdges(OtherCells, OtherColor);
        if (MarkedCells.Count > 0)
            GenDraw.DrawFieldEdges(MarkedCells, MarkedColor);
        if (!anyOnScreen && nearest != null)
            GenDraw.DrawArrowPointingAt(nearest.TrueCenter(), offscreenOnly: true);
    }
}
