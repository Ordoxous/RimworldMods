using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// An alert for blueprints and frames no builder can get to, which otherwise sit there forever while builders take the job,
/// fail to path and try again. Reported: a constructoid "looking around" for good, offered a wall lamp whose cell an ammo
/// hub covered. The work giver checks only that the frame can be touched, but a wall attachment is built from its own cell
/// (<c>JobDriver_ConstructFinishFrame</c> paths <c>OnCell</c> to it), so <c>Pawn_PathFollower.StartPath</c> fails at once.
/// The checks copy what the job drivers actually path to, with the reachability test <c>StartPath</c> itself makes.
/// </summary>
public class Alert_UnreachableConstruction : Alert
{
    /// <summary>How often the culprits are worked out again, in ticks; the alert itself is asked every 24 frames.</summary>
    private const int CheckInterval = 250;

    /// <summary>
    /// How long a build must stay out of reach before it's reported: a blueprint behind a wall being deconstructed, or a
    /// door still being built, is only out of reach for a while. An in-game hour.
    /// </summary>
    public const int ReportAfterTicks = 2500;

    private readonly Dictionary<Thing, int> _unreachableSince = new();

    private readonly List<Thing> _culprits = new();

    private int _lastCheck = -CheckInterval;

    public Alert_UnreachableConstruction()
    {
        defaultLabel = "Ordo_Tweaks_UnreachableConstruction".Translate();
        defaultPriority = AlertPriority.Medium;
    }

    public override AlertReport GetReport()
    {
        if (!TweaksSettings.UnreachableConstructionAlert)
        {
            _unreachableSince.Clear();
            _culprits.Clear();
            return false;
        }

        var now = Find.TickManager.TicksGame;
        if (now - _lastCheck >= CheckInterval || now < _lastCheck)
        {
            _lastCheck = now;
            Recheck(now);
        }

        return AlertReport.CulpritsAre(_culprits);
    }

    public override string GetLabel() =>
        _culprits.Count == 1 ? defaultLabel : "Ordo_Tweaks_UnreachableConstructionMany".Translate(_culprits.Count).Resolve();

    public override TaggedString GetExplanation()
    {
        var text = new StringBuilder();
        foreach (var thing in _culprits.Take(20))
        {
            var reason = BuiltFromOwnCell(thing) ? "Ordo_Tweaks_UnreachableOwnCell" : "Ordo_Tweaks_UnreachableNeighbours";
            text.AppendLine("  - " + thing.LabelCap + ". " + reason.Translate().Resolve());
        }

        if (_culprits.Count > 20)
            text.AppendLine("  - " + "Ordo_Tweaks_UnreachableMore".Translate(_culprits.Count - 20));

        return "Ordo_Tweaks_UnreachableConstructionDesc".Translate(text.ToString().TrimEnd());
    }

    private void Recheck(
        int now
    )
    {
        var stuck = new HashSet<Thing>();
        var origins = AllOrigins();
        foreach (var map in Find.Maps)
        {
            stuck.UnionWith(Unreachable(map, origins));
        }

        foreach (var gone in _unreachableSince.Keys.Where(thing => !stuck.Contains(thing)).ToList())
        {
            _unreachableSince.Remove(gone);
        }

        _culprits.Clear();
        foreach (var thing in stuck)
        {
            if (!_unreachableSince.TryGetValue(thing, out var since))
                _unreachableSince[thing] = since = now;
            if (now - since >= ReportAfterTicks)
                _culprits.Add(thing);
        }
    }

    /// <summary>
    /// The player's blueprints and frames on the map that no builder can get to now: from where they stand, or with
    /// MultiFloors, by stairs from another level. Forbidden and fogged ones are left out, since nobody is meant to build them
    /// yet. A map no builder can get to has nothing to compare with, so it reports none.
    /// </summary>
    public static IEnumerable<Thing> Unreachable(
        Map map
    ) => Unreachable(map, AllOrigins());

