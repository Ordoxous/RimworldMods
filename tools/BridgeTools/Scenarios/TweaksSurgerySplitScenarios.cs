using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.Tweaks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// SplitSurgeryWork: Surgery (Complex Jobs' Surgeon, else Doctor) keeps the surgeries that can fail, and a new Operations work
// type takes the ones that can't. It's made at startup, so a scenario can't turn it off; these check it's on and working.
// In `tweaks` Surgery is Doctor, in `tweaks-mods` Complex Jobs' Surgeon.
public static partial class TweaksScenarios
{
    private const string ComplexJobsId = "FrozenSnowFox.ComplexJobs";

    private static bool SurgerySplitActive(ScenarioContext context)
    {
        if (!SurgeryOperationsSplit.Active)
        {
            context.Fail("no Operations work type: SplitSurgeryWork is off in this profile, or the split failed at startup");
        }

        return SurgeryOperationsSplit.Active;
    }

    // The work types, the copied work givers, the work tab column, which recipes can fail, and mechs
    private static Task SurgerySplitWiring(
        ScenarioContext context
    )
    {
        if (!SurgerySplitActive(context))
        {
            return Task.CompletedTask;
        }

        var surgery = SurgeryOperationsSplit.Surgery;
        var operations = SurgeryOperationsSplit.Operations;
        var complexJobs = ModsConfig.IsActive(ComplexJobsId);
        var expected = complexJobs ? "FSFSurgeon" : "Doctor";
        context.Check($"Surgery is {expected}: {surgery.defName}", surgery.defName == expected);
        if (complexJobs)
        {
            context.Check($"Complex Jobs' Surgeon reads \"Surgery\": {surgery.labelShort}", surgery.labelShort == "Surgery");
        }

        context.Check($"Operations reads \"Operations\" with no relevant skills: {operations.labelShort}, "
                      + $"{operations.relevantSkills.Count} skills",
            operations.labelShort == "Operations" && operations.relevantSkills.Count == 0);
        var between = DefDatabase<WorkTypeDef>.AllDefs
            .Where(w => w.naturalPriority < surgery.naturalPriority && w.naturalPriority > operations.naturalPriority)
            .Select(w => w.defName)
            .ToList();
        context.Check($"Operations comes right after Surgery in the work tab ({surgery.naturalPriority}, "
                      + $"{operations.naturalPriority}; between: {string.Join(", ", between)})",
            operations.naturalPriority < surgery.naturalPriority && between.Count == 0);
        context.Check("the work tab has an Operations column",
            DefDatabase<PawnColumnDef>.AllDefs.Any(column => column.workType == operations));

        foreach (var name in new[] { "DoBillsMedicalHumanOperation", "DoBillsMedicalAnimalOperation", "TakeToBedToOperate" })
        {
            var original = DefDatabase<WorkGiverDef>.GetNamed(name);
            var copy = DefDatabase<WorkGiverDef>.GetNamedSilentFail($"{SurgeryOperationsSplit.OperationsDefName}_{name}");
            context.Check($"{name} stays in Surgery ({original.workType?.defName}) and has a copy in Operations "
                          + $"({copy?.workType?.defName})",
                surgery.workGiversByPriority.Contains(original) && copy != null && operations.workGiversByPriority.Contains(copy));
        }

        context.Check($"Operations' work givers are only the copies: {string.Join(", ", operations.workGiversByPriority.Select(g => g.defName))}",
            operations.workGiversByPriority.All(g => g.defName.StartsWith(SurgeryOperationsSplit.OperationsDefName)));

        foreach (var (name, canFail) in new[]
                 {
                     ("InstallBionicArm", true), ("RemoveBodyPart", true), ("BloodTransfusion", false),
                     ("ExtractHemogenPack", false), ("Administer_Penoxycyline", false),
                 })
        {
            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(name);
            if (recipe == null)
            {
                context.Fail($"recipe {name} is missing");
                continue;
            }

            context.Check($"{name} {(canFail ? "can fail, so stays in Surgery" : "can't fail, so goes to Operations")}",
                SurgeryOperationsSplit.CanFail(recipe) == canFail);
        }

        var paramedic = DefDatabase<ThingDef>.GetNamed("Mech_Paramedic").race;
        context.Check($"the paramedic, which can do {surgery.defName}, can do Operations: "
                      + string.Join(", ", paramedic.mechEnabledWorkTypes.Select(w => w.defName)),
            paramedic.mechEnabledWorkTypes.Contains(surgery) && paramedic.mechEnabledWorkTypes.Contains(operations));
        return Task.CompletedTask;
    }

