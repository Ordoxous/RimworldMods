using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Ordering a surgery warns when the patient's medicine restriction rules out all the medicine there is. With MultiFloors the
// medicine can be on another level than the patient.
public static partial class TweaksScenarios
{
    private static Task LevelsSurgeryMedicineWarning(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        var recipe = DefDatabase<RecipeDef>.GetNamed("InstallBionicArm");
        var patient = context.Colonist(0, 0);
        level.MoveHere(patient, context.Cell(4, 10));
        bool Allowed() => HealthCardUtility.CanDoRecipeWithMedicineRestriction(patient, recipe);

        patient.playerSettings.medCare = MedicalCareCategory.Best;
        context.Check("with no medicine on any level, ordering the surgery warns", !Allowed());

        context.Place(ThingDefOf.MedicineIndustrial, 0, 3, stackCount: 5);
        context.Check($"best quality medicine, patient on {patient.Map}, medicine on {context.Map}: no warning", Allowed());

        patient.playerSettings.medCare = MedicalCareCategory.HerbalOrWorse;
        context.Check("herbal medicine only, with industrial medicine downstairs: still warns", !Allowed());
        patient.playerSettings.medCare = MedicalCareCategory.NoMeds;
        context.Check("no medicine allowed: still warns", !Allowed());
        return Task.CompletedTask;
    }
}
