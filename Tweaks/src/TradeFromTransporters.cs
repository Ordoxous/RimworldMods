using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Orbital trade beacons reach the items loaded in a player shuttle or transport pod in their range, so an orbital trader
/// can buy them and silver loaded there pays for purchases. Vanilla's <see cref="TradeUtility.AllLaunchableThingsForTrade"/>
/// only looks at the things lying on the beacons' cells (and the books, genepacks and outfits held by bookcases, gene
/// banks and outfit stands there); whatever is inside a <see cref="CompTransporter"/> isn't spawned, so it never shows.
/// <para>
/// A postfix adds each player transporter's items, those the trader may buy, when its footprint or a cell next to it is
/// one of a powered beacon's tradeable cells. Next to counts as well because the beacon's cells are found by regions, and
/// a building's own cells may have none. Selling and paying already go through <see cref="TradeShip.GiveSoldThingToTrader"/>,
/// whose <see cref="Thing.SplitOff"/> takes a held thing out of its container.
/// </para>
/// <para>
/// The trade dialog's <c>TradeDeal.InSellablePosition</c> refuses any unspawned thing not in a bookcase, gene bank or
/// outfit stand, so a postfix accepts a player transporter's contents and runs vanilla's remaining checks (fog, things
/// nearby that prevent selling) on the transporter's cell.
/// </para>
/// <para>
/// Fees (<see cref="TradeUtility.LaunchSilver"/>, through <see cref="TradeUtility.LaunchThingsOfType"/>) are checked with
/// <see cref="TradeUtility.ColonyHasEnoughSilver"/>, which counts the transporters' silver now, but are taken only from
/// the beacons' cells, which would log "Could not find any Silver". A prefix takes whatever the cells lack from the
/// transporters first, and lowers the debt to what the cells hold.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class TradeFromTransporters
{
    static TradeFromTransporters()
    {
        var harmony = new Harmony(typeof(TradeFromTransporters).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(TradeUtility), nameof(TradeUtility.AllLaunchableThingsForTrade)),
            "TradeUtility.AllLaunchableThingsForTrade",
            "orbital traders can't buy what's loaded in shuttles and transport pods",
            postfix: new HarmonyMethod(Postfix_AllLaunchableThingsForTrade)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TradeDeal), "InSellablePosition"),
            "TradeDeal.InSellablePosition",
            "the trade dialog leaves out what's loaded in shuttles and transport pods",
            postfix: new HarmonyMethod(Postfix_InSellablePosition)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TradeUtility), nameof(TradeUtility.LaunchThingsOfType)),
            "TradeUtility.LaunchThingsOfType",
            "fees can't be paid with silver loaded in shuttles and transport pods",
            prefix: new HarmonyMethod(Prefix_LaunchThingsOfType)
        );
    }

    public static IEnumerable<Thing> Postfix_AllLaunchableThingsForTrade(
        IEnumerable<Thing> __result,
        Map map,
        ITrader trader
    )
    {
        foreach (var thing in __result)
            yield return thing;

        if (!TweaksSettings.TradeFromTransporters)
            yield break;

        foreach (var thing in TransporterThings(map, trader))
            yield return thing;
    }

    // The deal turns away any unspawned thing outside a bookcase, gene bank or outfit stand before its other checks. For a
    // player transporter's contents, those other checks run here on the transporter's cell: not fogged, and nothing in its
    // room within 6.9 cells that prevents selling nearby
    public static void Postfix_InSellablePosition(
        Thing t,
        ref string reason,
        ref bool __result
    )
    {
        if (__result || t.Spawned || !TweaksSettings.TradeFromTransporters)
            return;
        if (t.ParentHolder is not CompTransporter { parent: { Spawned: true } holder } || holder.Faction != Faction.OfPlayer)
            return;

        var map = holder.Map;
        var position = holder.Position;
        if (position.Fogged(map))
            return;

        var room = holder.GetRoom();
        if (room != null)
        {
            var cells = GenRadial.NumCellsInRadius(6.9f);
            for (var i = 0; i < cells; i++)
            {
                var cell = position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map) || cell.GetRoom(map) != room)
                    continue;

                foreach (var thing in cell.GetThingList(map))
                {
                    if (thing.PreventPlayerSellingThingsNearby(out reason))
                        return;
                }
            }
        }

        reason = null;
        __result = true;
    }

    public static void Prefix_LaunchThingsOfType(
        ThingDef resDef,
        ref int debt,
        Map map,
        TradeShip trader
    )
    {
        if (!TweaksSettings.TradeFromTransporters || debt <= 0 || map == null)
            return;

        var shortfall = debt - CountOnBeaconCells(resDef, map);
        if (shortfall <= 0)
            return;

        foreach (var thing in TransporterThings(map, trader).Where(t => t.def == resDef).ToList())
        {
            var count = System.Math.Min(shortfall, thing.stackCount);
            if (trader != null)
                trader.GiveSoldThingToTrader(thing, count, TradeSession.playerNegotiator);
            else
                thing.SplitOff(count).Destroy();

            debt -= count;
            shortfall -= count;
            if (shortfall <= 0)
                break;
        }
    }

    // The sellable items in player transporters within reach of a powered beacon
    private static IEnumerable<Thing> TransporterThings(
        Map map,
        ITrader trader
    )
    {
        if (map == null)
            yield break;

        var transporters = map.listerThings.ThingsInGroup(ThingRequestGroup.Transporter);
        if (transporters.Count == 0)
            yield break;

        HashSet<IntVec3> covered = null;
        foreach (var building in transporters.ToList())
        {
            if (!building.Spawned || building.Faction != Faction.OfPlayer)
                continue;

            var transporter = building.TryGetComp<CompTransporter>();
            if (transporter?.innerContainer == null || transporter.innerContainer.Count == 0)
                continue;

            covered ??= BeaconCells(map);
            if (covered.Count == 0)
                yield break;

            if (!building.OccupiedRect().ExpandedBy(1).Cells.Any(covered.Contains))
                continue;

            foreach (var thing in transporter.innerContainer.ToList())
            {
                if (thing.def.category == ThingCategory.Item && TradeUtility.PlayerSellableNow(thing, trader))
                    yield return thing;
            }
        }
    }

    private static HashSet<IntVec3> BeaconCells(
        Map map
    )
    {
        var cells = new HashSet<IntVec3>();
        foreach (var beacon in Building_OrbitalTradeBeacon.AllPowered(map))
            cells.UnionWith(beacon.TradeableCells);
        return cells;
    }

    // As LaunchThingsOfType finds them: things of the def lying on a powered beacon's cells
    private static int CountOnBeaconCells(
        ThingDef def,
        Map map
    )
    {
        var total = 0;
        foreach (var cell in BeaconCells(map))
        {
            foreach (var thing in map.thingGrid.ThingsAt(cell))
            {
                if (thing.def == def)
                    total += thing.stackCount;
            }
        }

        return total;
    }
}
