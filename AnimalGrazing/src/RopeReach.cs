using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.AnimalGrazing;

/// <summary>
/// How far an animal tied to a grazing post may go from it. The game hard-codes 8 cells for any
/// animal tied to a spot (<see cref="Pawn_RopeTracker.RopeLength" />): in the food search, the flee
/// check, and the roped wander radius (6, two inside it). These patches use the post's reach instead,
/// and leave every other tied animal at 8.
/// </summary>
public static class RopeReach
{
    public const float Vanilla = Pawn_RopeTracker.RopeLength;
    public const float Min = 3f;
    public const float Max = 15f;

    // JobGiver_WanderRoped's own radius, two cells inside the rope
    private const float VanillaWanderRadius = 6f;
    private const float WanderInset = Vanilla - VanillaWanderRadius;

    // The animal whose food FoodUtility.BestFoodSourceOnMap is looking for, for its validator lambda, which only sees it
    // through a captured local
    [ThreadStatic]
    private static Pawn foodGetter;

    private static readonly MethodInfo InHorDistOf = AccessTools.Method(typeof(IntVec3), nameof(IntVec3.InHorDistOf), new[] { typeof(IntVec3), typeof(float) });

    /// <summary>The reach of the grazing post <paramref name="pawn" /> is tied to, or the game's 8 otherwise.</summary>
    public static float For(Pawn pawn) => PostRopedTo(pawn)?.Reach ?? Vanilla;

    // By the rope, not the post's list: tying ends the animal's job, and the game picks its next one before the post has it listed
    private static CompGrazingPost PostRopedTo(Pawn pawn) =>
        GrazingUtility.PostTiedTo(pawn) ?? (pawn.roping is { IsRopedToSpot: true } roping && pawn.Spawned
            ? roping.RopedToSpot.GetEdifice(pawn.Map)?.GetComp<CompGrazingPost>()
            : null);

    public static float ForFoodGetter() => foodGetter == null ? Vanilla : For(foodGetter);

    public static void Apply(Harmony harmony)
    {
        var food = AccessTools.Method(typeof(FoodUtility), nameof(FoodUtility.BestFoodSourceOnMap));
        var lambdas = MethodsUsingRopeLength(typeof(FoodUtility)).ToList();
        if (food != null && lambdas.Count > 0
            && harmony.TryPatch(food, "FoodUtility.BestFoodSourceOnMap", "grazing animals eat within 8 cells whatever their post's reach",
                prefix: new HarmonyMethod(BestFoodSource_Prefix), finalizer: new HarmonyMethod(BestFoodSource_Finalizer)))
        {
            foreach (var lambda in lambdas)
                harmony.TryPatch(lambda, $"FoodUtility.{lambda.Name}", "grazing animals eat within 8 cells whatever their post's reach",
                    transpiler: new HarmonyMethod(FoodValidator_Transpiler));
        }
        else
        {
            Log.Warning("[AnimalGrazing] Couldn't find the roped-animal food check in FoodUtility, so grazing animals eat within 8 cells whatever their post's reach.");
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(CellFinderLoose), nameof(CellFinderLoose.CanFleeToLocation)),
            "CellFinderLoose.CanFleeToLocation",
            "grazing animals flee within 8 cells whatever their post's reach",
            transpiler: new HarmonyMethod(CanFleeToLocation_Transpiler)
        );

