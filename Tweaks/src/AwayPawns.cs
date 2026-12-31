using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.Tweaks;

/// <summary>Tells the colony's pawns who are off the map but coming back from those who are gone.</summary>
public static class AwayPawns
{
    // For a pawn who isn't spawned: in a shuttle, transport pod or caravan, lent to a quest, or inside something
    public static bool IsAway(Pawn pawn)
    {
        if (pawn.Dead || pawn.Destroyed || (pawn.Faction != Faction.OfPlayer && pawn.HostFaction != Faction.OfPlayer))
            return false;

        return Find.WorldPawns.GetSituation(pawn) switch
        {
            // Not a world pawn: in a building, on a gravship deck still to land, or in an outpost
            WorldPawnSituation.None => true,
            WorldPawnSituation.CaravanMember => true,
            WorldPawnSituation.InTravelingTransportPod => true,
            WorldPawnSituation.Borrowed => true,
            WorldPawnSituation.ReservedByQuest => true,
            WorldPawnSituation.Teleporting => true,
            // Left behind with an old map (Free), kidnapped or for sale
            _ => false
        };
    }
}
