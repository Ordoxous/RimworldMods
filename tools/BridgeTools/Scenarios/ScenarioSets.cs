using System;
using System.Collections.Generic;
using System.Linq;

namespace Ordo.BridgeTools.Scenarios;

// Every mod's scenarios, by the packageId of the mod they test. ordo/run_scenarios runs the sets of every running mod, or the
// one passed as mod. To test another mod, write its scenarios in a file like SillyAnimalThingsScenarios.cs, add a line here, and
// a ProjectReference with Private="false" to BridgeTools.csproj. Mods that aren't loaded are fine: their scenarios never run, so
// their types are never needed.
public static class ScenarioSets
{
    public static readonly (string PackageId, Func<List<Scenario>> Scenarios)[] All =
    {
        ("Ordo.SillyAnimalThings", () => SillyAnimalThingsScenarios.All),
        ("Ordo.AllowedThings", () => AllowedThingsScenarios.All.Concat(AllowedThingsDefaultsScenarios.All).ToList()),
        ("Ordo.MechUpgradesUi", () => MechUpgradesUiScenarios.All),
        ("Ordo.BlueprintMaterials", () => BlueprintMaterialsScenarios.All),
        ("Ordo.LegendaryIsUnique", () => LegendaryIsUniqueScenarios.All),
        ("Ordo.Tweaks", () => TweaksScenarios.All),
        ("Ordo.ColonistBarJobs", () => ColonistBarJobsScenarios.All),
        ("Ordo.Saddlebound", () => SaddleboundScenarios.All),
        ("Ordo.NatureTab", () => NatureTabScenarios.All),
        ("Ordo.ImproveTab", () => ImproveTabScenarios.All),
        ("Ordo.OutfitPlanner", () => OutfitPlannerScenarios.All),
        ("Ordo.DisallowedZone", () => DisallowedZoneScenarios.All),
        ("Ordo.PolicyThings", () => PolicyThingsDrugScenarios.All.Concat(PolicyThingsLoadingScenarios.All).Concat(PolicyThingsApparelScenarios.All).Concat(PolicyThingsDefaultsScenarios.All).ToList()),
        ("Ordo.TabGroups", () => TabGroupsScenarios.All),
        ("Ordo.BioFuelFertilizer", () => BioFuelFertilizerScenarios.All),
        ("Ordo.AnimalGrazing", () => AnimalGrazingScenarios.All),
        ("Ordo.BillThings", () => BillThingsPolicyScenarios.All.Concat(BillThingsTabScenarios.All).Concat(BillThingsGroupScenarios.All).Concat(BillThingsDefaultsScenarios.All).ToList()),
        ("Ordo.WallCabinets", () => WallCabinetsScenarios.All),
        ("Ordo.RoleThings", () => RoleThingsScenarios.All),
#if MULTIFLOORS_FORK
        // The MultiFloors fork keeps MultiFloors' packageId; its scenarios are in the fork's own repo
        ("telardo.MultiFloors", () => MultiFloorsScenarios.All),
#endif
    };

    // What a mod's scenarios need of the test save, done once before a run rather than by the scenario that comes first
    public static readonly Dictionary<string, Action> Prepare = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ordo.Tweaks"] = () => TweaksScenarios.PoliciesAllowWeapons()
    };
}
