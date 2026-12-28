using System.Linq;
using System.Threading;
using Ordo.PolicyThings;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// A shuttle with the starter policy beside a stockpile of knives, for looking at the button, the inspect pane and the window
public sealed class PolicyThingsTools
{
    [Tool("ordo/stage_loadingpolicy", Description = "Places a passenger shuttle using the starter loading policy, a stockpile with knives of each quality and a hauler, and selects the shuttle. With window, opens the policy window.")]
    public static object StageLoadingPolicy(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        bool window = false
    )
    {
        var policy = LoadingPolicies.Instance.All.First();
        var shuttle = Find.CurrentMap.listerThings.AllThings.FirstOrDefault(thing => thing.def.defName == "PassengerShuttle");
        if (shuttle == null)
        {
            var stage = new ScenarioContext(bridge, Find.CurrentMap, StageSites.FindAndClear(Find.CurrentMap)[0], cancellationToken);
            shuttle = stage.Build(DefDatabase<ThingDef>.GetNamed("PassengerShuttle"), 3, 0);
            var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, stage.Map.zoneManager);
            stage.Map.zoneManager.RegisterZone(zone);
            foreach (var cell in CellRect.FromLimits(stage.Cell(-6, -3), stage.Cell(-3, 3)))
                zone.AddCell(cell);
            var x = 0;
            foreach (var quality in QualityUtility.AllQualityCategories)
            {
                var knife = stage.Place(DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife"), -6 + x % 4, x / 4, ThingDefOf.Steel);
                knife.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
                x++;
            }

            stage.Worker(0, 0, WorkTypeDefOf.Hauling);
            shuttle.TryGetComp<CompLoadingPolicy>().SetPolicy(policy);
        }

        Stage.Select(shuttle);
        Find.CameraDriver.JumpToCurrentMapLoc(shuttle.Position);
        if (window)
            Find.WindowStack.Add(new Dialog_ManageLoadingPolicies(policy));
        return Report(shuttle);
    }

    [Tool("ordo/stage_apparelexceptions", Description = "Opens the apparel policy window on a policy for excellent apparel with an exception for good T-shirts and pants. pick shows the exception instead of the policy. The policy isn't added to the save.")]
    public static object StageApparelExceptions(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        bool pick = false,
        int exceptions = 1
    )
    {
        var policy = PolicyThingsApparelScenarios.ExcellentOnly();
        for (var i = 0; i < exceptions; i++)
            PolicyThingsApparelScenarios.AddException(policy, QualityCategory.Good, PolicyThingsApparelScenarios.Shirt, PolicyThingsApparelScenarios.Pants);
        Find.WindowStack.TryRemove(typeof(Dialog_ManageApparelPolicies));
        var window = new Dialog_ManageApparelPolicies(policy);
        if (pick)
            ExceptionTabs.Pick(window, ApparelExceptions.Of(policy)[0]);
        Find.WindowStack.Add(window);
        return new { success = true, exceptions = ApparelExceptions.Of(policy).Select(ExceptionTabs.Label).ToList() };
    }

    private static object Report(
        Thing shuttle
    )
    {
        var comp = shuttle.TryGetComp<CompLoadingPolicy>();
        return new
        {
            success = true,
            policy = comp.Policy?.label,
            paused = comp.Paused,
            left = comp.Transporter.leftToLoad?.Select(entry => $"{entry.AnyThing?.LabelCap} x{entry.CountToTransfer}{(comp.IsOurs(entry) ? " (policy)" : "")}").ToList(),
            aboard = comp.Transporter.innerContainer.Select(thing => thing.LabelCap).ToList(),
            inspect = comp.CompInspectStringExtra()
        };
    }
}
