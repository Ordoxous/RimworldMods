using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Everybody_Gets_One;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// "One per adult (+ X)", a bill mode beside Everybody Gets One's "One per person (+ X)" that leaves out children and babies,
/// for adult clothes, weapons and the like.
/// - Everybody Gets One compares a bill's mode with its own <c>TD_PersonCount</c> in a dozen small methods, and Nice Bill
///   Tab's + and - buttons compare its name. In each, a transpiler passes the mode through <see cref="AsPersonMode"/> (or
///   <see cref="AsPersonModeName"/>) just before the comparison, so the new mode does all that one per person does.
/// - Only who counts differs: of the people the bill's person counter finds, which the player can edit as for the other modes,
///   those at the adult life stage. Gear worn or carried counts only on them too, or a rifle a child carries would leave an
///   adult without one.
/// </summary>
[StaticConstructorOnStartup]
public static class OnePerAdult
{
    private const string Ego = "Everybody_Gets_One.";
    private const string NiceBillTab = "NiceBillTab.TabBillsDrawer:";
    private const string PersonModeName = "TD_PersonCount";

    // Every comparison with TD_PersonCount, other than the menu's own options
    private static readonly string[] EgoComparisons =
    [
        "Extensions:TargetCount",
        "Extensions:UnpauseWhenYouHave",
        "CountEquippedCountsPersonCounter:FreeColonistsSpawnedOrCountedPawns",
        "OrPersonCount_Transpiler:IsAnyTargetMode",
        "OrPersonCount_Transpiler:IsAnyPauseMode",
        "ShouldDoNow_Patch:Prefix",
        "CanUnpause_Patch:Prefix",
        "RepeatInfoText_Patch:Prefix",
        "DoConfigInterface_Patch:ActuallyMax",
        "DoConfigInterface_Patch:ActualTargetCountAdjustment",
        "Dialog_BillConfig_Patch:ActualTargetCountAdjustment",
        "InsertFindLibEditorButton:Prefix"
    ];

    private static readonly BillRepeatModeDef Mode = DefDatabase<BillRepeatModeDef>.GetNamedSilentFail("Ordo_OnePerAdult");
    private static readonly BillRepeatModeDef PersonMode = DefDatabase<BillRepeatModeDef>.GetNamedSilentFail(PersonModeName);

    static OnePerAdult()
    {
        if (!ModsConfig.IsActive("Memegoddess.EverybodyGetsOne") || Mode == null)
            return;
        if (PersonMode == null)
        {
            Log.Warning($"[Tweaks] Everybody Gets One has no {PersonModeName} bill mode any more, so \"One per adult\" isn't offered.");
            return;
        }

        var harmony = new Harmony(typeof(OnePerAdult).Namespace);
        var comparison = new HarmonyMethod(typeof(OnePerAdult), nameof(Transpiler_Comparison));
        var works = harmony.TryPatch(
            AccessTools.Method(Ego + "PersonCountWorldComp:CountFor"),
            Ego + "PersonCountWorldComp.CountFor",
            "\"One per adult\" bills aren't offered",
            postfix: new HarmonyMethod(typeof(OnePerAdult), nameof(Postfix_CountFor))
        );
        works &= harmony.TryPatch(
            AccessTools.Method(Ego + "CountEquippedCountsPersonCounter:FreeColonistsSpawnedOrCountedPawns"),
            Ego + "CountEquippedCountsPersonCounter.FreeColonistsSpawnedOrCountedPawns",
            "\"One per adult\" bills aren't offered",
            postfix: new HarmonyMethod(typeof(OnePerAdult), nameof(Postfix_CountedPawns))
        );
        foreach (var name in EgoComparisons)
            works &= harmony.TryPatch(AccessTools.Method(Ego + name), Ego + name, "\"One per adult\" bills aren't offered", transpiler: comparison);

        if (works)
        {
            harmony.TryPatch(
                AccessTools.Method(Ego + "MakeConfigFloatMenu_Patch:InsertMode"),
                Ego + "MakeConfigFloatMenu_Patch.InsertMode",
                "\"One per adult\" isn't in the menu of a bill's modes",
                postfix: new HarmonyMethod(typeof(OnePerAdult), nameof(Postfix_InsertMode))
            );
        }

        if (ModsConfig.IsActive("Andromeda.NiceBillTab"))
        {
            foreach (var name in new[] { "MinusAction", "PlusAction" })
                harmony.TryPatch(AccessTools.Method(NiceBillTab + name), NiceBillTab + name, "Nice Bill Tab's + and - do nothing on \"One per adult\" bills", transpiler: comparison);
        }
    }

    // mode == TD_PersonCount  ->  AsPersonMode(mode) == TD_PersonCount, and the same for the mode's defName
    public static IEnumerable<CodeInstruction> Transpiler_Comparison(
        IEnumerable<CodeInstruction> instructions,
        MethodBase original
    )
    {
        var personMode = AccessTools.Field(Ego + "RepeatModeDefOf:" + PersonModeName);
        var defName = AccessTools.Field(typeof(Def), nameof(Def.defName));
        var found = false;
        CodeInstruction previous = null;
        foreach (var instruction in instructions)
        {
            string convert = null;
            if (personMode != null && instruction.LoadsField(personMode))
                convert = nameof(AsPersonMode);
            else if (instruction.opcode == OpCodes.Ldstr && instruction.operand is PersonModeName && previous?.LoadsField(defName) == true)
                convert = nameof(AsPersonModeName);

            if (convert != null)
            {
                found = true;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(OnePerAdult), convert)).MoveLabelsFrom(instruction);
            }

            yield return instruction;
            previous = instruction;
        }

        if (!found)
            Log.Warning($"[Tweaks] {original.DeclaringType?.Name}.{original.Name} no longer tests for {PersonModeName}, so \"One per adult\" bills may not work right.");
    }

    public static BillRepeatModeDef AsPersonMode(
        BillRepeatModeDef mode
    ) => mode == Mode ? PersonMode : mode;

    public static string AsPersonModeName(
        string mode
    ) => mode == Mode.defName ? PersonModeName : mode;

    public static void Postfix_CountFor(
        Bill_Production bill,
        ref int __result
    )
    {
        if (bill.repeatMode == Mode)
            __result = CountAdults(bill);
    }

    // CountFor has just run the search
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CountAdults(
        Bill_Production bill
    ) => bill.GetPersonCounter().result.allThings.Count(thing => thing is Pawn pawn && IsAdult(pawn));

    // A new list each call for the per-person modes, so it's filtered in place
    public static void Postfix_CountedPawns(
        Bill_Production bill,
        List<Pawn> __result
    )
    {
        if (bill.repeatMode == Mode)
            __result.RemoveAll(pawn => !IsAdult(pawn));
    }

    private static bool IsAdult(
        Pawn pawn
    ) => pawn.DevelopmentalStage.Adult();

    public static void Postfix_InsertMode(
        List<FloatMenuOption> __result,
        Bill_Production bill
    )
    {
        var option = new FloatMenuOption(Mode.LabelCap, () =>
        {
            if (bill.recipe.WorkerCounter.CanCountProducts(bill))
                bill.repeatMode = Mode;
            else
                Messages.Message("RecipeCannotHaveTargetCount".Translate(), MessageTypeDefOf.RejectInput, historical: false);
        });
        string person = PersonMode.LabelCap;
        __result.Insert(__result.FindIndex(other => other.Label == person) + 1, option);
    }
}
