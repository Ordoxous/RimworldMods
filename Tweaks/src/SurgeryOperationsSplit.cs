using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Splits the work type that operates on pawns in two: Surgery keeps the surgeries that can fail, where the surgeon's
/// Medicine skill sets the chance of success, and a new Operations work type, with no relevant skill, takes the ones that
/// can't (blood transfusions, hemogen extraction, administering drugs and the like).
///
/// The surgery work type is Complex Jobs' Surgeon (relabelled "Surgery"), or without it whichever work type holds vanilla's
/// <c>DoBillsMedicalHumanOperation</c> (Doctor). Operations gets a copy of each of its work givers that does bills on
/// pawns or takes patients to bed for them. Both are made in a prefix on <see cref="DefGenerator.GenerateImpliedDefs_PreResolve"/>,
/// before the work tab's columns are generated and work types gather their work givers.
///
/// A surgery can fail when its recipe has a <c>surgeryOutcomeEffect</c> and its worker's <c>ApplyOnPawn</c> reaches
/// <c>Recipe_Surgery.CheckSurgeryFail</c>, read from the IL so modded workers are sorted too. The split is by work giver,
/// not <c>RecipeDef.requiredGiverWorkType</c>: other mods' work givers do the same recipes under other work types (VRE
/// Android operates on androids under Crafting), and a required work type would lock them out. A recipe that already has
/// a required work type is left alone.
/// </summary>
public static class SurgeryOperationsSplit
{
    public const string OperationsDefName = "Ordo_Operations";
    private const string ComplexJobsSurgeon = "FSFSurgeon";
    private const string Lost = "surgery isn't split into Surgery and Operations";

    // The work type keeping the surgeries that can fail, and the new one; both null when the split is off
    public static WorkTypeDef Surgery { get; private set; }
    public static WorkTypeDef Operations { get; private set; }
    public static bool Active => Operations != null;

    // The surgery work type's split work givers, and each Operations copy's original
    private static readonly HashSet<WorkGiverDef> SurgeryGivers = new();
    private static readonly Dictionary<WorkGiverDef, WorkGiverDef> OriginalOf = new();

    // Filled once at startup, then only read
    private static HashSet<RecipeDef> _canFail = new();

    // The work giver whose StartOrResumeBillJob is running on this thread
    [ThreadStatic] private static WorkGiverDef _billGiver;

    private static readonly AccessTools.FieldRef<Pawn_WorkSettings, DefMap<WorkTypeDef, int>> PrioritiesField =
        AccessTools.FieldRefAccess<Pawn_WorkSettings, DefMap<WorkTypeDef, int>>("priorities");

    private static readonly MethodInfo CheckSurgeryFail = AccessTools.Method(typeof(Recipe_Surgery), "CheckSurgeryFail");

    private static readonly Type[] ApplyOnPawnArgs =
        [typeof(Pawn), typeof(BodyPartRecord), typeof(Pawn), typeof(List<Thing>), typeof(Bill)];