        harmony.TryPatch(
            AccessTools.Method(typeof(JobGiver_WanderRoped), nameof(JobGiver_WanderRoped.TryGiveJob)),
            "JobGiver_WanderRoped.TryGiveJob",
            "grazing animals wander within 6 cells whatever their post's reach",
            prefix: new HarmonyMethod(WanderRoped_Prefix),
            finalizer: new HarmonyMethod(WanderRoped_Finalizer)
        );
    }

    /// <summary>Methods declared in <paramref name="type" /> or its nested types that compare a distance against 8 with InHorDistOf.</summary>
    private static IEnumerable<MethodInfo> MethodsUsingRopeLength(Type type)
    {
        var types = new List<Type> { type };
        types.AddRange(type.GetNestedTypes(AccessTools.all));
        foreach (var candidate in types)
        {
            foreach (var method in AccessTools.GetDeclaredMethods(candidate))
            {
                if (method.IsAbstract || method.ContainsGenericParameters)
                    continue;
                List<CodeInstruction> code;
                try
                {
                    code = PatchProcessor.GetOriginalInstructions(method);
                }
                catch
                {
                    continue;
                }
                if (IndexOfRopeLength(code) >= 0 && method.DeclaringType != type)
                    yield return method;
            }
        }
    }

    // The ldc.r4 8 loaded right before a call to IntVec3.InHorDistOf(IntVec3, float)
    private static int IndexOfRopeLength(List<CodeInstruction> code)
    {
        for (var i = 0; i + 1 < code.Count; i++)
            if (code[i].opcode == OpCodes.Ldc_R4 && code[i].operand is float value && Math.Abs(value - Vanilla) < 0.001f && code[i + 1].Calls(InHorDistOf))
                return i;
        return -1;
    }

    private static IEnumerable<CodeInstruction> FoodValidator_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var index = IndexOfRopeLength(code);
        if (index < 0)
        {
            Log.Warning("[AnimalGrazing] The food check's rope length has moved, so grazing animals eat within 8 cells whatever their post's reach.");
            return code;
        }
        code[index] = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RopeReach), nameof(ForFoodGetter))).MoveLabelsFrom(code[index]);
        return code;
    }

    private static IEnumerable<CodeInstruction> CanFleeToLocation_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var index = IndexOfRopeLength(code);
        if (index < 0)
        {
            Log.Warning("[AnimalGrazing] The flee check's rope length has moved, so grazing animals flee within 8 cells whatever their post's reach.");
            return code;
        }
        // CanFleeToLocation(Pawn pawn, IntVec3 location): the pawn is argument 0
        var load = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[index]);
        code[index] = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RopeReach), nameof(For)));
        code.Insert(index, load);
        return code;
    }

    private static void BestFoodSource_Prefix(
        Pawn getter,
        out Pawn __state
    )
    {
        __state = foodGetter;
        foodGetter = getter;
    }

    private static Exception BestFoodSource_Finalizer(
        Exception __exception,
        Pawn __state
    )
    {
        foodGetter = __state;
        return __exception;
    }

    // Think tree nodes are shared by every pawn, so the radius is set for this call and put back after it
    private static void WanderRoped_Prefix(
        JobGiver_WanderRoped __instance,
        Pawn pawn
    )
    {
        __instance.wanderRadius = Math.Max(1f, For(pawn) - WanderInset);
    }

    private static Exception WanderRoped_Finalizer(
        Exception __exception,
        JobGiver_WanderRoped __instance,
        Pawn pawn,
        ref Job __result
    )
    {
        __instance.wanderRadius = VanillaWanderRadius;
        if (__exception == null)
            KeepInReach(pawn, ref __result);
        return __exception;
    }

    // Other mods redirect wandering without a look at the rope: Mount Ownership sends a mount back to where its rider parked
    // it, which walked tied animals across the map on a stretched rope
    private static void KeepInReach(
        Pawn pawn,
        ref Job job
    )
    {
        if (job == null || job.def != JobDefOf.GotoWander || PostRopedTo(pawn) is not { } post || !pawn.roping.IsRopedToSpot
            || job.targetA.Cell.InHorDistOf(post.parent.Position, post.Reach))
            return;
        var cell = RCellFinder.RandomWanderDestFor(pawn, post.parent.Position, Math.Max(1f, post.Reach - WanderInset), (_, _, _) => true, Danger.None);
        if (cell.IsValid)
        {
            job.targetA = cell;
            return;
        }
        job = JobMaker.MakeJob(JobDefOf.Wait_Wander);
        job.expiryInterval = 150;
    }
}
