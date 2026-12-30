using System.Threading;
using RimBridgeServer.Sdk;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class MechUpgradesUiTools
{
    [Tool("ordo/stage_mechupgradesui", Description = "Clear the map and leave a Mech Upgrade Policies site standing for looking at its UI: an auto upgrader with a stocked storage, a mechanitor, a lifter with a policy that wants changes and a lifter with none. Adds a policy to the world, so don't save afterwards.")]
    public static object StageMechUpgradesUi(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken
    )
    {
        var stage = ScenarioContext.OnClearedMap(bridge, cancellationToken, out var problem);
        if (stage == null)
        {
            return problem;
        }

        return MechUpgradesUiScenarios.Demo(stage);
    }
}
