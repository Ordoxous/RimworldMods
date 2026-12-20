using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>
/// Animals tied to grazing posts off a gravship's substructure, on a map with a grav engine: a
/// reminder before launching, since vanilla's left-behind warning only shows once launch is pressed.
/// </summary>
public class Alert_AnimalsGrazingOffGravship : Alert
{
    private readonly List<GlobalTargetInfo> culprits = new();
    private readonly List<string> names = new();

    public Alert_AnimalsGrazingOffGravship()
    {
        defaultLabel = "Ordo_AnimalGrazing_AlertOffGravship".Translate();
        defaultPriority = AlertPriority.Medium;
    }

    public override AlertReport GetReport()
    {
        culprits.Clear();
        if (!ModsConfig.OdysseyActive)
            return false;
        var maps = Find.Maps;
        for (var i = 0; i < maps.Count; i++)
            Collect(maps[i]);
        return AlertReport.CulpritsAre(culprits);
    }

    private void Collect(Map map)
    {
        var posts = map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost);
        if (posts.Count == 0 || !HasGravEngine(map))
            return;
        foreach (var building in posts)
        {
            if (map.terrainGrid.FoundationAt(building.Position)?.IsSubstructure == true)
                continue;
            if (building.GetComp<CompGrazingPost>() is not { } post)
                continue;
            foreach (var animal in post.TiedAnimals)
                if (animal is { Spawned: true })
                    culprits.Add(animal);
        }
    }

    private static bool HasGravEngine(Map map)
    {
        foreach (var building in map.listerBuildings.allBuildingsColonist)
            if (building is Building_GravEngine)
                return true;
        return false;
    }

    public override TaggedString GetExplanation()
    {
        names.Clear();
        foreach (var culprit in culprits)
            names.Add(((Pawn)culprit.Thing).NameShortColored.Resolve());
        return "Ordo_AnimalGrazing_AlertOffGravshipDesc".Translate(names.ToLineList("  - "));
    }
}