    private static IEnumerable<Thing> Unreachable(
        Map map,
        Dictionary<Map, BuildOrigins> origins
    )
    {
        if (!origins.TryGetValue(map, out var from) || from.Cells.Count == 0)
            yield break;

        foreach (var group in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
        {
            foreach (var thing in map.listerThings.ThingsInGroup(group))
            {
                if (thing.Faction != Faction.OfPlayer || thing.Position.Fogged(map) || thing.IsForbidden(Faction.OfPlayer))
                    continue;
                if (!Reachable(thing, map, from.Cells))
                    yield return thing;
            }
        }
    }

    // Where builders start from on every map: where they stand, and with MultiFloors, where they arrive by stairs
    private static Dictionary<Map, BuildOrigins> AllOrigins()
    {
        var origins = new Dictionary<Map, BuildOrigins>();
        foreach (var map in Find.Maps)
        {
            var here = new BuildOrigins(map);
            origins[map] = here;
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned.Concat(map.mapPawns.SpawnedColonyMechs))
            {
                if (!pawn.Downed && Builds(pawn))
                    here.Add(pawn.Position, travels: UnreachableConstructionLevels.Active && UnreachableConstructionLevels.Travels(pawn));
            }
        }

        if (UnreachableConstructionLevels.Active)
            UnreachableConstructionLevels.Spread(origins);
        return origins;
    }

    private static bool Builds(
        Pawn pawn
    )
    {
        if (pawn.workSettings is not { EverWork: true } work)
            return false;
        return work.WorkIsActive(WorkTypeDefOf.Construction)
               || (SkilledConstruction.Furnish != null && work.WorkIsActive(SkilledConstruction.Furnish));
    }

    private static bool Reachable(
        Thing thing,
        Map map,
        List<IntVec3> origins
    )
    {
        if (BuiltFromOwnCell(thing))
        {
            // What blocks it there may be cleared first: vanilla deconstructs or hauls away what blocks construction
            if (thing is Blueprint && thing.Position.GetThingList(map).Any(other => other != thing && GenConstruct.BlocksConstruction(thing, other)))
                return true;
            return origins.Any(origin => CanReach(map, origin, thing, PathEndMode.OnCell));
        }

        // Toils_Goto.GotoBuild paths onto a neighbouring cell; with no good one, onto any walkable neighbour it can reach
        foreach (var cell in GenAdj.CellsAdjacent8Way(thing))
        {
            if (!cell.InBounds(map) || !cell.Walkable(map))
                continue;
            if (origins.Any(origin => CanReach(map, origin, cell, PathEndMode.OnCell)))
                return true;
        }

        return false;
    }

    // As Pawn_PathFollower.StartPath checks before it asks for a path
    internal static bool CanReach(
        Map map,
        IntVec3 origin,
        LocalTargetInfo target,
        PathEndMode mode
    ) => map.reachability.CanReach(origin, target, mode, TraverseParms.For(TraverseMode.PassDoors));

    /// <summary>A wall attachment's builder stands in its cell, facing the wall (<c>JobDriver_ConstructFinishFrame</c>).</summary>
    private static bool BuiltFromOwnCell(
        Thing thing
    ) => (thing.def.entityDefToBuild as ThingDef)?.building?.isAttachment == true;
}

/// <summary>
/// Where builders on one map start from: one cell per district, since every cell of a district reaches the same cells.
/// <see cref="Travelling"/> are the ones builders who may change levels start from, which the stairs spread to other levels.
/// </summary>
internal sealed class BuildOrigins(Map map)
{
    public readonly Map Map = map;

    public readonly List<IntVec3> Cells = new();

    public readonly List<IntVec3> Travelling = new();

    private readonly HashSet<District> _districts = new();

    private readonly HashSet<District> _travellingDistricts = new();

    /// <summary>Adds a starting cell; true when it's a travelling one in a district that had none.</summary>
    public bool Add(
        IntVec3 cell,
        bool travels
    )
    {
        var district = cell.GetDistrict(Map);
        if (district == null || _districts.Add(district))
            Cells.Add(cell);
        if (!travels || (district != null && !_travellingDistricts.Add(district)))
            return false;

        Travelling.Add(cell);
        return true;
    }
}
