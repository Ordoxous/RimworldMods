using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Brings back Better Workbench Management's "Count additional items" for Everybody Gets One's bill modes ("X per person",
/// "One per person + X"). BWM's <c>BillConfig_DoWindowContents_Patch.DrawFilters</c> draws the button only when
/// <c>repeatMode == BillRepeatModeDefOf.TargetCount</c>, and Everybody Gets One transpiles that test into its
/// <c>OrPersonCount_Transpiler.IsAnyPauseMode</c>. It looks for the test as a <c>bne.un</c>/<c>beq</c> branch, but the
/// unofficial 1.7 port of BWM is a Debug build, where the test compiles to <c>ceq</c> stored in a local, so its transpiler
/// matches nothing and the button is hidden in those modes. This transpiler replaces that <c>ceq</c> with a call to the same
/// method of Everybody Gets One, so the two mods agree on which modes count as "until you have X".
/// </summary>
[StaticConstructorOnStartup]
public static class EverybodyGetsOneBwmFilter
{
    private const string DrawFiltersName = "ImprovedWorkbenches.BillConfig_DoWindowContents_Patch:DrawFilters";
    private const string AnyModeName = "Everybody_Gets_One.OrPersonCount_Transpiler:IsAnyPauseMode";

    private static MethodInfo anyMode;

    static EverybodyGetsOneBwmFilter()
    {
        if (!ModsConfig.IsActive("falconne.BWM") || !ModsConfig.IsActive("Memegoddess.EverybodyGetsOne"))
            return;

        // By name, so Tweaks needs no reference to either mod's assembly
        anyMode = AccessTools.Method(AnyModeName, new[] { typeof(BillRepeatModeDef), typeof(BillRepeatModeDef) });
        if (anyMode == null || anyMode.ReturnType != typeof(bool))
        {
            Log.Warning($"[Tweaks] Found no {AnyModeName}, so Better Workbench Management's \"Count additional items\" stays hidden in Everybody Gets One's bill modes.");
            return;
        }

        new Harmony(typeof(EverybodyGetsOneBwmFilter).Namespace).TryPatch(
            AccessTools.Method(DrawFiltersName),
            DrawFiltersName,
            "Better Workbench Management's \"Count additional items\" is hidden in Everybody Gets One's bill modes",
            transpiler: new HarmonyMethod(typeof(EverybodyGetsOneBwmFilter), nameof(Transpiler_DrawFilters))
        );
    }

    // ldfld Bill_Production.repeatMode; ldsfld BillRepeatModeDefOf.TargetCount; ceq  ->  ...; call IsAnyPauseMode
    public static IEnumerable<CodeInstruction> Transpiler_DrawFilters(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var repeatMode = AccessTools.Field(typeof(Bill_Production), nameof(Bill_Production.repeatMode));
        var targetCount = AccessTools.Field(typeof(BillRepeatModeDefOf), nameof(BillRepeatModeDefOf.TargetCount));
        var list = new List<CodeInstruction>(instructions);
        var replaced = 0;
        for (var i = 2; i < list.Count; i++)
        {
            if (list[i].opcode == OpCodes.Ceq && list[i - 1].LoadsField(targetCount) && list[i - 2].LoadsField(repeatMode))
            {
                list[i] = new CodeInstruction(OpCodes.Call, anyMode).MoveLabelsFrom(list[i]);
                replaced++;
            }
        }

        if (replaced == 0)
            Log.Warning($"[Tweaks] Found no repeatMode == TargetCount test in {DrawFiltersName}; Better Workbench Management may have changed, so its \"Count additional items\" may stay hidden in Everybody Gets One's bill modes.");

        return list;
    }
}
