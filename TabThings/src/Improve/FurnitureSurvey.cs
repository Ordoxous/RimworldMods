using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.ImproveTab;

// One of the colony's quality buildings, as the survey saw it
public sealed class FurnitureItem
{
    public Thing thing;
    public QualityCategory quality;
    public bool canImprove;
    public bool marked;

    // Null when not marked, or marked for any improvement
    public QualityCategory? target;
    public string room;
    public float beauty;
    public float value;
}

// One kind of quality building, in one material: "steel armchair", "wood armchair", "granite sculpture"
public sealed class FurnitureGroup
{
    public ThingDef def;
    public ThingDef stuff;
    public List<FurnitureItem> items = new();

    // Every item can be improved, or none can: the test is by def
    public bool canImprove;
    public bool isArt;

    public string label;
    public int Count => items.Count;
    public int Marked => items.Count(i => i.marked);
    public QualityCategory Lowest => items.Min(i => i.quality);
    public QualityCategory Highest => items.Max(i => i.quality);
    public float Beauty => items.Sum(i => i.beauty);
    public float Value => items.Sum(i => i.value);

    // How many of each quality, worst first
    public int CountOf(QualityCategory quality) => items.Count(i => i.quality == quality);

    // Items Mark would take for this target: those that can rise to it and aren't already marked for it
    public int Improvable(QualityCategory? target) =>
        items.Count(i => i.canImprove && i.quality != QualityCategory.Legendary
            && (!target.HasValue || i.quality < target.Value) && !(i.marked && i.target == target));
}

public struct FurnitureFilter
{
    // Show what Simple Improve can't improve: art, and any other quality building not built from the Architect menu
    public bool includeArt;

    // Hide kinds whose every piece is at least this good; null shows all
    public QualityCategory? onlyBelow;
}

// Builds the tab's groups from the map's colonist buildings, which the game keeps up to date as they're built and
// destroyed. Only buildings with quality are listed: furniture, production benches, art and the rest.
public static class FurnitureSurvey
{
    public static List<FurnitureGroup> Build(
        Map map,
        FurnitureFilter filter)
    {
        var groups = new Dictionary<(ThingDef, ThingDef), FurnitureGroup>();
        foreach (Building building in map.listerBuildings.allBuildingsColonist)
        {
            CompQuality quality = building.TryGetComp<CompQuality>();
            if (quality == null || !building.Spawned || building.Position.Fogged(map))
                continue;
            bool canImprove = SimpleImproveAdapter.CanEverImprove(building);
            if (!canImprove && !filter.includeArt)
                continue;

            var key = (building.def, building.Stuff);
            if (!groups.TryGetValue(key, out FurnitureGroup group))
            {
                group = new FurnitureGroup
                {
                    def = building.def,
                    stuff = building.Stuff,
                    canImprove = canImprove,
                    isArt = building.TryGetComp<CompArt>() != null && !canImprove,
                    label = GenLabel.ThingLabel(building.def, building.Stuff).CapitalizeFirst(),
                };
                groups[key] = group;
            }
            group.items.Add(Survey(building, quality.Quality, canImprove));
        }

        IEnumerable<FurnitureGroup> result = groups.Values;
        if (filter.onlyBelow.HasValue)
            result = result.Where(g => g.Lowest < filter.onlyBelow.Value);
        return result.ToList();
    }

    private static FurnitureItem Survey(
        Building building,
        QualityCategory quality,
        bool canImprove)
    {
        Room room = building.GetRoom();
        return new FurnitureItem
        {
            thing = building,
            quality = quality,
            canImprove = canImprove,
            marked = canImprove && SimpleImproveAdapter.IsMarked(building),
            target = canImprove ? SimpleImproveAdapter.Target(building) : null,
            room = room == null || room.PsychologicallyOutdoors ? null : room.GetRoomRoleLabel(),
            beauty = building.GetStatValue(StatDefOf.Beauty),
            value = building.MarketValue,
        };
    }

    // Each quality, worst first, as Simple Improve offers them as targets
    public static readonly QualityCategory[] Qualities =
    {
        QualityCategory.Awful, QualityCategory.Poor, QualityCategory.Normal, QualityCategory.Good,
        QualityCategory.Excellent, QualityCategory.Masterwork, QualityCategory.Legendary,
    };
}
