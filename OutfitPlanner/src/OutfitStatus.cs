using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// Where an outfit's items stand on the current map and, with MultiFloors, its other levels: the bills on its benches, how many of each piece the colony has
// (stored and worn), and how many colonists it's for. Rebuilt at most once a second, as counting things every frame for
// every row would be slow.
public sealed class OutfitStatus
{
    private static OutfitStatus current;

    private readonly Map map;
    private readonly List<Map> levels;
    private readonly float builtAt;
    private readonly Dictionary<RecipeDef, List<(Building_WorkTable bench, Bill_Production bill)>> bills;
    private readonly Dictionary<ThingDef, int> have = new();
    private readonly Dictionary<RecipeDef, (string text, Color color, string tip)> billTexts = new();

    public readonly int adults;
    public readonly int children;

    private OutfitStatus(
        Map map
    )
    {
        this.map = map;
        builtAt = Time.realtimeSinceStartup;
        levels = MultiFloorsLevels.WithLevels(map).ToList();
        bills = OutfitBills.BillsOnMap(map);
        foreach (var pawn in levels.SelectMany(m => m.mapPawns.FreeColonistsSpawned))
        {
            if (pawn.DevelopmentalStage == DevelopmentalStage.Adult)
            {
                adults++;
            }
            else if (pawn.DevelopmentalStage == DevelopmentalStage.Child)
            {
                children++;
            }

            foreach (var worn in pawn.apparel?.WornApparel ?? new List<Apparel>())
            {
                have.TryGetValue(worn.def, out var n);
                have[worn.def] = n + 1;
            }
        }
    }

    // A status built now, not the one cached for this second
    public static OutfitStatus Fresh(
        Map map
    ) => new(map);

    public static OutfitStatus Now
    {
        get
        {
            var map = Find.CurrentMap;
            if (current == null || current.map != map || Time.realtimeSinceStartup - current.builtAt > 1f)
            {
                current = new OutfitStatus(map);
            }

            return current;
        }
    }

    public bool HasMap => map != null;

    public int People(
        bool forChildren
    ) => forChildren ? children : adults;

    public IReadOnlyList<(Building_WorkTable bench, Bill_Production bill)> BillsFor(
        RecipeDef recipe
    ) => recipe != null && bills.TryGetValue(recipe, out var list) ? list : Array.Empty<(Building_WorkTable, Bill_Production)>();

    // Stored, unforbidden pieces on the map plus those colonists wear
    public int Have(
        ThingDef thing
    )
    {
        if (map == null)
        {
            return 0;
        }

        if (storedCounted.Add(thing))
        {
            have.TryGetValue(thing, out var worn);
            have[thing] = worn + levels.Sum(m => m.listerThings.ThingsOfDef(thing).Count(t => t.Spawned && !t.IsForbidden(Faction.OfPlayer)));
        }

        return have[thing];
    }

    private readonly HashSet<ThingDef> storedCounted = new();

    // The bills for a recipe as one short line: the first bill's count (what the bill tab shows, such as "6/(11+1)"),
    // how many bills there are, and whether they're suspended or paused
    public (string text, Color color, string tip) BillText(
        RecipeDef recipe
    )
    {
        if (billTexts.TryGetValue(recipe, out var found))
        {
            return found;
        }

        var list = BillsFor(recipe);
        if (list.Count == 0)
        {
            // Grey, not red: a new outfit has no bills yet, and that's not a fault
            found = ("Ordo.OutfitPlanner.NoBill".Translate(), Color.gray, "Ordo.OutfitPlanner.NoBillTip".Translate());
        }
        else
        {
            var first = list[0].bill;
            var text = RepeatText(first);
            if (list.Count > 1)
            {
                text = "Ordo.OutfitPlanner.Bills".Translate(text, list.Count);
            }

            var color = Color.white;
            if (list.All(b => b.bill.suspended))
            {
                text += " " + "Ordo.OutfitPlanner.Suspended".Translate();
                color = ColorLibrary.Gold;
            }
            else if (list.All(b => b.bill.suspended || b.bill.paused))
            {
                text += " " + "Ordo.OutfitPlanner.Paused".Translate();
                color = Color.gray;
            }

            var tip = list.Select(b => $"{b.bench.LabelCap}: {RepeatText(b.bill)}{(b.bill.suspended ? " (" + "Ordo.OutfitPlanner.Suspended".Translate() + ")" : "")}")
                .ToLineList("  - ");
            found = (text, color, "Ordo.OutfitPlanner.BillsTip".Translate() + "\n" + tip);
        }

        billTexts[recipe] = found;
        return found;
    }

    // RepeatInfoText throws for a repeat mode no mod gave it text for
    private static string RepeatText(
        Bill_Production bill
    )
    {
        try
        {
            return bill.RepeatInfoText;
        }
        catch (Exception)
        {
            return bill.repeatMode.LabelCap;
        }
    }

    public int Stock(
        ThingDef resource
    ) => levels.Sum(m => m.resourceCounter.GetCount(resource));
}
