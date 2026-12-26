using System.Collections.Generic;
using Unity.Collections;
using Verse;

namespace Ordo.DisallowedZone;

/// <summary>
/// The path finder's bit grids for a map's effective areas, registered with it as vanilla's own data sources are. Its jobs
/// read the grids on other threads from one tick to the next, so a grid may only change while the path finder gathers its
/// data, when no job is running, and is only freed with the path finder.
/// </summary>
internal sealed class EffectiveAreaSource : IPathFinderDataSource
{
    private readonly List<EffectiveArea> areas = new();

    // Every grid made, those of deleted areas included: a path still asked for may refer to one. A bit per cell each.
    private readonly List<NativeBitArray> grids = new();

    public void Add(EffectiveArea area)
    {
        areas.Add(area);
        grids.Add(area.Bits);
    }

    /// <summary>Stops updating a deleted area's grid.</summary>
    public void Remove(EffectiveArea area) => areas.Remove(area);

    public void ComputeAll(IEnumerable<PathRequest> requests) => ApplyChanges();

    public bool UpdateIncrementally(
        IEnumerable<PathRequest> requests,
        List<IntVec3> cellDeltas
    ) => ApplyChanges();

    private bool ApplyChanges()
    {
        var changed = false;
        foreach (var area in areas)
            changed |= area.ApplyChanges();
        return changed;
    }

    public void Dispose()
    {
        foreach (var grid in grids)
            grid.Dispose();
        grids.Clear();
        areas.Clear();
    }
}
