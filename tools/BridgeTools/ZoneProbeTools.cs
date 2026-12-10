using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Ordo.BridgeTools;

/// <summary>
/// Sets up and reads DisallowedZone situations in a loaded save, such as a copy of the player's: paint the zone around
/// things, switch it on, down a pawn inside it, and see what every colonist and colony mech makes of it. DisallowedZone's
/// types are only used inside the method body, so BridgeTools still loads without the mod.
/// </summary>
public sealed class ZoneProbeTools
{
    [Tool("ordo/zone_probe", Description = "DisallowedZone on a loaded save. action: 'paint' paints a circle of radius around every thing on the map whose def matches 'thing' (a regex); 'on' / 'off' switch the zone; 'down' downs the pawn 'thing' (an id) by removing its moving limbs, first moving it to x,z if given; 'status' (also after every other action) reports the zone, and for each colonist and colony mech on the map: whether it cares about forbidden, its effective area, its current job and whether that job targets the zone, and with 'thing' an id, whether that thing is forbidden to it. Changes the game: don't save afterwards.")]
    public static object ZoneProbe(
        [ToolParameter(Description = "paint, on, off, down or status")] string action,
        [ToolParameter(Description = "paint: a regex on def names; down and status: a thing id (with or without Thing_)")] string thing = null,
        [ToolParameter(Description = "paint: the circle's radius")] float radius = 12f,
        [ToolParameter(Description = "down: move the pawn to this x first (with z)")] int x = -1,
        [ToolParameter(Description = "down: move the pawn to this z first (with x)")] int z = -1,
        [ToolParameter(Description = "The map's uniqueID; default the current map, or the thing's")] int mapId = -1
    )
    {
        Thing target = null;
        if (!string.IsNullOrEmpty(thing) && action != "paint")
        {
            target = DiagnoseTools.FindThing(thing);
            if (target == null)
            {
                return new { success = false, message = $"No thing '{thing}'" };
            }
        }

        var map = mapId >= 0 ? Find.Maps.FirstOrDefault(m => m.uniqueID == mapId) : target?.MapHeld ?? Find.CurrentMap;
        if (map == null)
        {
            return new { success = false, message = "No map" };
        }

        var zone = Ordo.DisallowedZone.DisallowedZone.For(map);
        if (zone == null)
        {
            return new { success = false, message = $"{map} has no DisallowedZone component" };
        }

        var log = new List<string>();
        switch (action)
        {
            case "paint":
                var regex = new Regex(thing ?? "^$");
                var centres = map.listerThings.AllThings.Where(t => t.Spawned && regex.IsMatch(t.def.defName)).ToList();
                foreach (var centre in centres)
                {
                    foreach (var cell in GenRadial.RadialCellsAround(centre.Position, radius, true))
                    {
                        if (cell.InBounds(map))
                        {
                            zone.Set(cell, true);
                        }
                    }
                }

                log.Add($"painted radius {radius} around {centres.Count} things: {string.Join(", ", centres.Select(t => $"{t.def.defName} {t.Position}"))}");
                break;
            case "on":
                zone.SetActive(true);
                break;
            case "off":
                zone.SetActive(false);
                break;
            case "down":
                if (target is not Pawn pawn || !pawn.Spawned)
                {
                    return new { success = false, message = $"{target} isn't a spawned pawn" };
                }

                if (x >= 0 && z >= 0)
                {
                    var cell = new IntVec3(x, 0, z);
                    pawn.jobs?.StopAll();
                    pawn.pather?.StopDead();
                    pawn.Position = cell;
                    pawn.Notify_Teleported();
                    log.Add($"moved {pawn.LabelShort} to {cell}");
                }

                foreach (var part in pawn.health.hediffSet.GetNotMissingParts().Where(p => p.def.tags.Contains(BodyPartTagDefOf.MovingLimbCore)).ToList())
                {
                    pawn.health.AddHediff(HediffDefOf.MissingBodyPart, part);
                }

                log.Add($"{pawn.LabelShort} downed {pawn.Downed}, dead {pawn.Dead}, at {pawn.Position}, in zone {zone[pawn.Position]}");
                break;
            case "status":
                break;
            default:
                return new { success = false, message = $"Unknown action '{action}'" };
        }

        var pawns = map.mapPawns.AllPawnsSpawned
            .Where(p => p.IsColonist || p.IsColonyMech)
            .Select(p =>
            {
                var area = p.playerSettings?.EffectiveAreaRestrictionInPawnCurrentMap;
                var job = p.CurJob;
                var targets = job == null
                    ? new List<LocalTargetInfo>()
                    : new[] { job.targetA, job.targetB, job.targetC }.Concat(job.targetQueueA ?? new List<LocalTargetInfo>()).Concat(job.targetQueueB ?? new List<LocalTargetInfo>())
                        .Where(t => t.IsValid).ToList();
                var inZone = targets.Where(t => (t.HasThing ? t.Thing.PositionHeld : t.Cell).InBounds(map) && zone[t.HasThing ? t.Thing.PositionHeld : t.Cell])
                    .Select(t => t.HasThing ? t.Thing.ToString() : t.Cell.ToString()).ToList();
                return new
                {
                    pawn = $"{p.LabelShort} ({p.def.defName} {p.ThingID})",
                    position = p.Position.ToString(),
                    inZone = zone[p.Position],
                    downed = p.Downed,
                    drafted = p.Drafted,
                    caresAboutForbidden = ForbidUtility.CaresAboutForbidden(p, cellTarget: true),
                    respectsArea = p.playerSettings?.RespectsAllowedArea,
                    lord = p.GetLord()?.LordJob?.GetType().Name,
                    effectiveArea = area == null ? "none" : $"{area.GetType().Name} '{area.Label}' {area.TrueCount} cells",
                    job = job == null ? null : $"{job.def.defName} from {job.workGiverDef?.defName ?? "no work giver"}",
                    jobTargetsInZone = inZone,
                    targetForbidden = target == null ? (bool?)null : target.IsForbidden(p)
                };
            })
            .ToList();

        return new
        {
            success = true,
            map = map.ToString(),
            zoneCells = zone.CellCount,
            zoneActive = zone.Active,
            target = target == null ? null : $"{target} at {target.PositionHeld}, in zone {zone[target.PositionHeld]}",
            log,
            pawns
        };
    }
}
