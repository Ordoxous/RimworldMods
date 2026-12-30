using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.Tweaks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Ordering surgeries with MultiFloors, where the medicine, the doctor, the medical bed or the xenogerm can be on another level
// than the patient. The level is UpperLevel's, with its floor from (2, 2) to (13, 13).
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

    // What ordering the surgery says: its messages, and "skill" for the dialog that nobody has the skill, which is closed
    private static List<string> SaidOnOrdering(Pawn patient, RecipeDef recipe, BodyPartRecord part)
    {
        Messages.Clear();
        var before = Find.WindowStack.Windows.ToList();
        HealthCardUtility.CreateSurgeryBill(patient, recipe, part);
        var said = Messages.liveMessages.Select(message => message.text).ToList();
        foreach (var dialog in Find.WindowStack.Windows.OfType<Dialog_MessageBox>().Except(before).Cast<Window>().ToList())
        {
            said.Add("skill");
            dialog.Close(doCloseSound: false);
        }

        patient.BillStack.Clear();
        Messages.Clear();
        return said;
    }

    // A patient upstairs, with the doctor, medical bed and medicine downstairs
    private static Task LevelsSurgeryOrderChecks(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        var recipe = DefDatabase<RecipeDef>.GetNamed("InstallBionicArm");
        var patient = context.Colonist(0, 0);
        patient.skills.GetSkill(SkillDefOf.Medicine).Level = 0;
        level.MoveHere(patient, context.Cell(4, 10));
        var shoulder = patient.health.hediffSet.GetNotMissingParts().First(part => part.def == BodyPartDefOf.Shoulder);
        context.Place(ThingDefOf.MedicineIndustrial, 0, 3, stackCount: 5);
        string noBeds = "MessageNoMedicalBeds".Translate();

        var said = SaidOnOrdering(patient, recipe, shoulder);
        context.Check($"with no doctor or medical bed on any level, both are warned about: [{string.Join("; ", said)}]",
            said.Contains("skill") && said.Contains(noBeds));

        var doctor = context.Colonist(-4, 0);
        doctor.skills.GetSkill(SkillDefOf.Medicine).Level = 15;
        said = SaidOnOrdering(patient, recipe, shoulder);
        context.Check($"with a doctor downstairs, only the bed is: [{string.Join("; ", said)}]", !said.Contains("skill") && said.Contains(noBeds));

        ((Building_Bed)context.Build(ThingDefOf.Bed, -8, 0)).Medical = true;
        said = SaidOnOrdering(patient, recipe, shoulder);
        context.Check($"with a medical bed downstairs too, nothing is: [{string.Join("; ", said)}]", said.Count == 0);
        return Task.CompletedTask;
    }

    // A xenogerm upstairs for a patient in bed downstairs: offered, brought down, then implanted
    private static async Task LevelsXenogermOrder(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        var recipe = RecipeDefOf.ImplantXenogerm;
        var bed = context.Build(ThingDefOf.Bed, -8, 0);
        var patient = context.Colonist(-8, 0);
        patient.drafter.Drafted = false;
        patient.needs.rest.CurLevel = 0.1f;
        context.Check("with no xenogerm on any level, implanting one isn't offered", !recipe.Worker.AvailableOnNow(patient));

        var pack = (Genepack)ThingMaker.MakeThing(ThingDefOf.Genepack);
        var xenogerm = (Xenogerm)ThingMaker.MakeThing(ThingDefOf.Xenogerm);
        xenogerm.Initialize(new List<Genepack> { pack }, "Test", DefDatabase<XenotypeIconDef>.AllDefsListForReading.First());
        GenSpawn.Spawn(xenogerm, context.Cell(10, 10), level.Map);
        context.Check("with one upstairs, it is", recipe.Worker.AvailableOnNow(patient));
        var dialog = new Dialog_SelectXenogerm(patient, patient.Map, null, _ => { });
        context.Check($"the window lists it: {dialog.xenogerms.Count}", dialog.xenogerms.SequenceEqual(new[] { xenogerm }));

        var offer = xenogerm.GetGizmos().OfType<Command_Action>().First(gizmo => gizmo.icon == Xenogerm.ImplantTex.Texture);
        offer.action();
        var menu = Find.WindowStack.WindowOfType<FloatMenu>();
        context.Check($"the xenogerm's own menu lists the patient: {string.Join(", ", menu?.options.Select(option => option.Label) ?? new string[0])}",
            menu != null && menu.options.Any(option => option.Label.StartsWith(patient.LabelShortCap)));
        menu?.Close(doCloseSound: false);

        context.Place(ThingDefOf.MedicineIndustrial, -4, 4, stackCount: 10);
        HealthCardUtility.CreateSurgeryBill(patient, recipe, null, sendMessages: false).xenogerm = xenogerm;
        patient.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
        if (!await context.Until($"the patient lies in the bed: {Stage.Describe(patient)}", () => patient.InBed(), 300))
        {
            return;
        }

        var surgery = SurgeryOperationsSplit.Active ? SurgeryOperationsSplit.Surgery : WorkTypeDefOf.Doctor;
        var doctor = context.Worker(-2, 0, surgery);
        doctor.skills.GetSkill(SkillDefOf.Medicine).Level = 20;
        var hauler = context.Worker(0, 0, WorkTypeDefOf.Hauling);
        var tooSoon = false;
        await context.Until($"the xenogerm is brought down: on {xenogerm.MapHeld}, hauler {Stage.Describe(hauler)}, doctor {Stage.Describe(doctor)}", () =>
        {
            tooSoon |= doctor.CurJobDef == JobDefOf.DoBill && xenogerm.MapHeld != patient.Map;
            return xenogerm.Spawned && xenogerm.Map == patient.Map;
        }, 6000);
        context.Check("the doctor waited for it", !tooSoon);
        await context.Until($"the doctor starts the surgery with it: {Stage.Describe(doctor)}",
            () => xenogerm.Destroyed || (doctor.CurJobDef == JobDefOf.DoBill && doctor.CurJob.bill.xenogerm == xenogerm), 3000);
        await context.Until($"it's used up: {xenogerm.Destroyed}, bills {patient.BillStack.Count}", () => xenogerm.Destroyed && patient.BillStack.Count == 0, 9000);
    }
}
