using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// Prints a bench's staged stacks into its map mesh, so they show lying on the bench the way storage mods show stored items.
/// Stacks spread along the bench, one per cell while there are cells to spare, then several to a cell, smaller, as
/// Adaptive Storage Framework shrinks a crate's stacks when they share a cell. They sit in the front half of each cell: Neat
/// Storage's workbench shelf, which goes over a bench, draws its stacks full size in the back half, so the two don't cover
/// each other.
/// </summary>
public static class StagedDrawer
{
    // Largest side of a stack's drawing, as a fraction of a cell: alone in its cell, and sharing it
    private const float AloneSize = 0.72f;
    private const float SharedSize = 0.5f;

    // How far toward the front of the cell (down the screen) stacks sit
    private const float FrontOffset = -0.18f;

    // As far forward as a shared-size stack goes and stays on the bench, when items lie on the bench too
    private const float CrowdedFrontOffset = -0.27f;

    // How far apart stacks sharing a cell spread across it
    private const float SharedSpread = 0.44f;

    private static readonly List<IntVec3> Cells = new();

    public static void Print(
        CompIngredientStaging comp,
        SectionLayer layer
    )
    {
        var staged = comp.Staged;
        var count = staged.Count;
        if (count == 0)
        {
            return;
        }

        var bench = comp.parent;
        var rect = bench.OccupiedRect();
        Cells.Clear();
        // Along the bench's long side: left to right, or top to bottom
        Cells.AddRange(rect.Width >= rect.Height
            ? rect.Cells.OrderBy(cell => cell.x).ThenByDescending(cell => cell.z)
            : rect.Cells.OrderByDescending(cell => cell.z).ThenBy(cell => cell.x));

        var cellCount = Cells.Count;
        // Above stored items, which lie at Item: a shelf's stacks cover most of a cell, and would hide these
        var altitude = AltitudeLayer.ItemImportant.AltitudeFor();
        var crowded = Crowded(bench);
        var frontOffset = crowded ? CrowdedFrontOffset : FrontOffset;
        for (var i = 0; i < count; i++)
        {
            int cellIndex;
            int slot;
            int sharing;
            if (count <= cellCount)
            {
                // Spread evenly: 1 stack on a 3-cell bench in the middle, 2 on the outer thirds' centres
                cellIndex = Mathf.Clamp(Mathf.RoundToInt((i + 0.5f) * cellCount / count - 0.5f), 0, cellCount - 1);
                slot = 0;
                sharing = 1;
            }
            else
            {
                cellIndex = i % cellCount;
                slot = i / cellCount;
                sharing = (count - cellIndex + cellCount - 1) / cellCount;
            }

            var center = Cells[cellIndex].ToVector3Shifted();
            center.z += frontOffset;
            if (sharing > 1)
            {
                center.x += Mathf.Lerp(-SharedSpread / 2f, SharedSpread / 2f, slot / (float)(sharing - 1));
                // A slight stagger, so stacks sharing a cell read as separate piles
                center.z += slot % 2 == 0 ? 0.04f : -0.04f;
            }

            // Lower stacks are nearer the viewer, so they go on top
            center.y = altitude + (i + 1) * (Altitudes.AltInc / 20f) - center.z * 0.0001f;
            PrintStack(staged[i], center, sharing > 1 || crowded ? SharedSize : AloneSize, layer);
        }
    }

    // Whether items lie on the bench's cells: a workbench shelf's stacks, or ingredients a crafter put down. Staged stacks
    // then shrink into a row along the front edge, in front of them.
    public static bool Crowded(
        Thing bench
    )
    {
        if (!bench.Spawned)
        {
            return false;
        }

        var map = bench.Map;
        foreach (var cell in bench.OccupiedRect())
        {
            if (cell.GetFirstItem(map) != null)
            {
                return true;
            }
        }

        return false;
    }

    private static void PrintStack(
        Thing thing,
        Vector3 center,
        float maxSize,
        SectionLayer layer
    )
    {
        var graphic = thing.Graphic;
        var material = graphic?.MatSingleFor(thing);
        if (material == null)
        {
            return;
        }

        var size = graphic.drawSize;
        var largest = Mathf.Max(size.x, size.y);
        if (largest > 0f)
        {
            size *= maxSize / largest;
        }

        // The same tilt vanilla gives the item lying on the floor
        var rotation = graphic is Graphic_RandomRotated randomRotated
            ? -randomRotated.maxAngle + thing.thingIDNumber * 542 % (randomRotated.maxAngle * 2f)
            : 0f;
        Printer_Plane.PrintPlane(layer, center, size, material, rotation);
    }

    public const int EmptySignature = 17;

    // Changes whenever a stack is added, removed or changes size, so the tracker can tell when to print again
    public static int Signature(
        ThingOwner<Thing> staged
    )
    {
        unchecked
        {
            var hash = EmptySignature;
            foreach (var thing in staged)
            {
                hash = hash * 31 + thing.thingIDNumber;
                hash = hash * 31 + thing.stackCount;
            }

            return hash;
        }
    }
}
