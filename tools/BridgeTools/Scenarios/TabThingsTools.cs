using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ordo.ImproveTab;
using Ordo.NatureTab;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class TabThingsTools
{
    [Tool("ordo/stage_improvetab", Description = "Clear the map and furnish it for looking at the Improve page of Tab Things: a walled bedroom (bed, dresser, end table, sculpture) and, outside, steel and wood dining chairs of mixed quality, a table and two sculptures. Two steel chairs are marked to improve to excellent. Opens the page. Don't save afterwards.")]
    public static object StageImproveTab(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken
    )
    {
        var stage = ScenarioContext.OnClearedMap(bridge, cancellationToken, out var problem);
        if (stage == null)
        {
            return problem;
        }

        var skipped = new List<string>();

        Thing Put(string defName, string stuff, int x, int z, QualityCategory quality)
        {
            var def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            var stuffDef = stuff == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(stuff);
            if (def == null || stuff != null && stuffDef == null)
            {
                skipped.Add(defName);
                return null;
            }
            var thing = stage.Place(def, x, z, stuffDef);
            thing.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Colony);
            return thing;
        }

        // The bedroom: granite walls round x -6..-1, z -3..2
        var granite = ThingDefOf.BlocksGranite;
        for (var x = -6; x <= -1; x++)
        {
            for (var z = -3; z <= 2; z++)
            {
                if (x == -6 || x == -1 || z == -3 || z == 2)
                {
                    stage.Place(ThingDefOf.Wall, x, z, granite);
                }
            }
        }

        // Roofed, or the game counts it as outdoors
        for (var x = -5; x <= -2; x++)
        {
            for (var z = -2; z <= 1; z++)
            {
                stage.Map.roofGrid.SetRoof(stage.Cell(x, z), RoofDefOf.RoofConstructed);
            }
        }

        Put("Bed", "WoodLog", -4, -1, QualityCategory.Poor);
        // Two cells wide, east of where it's put, so not against the east wall, which it would replace
        Put("Dresser", "WoodLog", -3, -2, QualityCategory.Normal);
        Put("EndTable", "WoodLog", -5, -2, QualityCategory.Awful);
        Put("SculptureSmall", "BlocksMarble", -2, 1, QualityCategory.Good);

        // Outside: chairs in two materials, a table and art
        var steelChairs = new[]
        {
            Put("DiningChair", "Steel", 1, 2, QualityCategory.Awful),
            Put("DiningChair", "Steel", 2, 2, QualityCategory.Poor),
            Put("DiningChair", "Steel", 3, 2, QualityCategory.Normal),
            Put("DiningChair", "Steel", 4, 2, QualityCategory.Normal),
            Put("DiningChair", "Steel", 5, 2, QualityCategory.Masterwork),
        };
        Put("DiningChair", "WoodLog", 1, 0, QualityCategory.Normal);
        Put("DiningChair", "WoodLog", 2, 0, QualityCategory.Good);
        Put("DiningChair", "WoodLog", 3, 0, QualityCategory.Legendary);
        Put("Table2x2c", "WoodLog", 5, -1, QualityCategory.Poor);
        Put("SculptureSmall", "BlocksGranite", 1, -4, QualityCategory.Excellent);
        Put("SculptureLarge", "BlocksMarble", 4, -4, QualityCategory.Normal);

        int marked = SimpleImproveAdapter.Mark(steelChairs.Take(2).Where(t => t != null), QualityCategory.Excellent);
        Find.CameraDriver.JumpToCurrentMapLoc(stage.Cell(0, 0));
        MainTabWindow_Nature.OpenOn(ImprovePage.Instance.LabelKey);

        return new
        {
            success = true,
            marked,
            skipped,
            ui = new { width = UI.screenWidth, height = UI.screenHeight, scale = Prefs.UIScale },
        };
    }
}