    // A patient in bed, with a blood transfusion bill and a bionic arm bill. Asked directly, vanilla's operate-on-humanlikes
    // work giver only starts the arm, and its Operations copy only the transfusion, each alone and with both queued.
    private static async Task SurgerySplitBills(
        ScenarioContext context
    )
    {
        if (!SurgerySplitActive(context))
        {
            return;
        }

        var surgery = SurgeryOperationsSplit.Surgery;
        var operations = SurgeryOperationsSplit.Operations;
        var transfusion = DefDatabase<RecipeDef>.GetNamed("BloodTransfusion");
        var arm = DefDatabase<RecipeDef>.GetNamed("InstallBionicArm");

        var bed = context.Build(ThingDefOf.Bed, 0, 0);
        var patient = context.Colonist(0, 0);
        patient.drafter.Drafted = false;
        patient.needs.rest.CurLevel = 0.1f;
        patient.health.AddHediff(HediffDefOf.BloodLoss).Severity = 0.3f;
        patient.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
        if (!await context.Until($"the patient lies in the bed: {Stage.Describe(patient)}", () => patient.InBed(), 300))
        {
            return;
        }

        // Drafted, so it only does what it's asked here
        var doer = context.Worker(4, 0, surgery, operations);
        doer.drafter.Drafted = true;
        doer.skills.GetSkill(SkillDefOf.Medicine).Level = 15;
        context.Place(ThingDefOf.MedicineIndustrial, 6, 2, stackCount: 5);
        context.Place(ThingDef.Named("BionicArm"), 6, 3);
        context.Place(ThingDefOf.HemogenPack, 6, 4, stackCount: 2);

        var surgeryGiver = (WorkGiver_DoBill)DefDatabase<WorkGiverDef>.GetNamed("DoBillsMedicalHumanOperation").Worker;
        var operationsGiver = (WorkGiver_DoBill)DefDatabase<WorkGiverDef>
            .GetNamed($"{SurgeryOperationsSplit.OperationsDefName}_DoBillsMedicalHumanOperation").Worker;
        var shoulder = patient.health.hediffSet.GetNotMissingParts().First(part => part.def == BodyPartDefOf.Shoulder);

        void Queue(params RecipeDef[] recipes)
        {
            patient.BillStack.Clear();
            foreach (var recipe in recipes)
            {
                HealthCardUtility.CreateSurgeryBill(patient, recipe, recipe == arm ? shoulder : null, sendMessages: false);
            }
        }

        string Starts(WorkGiver_DoBill giver)
        {
            // A failed ingredient search holds a bill back for a while; these searches are meant to be fresh
            foreach (var bill in patient.BillStack.Bills)
            {
                bill.nextTickToSearchForIngredients = 0;
            }

            var job = giver.JobOnThing(doer, patient, forced: true);
            return job?.bill?.recipe?.defName ?? (job == null ? "nothing" : $"a {job.def.defName} job");
        }

        void Expect(string queued, string surgeryStarts, string operationsStarts)
        {
            var bySurgery = Starts(surgeryGiver);
            var byOperations = Starts(operationsGiver);
            context.Check($"with {queued} queued, Surgery starts {surgeryStarts} ({bySurgery}) and Operations starts "
                          + $"{operationsStarts} ({byOperations}); bills: {string.Join(", ", patient.BillStack.Bills.Select(b => b.recipe.defName))}",
                bySurgery == surgeryStarts && byOperations == operationsStarts);
        }

        try
        {
            Queue(transfusion);
            Expect("a transfusion", "nothing", transfusion.defName);
            Queue(arm);
            Expect("a bionic arm", arm.defName, "nothing");
            Queue(transfusion, arm);
            Expect("both", arm.defName, transfusion.defName);
        }
        finally
        {
            patient.BillStack.Clear();
        }
    }

    // What a save gets the first time it loads with the split: the Surgery priority, unless Operations already has one
    private static Task SurgerySplitPriorities(
        ScenarioContext context
    )
    {
        if (!SurgerySplitActive(context))
        {
            return Task.CompletedTask;
        }

        var surgery = SurgeryOperationsSplit.Surgery;
        var operations = SurgeryOperationsSplit.Operations;
        Pawn Worker(int x, int surgeryPriority, int operationsPriority)
        {
            var pawn = context.Worker(x, 0, surgery, operations);
            pawn.drafter.Drafted = true;
            pawn.workSettings.SetPriority(surgery, surgeryPriority);
            pawn.workSettings.SetPriority(operations, operationsPriority);
            return pawn;
        }

        // The copy is made with manual priorities off, as in the test save, and read with them on: it must keep the stored
        // number, not the 3 that GetPriority reads while they're off
        var playSettings = Find.PlaySettings;
        var manual = playSettings.useWorkPriorities;
        try
        {
            playSettings.useWorkPriorities = false;
            var copied = Worker(0, 2, 0);
            var kept = Worker(2, 3, 4);
            var none = Worker(4, 0, 0);
            SurgeryOperationsSplit.CopySurgeryPriority(new List<Pawn> { copied, kept, none });
            playSettings.useWorkPriorities = true;
            context.Check($"Surgery 2 and no Operations gets Operations 2: {copied.workSettings.GetPriority(operations)}",
                copied.workSettings.GetPriority(operations) == 2);
            context.Check($"an Operations priority already set is kept: {kept.workSettings.GetPriority(operations)}",
                kept.workSettings.GetPriority(operations) == 4);
            context.Check($"no Surgery leaves Operations off: {none.workSettings.GetPriority(operations)}",
                none.workSettings.GetPriority(operations) == 0);
        }
        finally
        {
            playSettings.useWorkPriorities = manual;
        }

        return Task.CompletedTask;
    }
}
