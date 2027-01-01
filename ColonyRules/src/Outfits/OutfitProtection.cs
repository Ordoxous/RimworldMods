using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// How much of a hit an outfit stops on one body part group, the way the game works armor out. Each piece over the
// part rolls in turn, outermost first: below half its armor the hit is deflected, below its armor it's halved. So a
// piece with armor a (above 1 at good quality) lets through, on average, 1 - min(a/2, 1) - (min(a, 1) - min(a/2, 1)) / 2
// of the damage, and the layers multiply. Armor penetration and sharp damage turning blunt when halved are left out.
public static class OutfitProtection
{
    public static readonly StatDef[] Stats = { StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat };

    // The item's armor at its material and minimum quality
    public static float Armor(
        OutfitItem item,
        StatDef stat
    ) => stat.Worker.GetValue(StatRequest.For(item.Thing, item.StatStuff, item.minQuality));

    public static float DamageFactor(
        float armor
    )
    {
        var deflect = Mathf.Min(armor / 2f, 1f);
        var halved = Mathf.Min(armor, 1f) - deflect;
        return 1f - deflect - halved / 2f;
    }

    // The share of damage of the stat's kind the items covering the group stop, on average
    public static float Stopped(
        IEnumerable<OutfitItem> covering,
        StatDef stat
    ) => 1f - covering.Aggregate(1f, (factor, item) => factor * DamageFactor(Armor(item, stat)));

    // The items of the outfit over a body part group, on any layer
    public static List<OutfitItem> Covering(
        Outfit outfit,
        BodyPartGroupDef group
    ) => Covering(outfit.WearableItems, group);

    public static List<OutfitItem> Covering(
        IEnumerable<OutfitItem> items,
        BodyPartGroupDef group
    ) => items.Where(i => ApparelCatalog.Interfering(i.Thing).Contains(group)).ToList();
}