    internal static void PatchEarly(Harmony harmony)
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(DefGenerator), nameof(DefGenerator.GenerateImpliedDefs_PreResolve)),
            "DefGenerator.GenerateImpliedDefs_PreResolve", Lost,
            prefix: new HarmonyMethod(Prefix_GenerateImpliedDefs)
        );
    }

    public static void Prefix_GenerateImpliedDefs(bool hotReload)
    {
        // Work types are fixed for the session; a hot reload keeps the ones made at startup
        if (hotReload || Active || !TweaksSettings.SplitSurgeryWork)
        {
            return;
        }

        try
        {
            CreateDefs();
        }
        catch (Exception e)
        {
            Log.Error($"[Tweaks] Couldn't add the Operations work type, so {Lost}: {e}");
        }
    }

    private static void CreateDefs()
    {
        var surgery = DefDatabase<WorkTypeDef>.GetNamedSilentFail(ComplexJobsSurgeon)
                      ?? DefDatabase<WorkGiverDef>.GetNamedSilentFail("DoBillsMedicalHumanOperation")?.workType;
        if (surgery == null)
        {
            Log.Warning($"[Tweaks] Found no work type that operates on pawns, so {Lost}.");
            return;
        }

        var givers = DefDatabase<WorkGiverDef>.AllDefsListForReading
            .Where(g => g.workType == surgery && IsSplit(g))
            .ToList();
        if (givers.Count == 0)
        {
            Log.Warning($"[Tweaks] {surgery.defName} has no work givers for operations, so {Lost}.");
            return;
        }

        var content = LoadedModManager.GetMod<TweaksMod>()?.Content;
        var operations = new WorkTypeDef
        {
            defName = OperationsDefName,
            label = "operations",
            labelShort = "Operations",
            pawnLabel = "Orderly",
            gerundLabel = "Performing operations",
            verb = "Operate on",
            description = "Perform operations that can't fail, such as blood transfusions, hemogen extraction and administering "
                          + "drugs, on colonists, prisoners and animals. Skill makes no difference to the result.",
            naturalPriority = surgery.naturalPriority - 1,
            workTags = surgery.workTags,
            disabledForSlaves = surgery.disabledForSlaves,
            modContentPack = content,
        };
        DefGenerator.AddImpliedDef(operations);

        if (surgery.defName == ComplexJobsSurgeon)
        {
            surgery.labelShort = "Surgery";
            surgery.description = "Perform surgeries that can fail, where the surgeon's Medicine skill sets the chance of "
                                  + "success, on colonists, prisoners and animals.";
        }

        foreach (var giver in givers)
        {
            var copy = Copy(giver, operations, content);
            DefGenerator.AddImpliedDef(copy);
            SurgeryGivers.Add(giver);
            OriginalOf[copy] = giver;
        }

        Surgery = surgery;
        Operations = operations;
    }

    // A work giver that does bills on pawns, or takes patients to bed for them
    private static bool IsSplit(WorkGiverDef giver)
    {
        var giverClass = giver.giverClass;
        if (giverClass == null)
        {
            return false;
        }

        if (typeof(WorkGiver_TakeToBedToOperate).IsAssignableFrom(giverClass))
        {
            return true;
        }

        return typeof(WorkGiver_DoBill).IsAssignableFrom(giverClass)
               && (giver.billGiversAllHumanlikes || giver.billGiversAllAnimals || giver.billGiversAllMechanoids
                   || giver.fixedBillGiverDefs?.Any(d => d.category == ThingCategory.Pawn) == true);
    }

    private static WorkGiverDef Copy(WorkGiverDef original, WorkTypeDef workType, ModContentPack content)
    {
        var copy = (WorkGiverDef)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(original, null);
        copy.defName = $"{OperationsDefName}_{original.defName}";
        copy.workType = workType;
        copy.modContentPack = content;
        copy.fileName = null;
        copy.shortHash = 0;
        copy.index = ushort.MaxValue;
        AccessTools.Field(typeof(WorkGiverDef), "workerInt").SetValue(copy, null);
        return copy;
    }

    // At startup, once defs are resolved
    internal static void Startup()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(SurgeryOperationsSplit).Namespace);
        var bills = harmony.TryPatch(
            AccessTools.Method(typeof(WorkGiver_DoBill), "StartOrResumeBillJob"),
            "WorkGiver_DoBill.StartOrResumeBillJob", Lost,
            prefix: new HarmonyMethod(Prefix_StartOrResumeBillJob),
            finalizer: new HarmonyMethod(Finalizer_StartOrResumeBillJob)
        );
        bills &= harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew)),
            "Bill.PawnAllowedToStartAnew", Lost,
            postfix: new HarmonyMethod(Postfix_PawnAllowedToStartAnew)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.ThingIsUsableBillGiver)),
            "WorkGiver_DoBill.ThingIsUsableBillGiver", "Operations may take patients other mods keep from Surgery",
            postfix: new HarmonyMethod(Postfix_ThingIsUsableBillGiver) { priority = Priority.Last }
        );
        if (!bills)
        {
            return;
        }

        var byWorker = new Dictionary<Type, bool>();
        _canFail = DefDatabase<RecipeDef>.AllDefs
            .Where(r => r.surgeryOutcomeEffect != null && r.workerClass != null)
            .Where(r => byWorker.TryGetValue(r.workerClass, out var fails)
                ? fails
                : byWorker[r.workerClass] = WorkerCanFail(r.workerClass))
            .ToHashSet();

        AddToMechs();
    }

    // Whether the recipe is a surgery that can fail, so Surgery does it rather than Operations
    public static bool CanFail(RecipeDef recipe) => _canFail.Contains(recipe);

    // Gives each pawn their Surgery priority for Operations, unless they already have one or can't do it
    public static void CopySurgeryPriority(IEnumerable<Pawn> pawns)
    {
        if (!Active)
        {
            return;
        }

        foreach (var pawn in pawns)
        {
            var work = pawn.workSettings;
            if (work == null || !work.Initialized || pawn.WorkTypeIsDisabled(Operations) || work.GetPriority(Operations) != 0)
            {
                continue;
            }

            // The stored number: GetPriority reads 3 for any enabled work while manual priorities are off
            var priority = PrioritiesField(work)[Surgery];
            if (priority > 0)
            {
                work.SetPriority(Operations, priority);
            }
        }
    }

    private static bool WorkerCanFail(Type worker)
    {
        try
        {
            return Reaches(AccessTools.Method(worker, nameof(RecipeWorker.ApplyOnPawn), ApplyOnPawnArgs), worker, 0, new HashSet<MethodBase>());
        }
        catch (Exception e)
        {
            // Unreadable: keep it in Surgery, where it was
            Log.Warning($"[Tweaks] Couldn't read {worker.FullName}.ApplyOnPawn, so its surgeries stay in Surgery: {e.Message}");
            return true;
        }
    }

    // Whether method calls CheckSurgeryFail, directly or through the worker's own methods (base.ApplyOnPawn, helpers)
    private static bool Reaches(MethodBase method, Type worker, int depth, HashSet<MethodBase> seen)
    {
        if (method == null || method.IsAbstract || depth > 4 || !seen.Add(method))
        {
            return false;
        }

        foreach (var instruction in PatchProcessor.ReadMethodBody(method))
        {
            if (instruction.Value is not MethodInfo called)
            {
                continue;
            }

            if (called == CheckSurgeryFail)
            {
                return true;
            }

            var declaring = called.DeclaringType;
            if (declaring == null || !typeof(RecipeWorker).IsAssignableFrom(declaring) || !declaring.IsAssignableFrom(worker))
            {
                continue;
            }

            // A virtual call runs the worker's override
            var target = called;
            if (instruction.Key == OpCodes.Callvirt && called.IsVirtual)
            {
                target = AccessTools.Method(worker, called.Name, called.GetParameters().Select(p => p.ParameterType).ToArray())
                         ?? called;
            }

            if (Reaches(target, worker, depth + 1, seen))
            {
                return true;
            }
        }

        return false;
    }

    // Mechs that can do surgery can do operations, at the same priority
    private static void AddToMechs()
    {
        foreach (var thing in DefDatabase<ThingDef>.AllDefs)
        {
            var race = thing.race;
            if (race?.mechEnabledWorkTypes == null || !race.mechEnabledWorkTypes.Contains(Surgery)
                || race.mechEnabledWorkTypes.Contains(Operations))
            {
                continue;
            }

            race.mechEnabledWorkTypes.Add(Operations);
            var priority = race.mechWorkTypePriorities?.FirstOrDefault(p => p.def == Surgery);
            if (priority != null)
            {
                race.mechWorkTypePriorities.Add(new MechWorkTypePriority { def = Operations, priority = priority.priority });
            }
        }
    }

    public static void Prefix_StartOrResumeBillJob(WorkGiver_DoBill __instance, out WorkGiverDef __state)
    {
        __state = _billGiver;
        _billGiver = __instance.def;
    }

    public static void Finalizer_StartOrResumeBillJob(WorkGiverDef __state)
    {
        _billGiver = __state;
    }

    // Surgery's work givers skip bills that can't fail, and Operations' skip those that can
    public static void Postfix_PawnAllowedToStartAnew(Bill __instance, ref bool __result)
    {
        var giver = _billGiver;
        if (!__result || giver == null || __instance is not Bill_Medical || __instance.recipe.requiredGiverWorkType != null)
        {
            return;
        }

        var canFail = _canFail.Contains(__instance.recipe);
        if (OriginalOf.ContainsKey(giver) ? canFail : SurgeryGivers.Contains(giver) && !canFail)
        {
            __result = false;
        }
    }

    // A copy takes the patients its original would. Other mods tell their work givers apart by def (VRE Android keeps
    // androids from DoBillsMedicalHumanOperation), so ask the original's worker, with their patches.
    public static void Postfix_ThingIsUsableBillGiver(WorkGiver_DoBill __instance, Thing thing, ref bool __result)
    {
        if (OriginalOf.TryGetValue(__instance.def, out var original) && original.Worker is WorkGiver_DoBill originalWorker)
        {
            __result = originalWorker.ThingIsUsableBillGiver(thing);
        }
    }
}

[StaticConstructorOnStartup]
internal static class SurgeryOperationsSplitStartup
{
    static SurgeryOperationsSplitStartup() => SurgeryOperationsSplit.Startup();
}

/// <summary>
/// The first time a game runs with Operations, everyone who can do it gets their Surgery priority for it, so a colony
/// that turns the split on doesn't stop giving transfusions. Saved, so priorities set by hand afterwards are kept.
/// </summary>
public class GameComponent_SurgeryOperationsSplit : GameComponent
{
    private bool _operationsInitialized;

    public GameComponent_SurgeryOperationsSplit(Game game)
    {
    }

    public override void FinalizeInit()
    {
        if (_operationsInitialized || !SurgeryOperationsSplit.Active)
        {
            return;
        }

        _operationsInitialized = true;
        SurgeryOperationsSplit.CopySurgeryPriority(PawnsFinder.AllMapsWorldAndTemporary_Alive);
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref _operationsInitialized, "operationsInitialized");
    }
}
