using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;
using Verse.AI;

namespace Ordo.IngredientStaging;

[StaticConstructorOnStartup]
public static class Patches
{
    private const string LogPrefix = "[IngredientStaging]";

    static Patches()
    {
        AddCompToBenches();

        var harmony = new Harmony(typeof(Patches).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.TryFindBestIngredientsHelper)),
            "WorkGiver_DoBill.TryFindBestIngredientsHelper",
            "crafters don't see staged ingredients and fetch everything from storage",
            transpiler: new HarmonyMethod(typeof(Patches), nameof(IngredientsHelper_Transpiler))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Toils_Recipe), nameof(Toils_Recipe.CalculateIngredients)),
            "Toils_Recipe.CalculateIngredients",
            "staged ingredients made into an unfinished thing stay in the bench as well",
            postfix: new HarmonyMethod(typeof(Patches), nameof(CalculateIngredients_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.ExposeData)),
            "Bill.ExposeData",
            "bills forget \"Pre-stage ingredients\" when the game is saved",
            postfix: new HarmonyMethod(typeof(Patches), nameof(BillExposeData_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.Clone)),
            "Bill.Clone",
            "copied bills don't keep \"Pre-stage ingredients\"",
            postfix: new HarmonyMethod(typeof(Patches), nameof(BillClone_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents)),
            "Dialog_BillConfig.DoWindowContents",
            "there's no \"Pre-stage ingredients\" checkbox in the bill's details",
            postfix: new HarmonyMethod(typeof(Patches), nameof(BillConfig_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ResourceCounter), nameof(ResourceCounter.UpdateResourceCounts)),
            "ResourceCounter.UpdateResourceCounts",
            "staged items are missing from the resource readout and from \"Do until X\" bills that read it",
            postfix: new HarmonyMethod(typeof(Patches), nameof(UpdateResourceCounts_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(RecipeWorkerCounter), nameof(RecipeWorkerCounter.CountProducts)),
            "RecipeWorkerCounter.CountProducts",
            "\"Do until X\" bills with hit point, quality or stuff limits don't count staged items",
            postfix: new HarmonyMethod(typeof(Patches), nameof(CountProducts_Postfix))
        );
        BetterWorkbenchManagement.Patch(harmony);
        IClearlyHaveEnough.Patch(harmony);
        StagedBillIcon.Patch(harmony);
    }

    private static void UpdateResourceCounts_Postfix(
        ResourceCounter __instance
    ) => ResourceCounts.AddStaged(__instance);

    private static void CountProducts_Postfix(
        RecipeWorkerCounter __instance,
        Bill_Production bill,
        ref int __result
    ) => __result = ResourceCounts.AddStagedProducts(__instance, bill, __result);

    private static void BillExposeData_Postfix(
        Bill __instance
    ) => BillStaging.ExposeFlag(__instance);

    private static void BillClone_Postfix(
        Bill __instance,
        Bill __result
    ) => BillStaging.CopyFlag(__instance, __result);

    private static void BillConfig_Postfix(
        Dialog_BillConfig __instance,
        Rect inRect
    ) => BillConfigCheckbox.Draw(__instance.bill, inRect);

    // Every workbench but those that hold things already: Biotech's autonomous benches, and any modded bench that is a
    // container itself, whose container vanilla would find before ours
    private static bool IsStagingBench(
        ThingDef def
    ) => def.thingClass != null
         && typeof(Building_WorkTable).IsAssignableFrom(def.thingClass)
         && !typeof(Building_WorkTableAutonomous).IsAssignableFrom(def.thingClass)
         && !typeof(IThingHolder).IsAssignableFrom(def.thingClass);

    // In code rather than an XML patch, since XPath can't tell which thing classes derive from Building_WorkTable. A def
    // reload throws the added comps away and nothing adds them again, so restart after ordo/hot_reload_defs.
    private static void AddCompToBenches()
    {
        var added = 0;
        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!IsStagingBench(def) || def.HasComp(typeof(CompIngredientStaging)))
            {
                continue;
            }

            def.comps ??= new List<CompProperties>();
            def.comps.Add(new CompProperties_IngredientStaging());
            added++;
        }

        Log.Message($"{LogPrefix} Staging added to {added} workbenches.");
    }

    // Puts the bill's staged ingredients into the set vanilla chooses from, right after it clears the set, as it puts in
    // an autonomous bench's contents. The crafter then uses them in place and fetches only what's missing.
    private static IEnumerable<CodeInstruction> IngredientsHelper_Transpiler(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var codes = instructions.ToList();
        var processedThings = AccessTools.Field(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.processedThings));
        var closureType = (codes.FirstOrDefault()?.operand as ConstructorInfo)?.DeclaringType;
        var billGiver = closureType == null ? null : AccessTools.Field(closureType, "billGiver");
        var pawn = closureType == null ? null : AccessTools.Field(closureType, "pawn");
        var closureLocal = codes.Count > 1 && codes[1].IsStloc() ? codes[1].LocalIndex() : -1;
        var insertAt = -1;
        for (var i = 0; i < codes.Count - 1; i++)
        {
            if (codes[i].LoadsField(processedThings) && codes[i + 1].operand is MethodInfo { Name: "Clear" })
            {
                insertAt = i + 2;
                break;
            }
        }

        if (billGiver == null || pawn == null || closureLocal < 0 || insertAt < 0)
        {
            Log.Error($"{LogPrefix} WorkGiver_DoBill.TryFindBestIngredientsHelper has changed, so crafters don't see staged ingredients and fetch everything from storage.");
            return codes;
        }

        codes.InsertRange(insertAt, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0), // thingValidator, whose closure holds the bill
            CodeInstruction.LoadLocal(closureLocal),
            new CodeInstruction(OpCodes.Ldfld, billGiver),
            CodeInstruction.LoadLocal(closureLocal),
            new CodeInstruction(OpCodes.Ldfld, pawn),
            CodeInstruction.Call(typeof(Patches), nameof(AddStaged))
        });
        return codes;
    }

    // The bill a search is for, read off the closure of its thing validator. Vanilla's production search makes that
    // validator from a lambda over the bill; TryFindBestBillIngredients, which holds the bill, is small enough to be
    // inlined, so it can't be patched to pass it.
    private static readonly Dictionary<Type, FieldInfo> BillFields = new();

    private static Bill BillOf(
        Predicate<Thing> thingValidator
    )
    {
        var closure = thingValidator?.Target;
        if (closure == null)
        {
            return null;
        }

        var type = closure.GetType();
        if (!BillFields.TryGetValue(type, out var field))
        {
            field = AccessTools.GetDeclaredFields(type).FirstOrDefault(f => typeof(Bill).IsAssignableFrom(f.FieldType));
            BillFields[type] = field;
        }

        return field?.GetValue(closure) as Bill;
    }

    public static void AddStaged(
        Predicate<Thing> thingValidator,
        Thing billGiver,
        Pawn pawn
    )
    {
        var comp = CompIngredientStaging.For(billGiver);
        if (comp?.StagedFor == null || (comp.Staged.Count == 0 && comp.Incoming == null) || comp.StagedFor != BillOf(thingValidator))
        {
            return;
        }

        // Vanilla sorts what it chooses from by distance from this cell, reading Position, which an item in a container
        // keeps from wherever it last stood. At the cell itself, the staged items come first.
        var root = WorkGiver_DoBill.GetBillGiverRootCell(billGiver, pawn);
        foreach (var thing in comp.Staged)
        {
            AddCandidate(thing, root);
        }

        if (comp.Incoming != null)
        {
            AddCandidate(comp.Incoming, root);
        }
    }

    private static void AddCandidate(
        Thing thing,
        IntVec3 root
    )
    {
        thing.Position = root;
        WorkGiver_DoBill.relevantThings.Add(thing);
    }

    private static readonly List<CompIngredientStaging> TakenFrom = new();

    // For a recipe with an unfinished thing, vanilla despawns the ingredients it took and keeps them in the unfinished
    // thing; one in a container isn't spawned, so it would stay in the bench as well. Taking them out here covers that, and
    // is harmless for the other recipes, which destroy their ingredients next.
    private static void CalculateIngredients_Postfix(
        List<Thing> __result
    )
    {
        if (__result == null)
        {
            return;
        }

        foreach (var thing in __result)
        {
            if (thing.holdingOwner?.Owner is CompIngredientStaging comp)
            {
                thing.holdingOwner.Remove(thing);
                if (!TakenFrom.Contains(comp))
                {
                    TakenFrom.Add(comp);
                }
            }
        }

        // Once per bench, after all its ingredients are taken
        foreach (var comp in TakenFrom)
        {
            comp.ContentsChanged();
        }

        TakenFrom.Clear();
    }
}
