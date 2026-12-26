using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Verse;

namespace Ordo.DisallowedZone;

/// <summary>
/// A pawn's allowed area with the disallowed zone taken out: the base area's cells (or every cell,
/// for unrestricted pawns) that aren't in the zone. Given to pawns in place of their own area while
/// the zone is on, so the game's allowed-area code (work, hauling, food, wandering, seeking the
/// allowed area, path costs) applies to it unchanged.
/// </summary>
/// <remarks>
/// Not added to the area manager, so it isn't listed, assignable or saved. The path finder only
/// keeps bit grids for the manager's areas, so this keeps its own (see <see cref="Patches" />).
/// The path finder's jobs read that grid on other threads, so changes wait in a list until it gathers
/// its data (<see cref="EffectiveAreaSource" />), which also owns the grid's memory.
/// </remarks>
public class EffectiveArea : Area
{
    private readonly DisallowedZone zone;
    private NativeBitArray bits;

    // Cells changed since the path finder last gathered its data, or all of them
    private readonly List<int> changedCells = new();
    private bool allChanged;

    public EffectiveArea(
        AreaManager areaManager,
        DisallowedZone zone,
        Area baseArea
    )
        : base(areaManager)
    {
        this.zone = zone;
        BaseArea = baseArea;
        bits = new NativeBitArray(areaManager.map.cellIndices.NumGridCells, Allocator.Persistent);
        // No job has seen this grid yet, so it's filled at once
        Recompute();
        ApplyChanges();
    }

    /// <summary>The pawn's own allowed area, or null for unrestricted pawns.</summary>
    public Area BaseArea { get; }

    /// <summary>The path finder's copy of the cells, as of the last time it gathered its data.</summary>
    public NativeBitArray Bits => bits;

    // Shown where vanilla names the area a pawn is restricted to, such as "outside allowed area (Home)".
    public override string Label => BaseArea?.Label ?? "Ordo_DisallowedZone_Unrestricted".Translate();

    public override string RenamableLabel
    {
        get => Label;
        set { }
    }

    public override string BaseLabel
    {
        get => Label;
        set { }
    }

    public override Color Color => BaseArea?.Color ?? DisallowedZone.ZoneColor;

    public override int ListPriority => 0;

    public override string GetUniqueLoadID() => "Ordo_DisallowedZone_EffectiveArea_" + ID;

    // Nothing outside this mod should paint an effective area; its cells follow the base area and the zone.
    public override void Set(
        IntVec3 c,
        bool val
    )
    { }

    private bool Compute(int index) => (BaseArea == null || BaseArea[index]) && !zone[index];

    public void UpdateCell(int index)
    {
        var value = Compute(index);
        var grid = InnerGrid;
        if (grid[index] == value)
            return;
        grid[index] = value;
        if (!allChanged)
            changedCells.Add(index);
        var cell = Map.cellIndices.IndexToCell(index);
        cell.GetRegion(Map, RegionType.Set_All)?.Notify_AreaChanged(this);
    }

    public void Recompute()
    {
        var grid = InnerGrid;
        var count = Map.cellIndices.NumGridCells;
        for (var i = 0; i < count; i++)
            grid[i] = Compute(i);
        allChanged = true;
        changedCells.Clear();
        foreach (var region in Map.regionGrid.AllRegions_NoRebuild_InvalidAllowed)
            region.Notify_AreaChanged(this);
    }

    /// <summary>
    /// Copies the changed cells to the path finder's grid. Only safe while none of its jobs run. Returns whether any
    /// changed, which makes the path finder rebuild its cost grids.
    /// </summary>
    internal bool ApplyChanges()
    {
        var grid = InnerGrid;
        if (allChanged)
        {
            var count = Map.cellIndices.NumGridCells;
            for (var i = 0; i < count; i++)
                bits.Set(i, grid[i]);
            allChanged = false;
            return true;
        }
        if (changedCells.Count == 0)
            return false;
        foreach (var index in changedCells)
            bits.Set(index, grid[index]);
        changedCells.Clear();
        return true;
    }
}
