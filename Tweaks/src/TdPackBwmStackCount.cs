using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Stops a "Do until you have X" bill counting every stack of its product almost twice when TD Enhancement Pack and Better
/// Workbench Management are both loaded. Vanilla's <c>RecipeWorkerCounter.CountValidThings(List&lt;Thing&gt;, ...)</c> counts
/// each valid thing as 1, whatever its stack size; vanilla takes that path when the product isn't a counted resource or the
/// bill counts equipped items. Both mods fix it: TD Enhancement Pack's <c>FixCount</c> prefix makes that method sum stack
/// counts, and BWM's <c>RecipeWorkerCounter_CountProducts_Detour.CountProducts</c> adds <c>stackCount - 1</c> for each
/// stack of the bill's own product. Together a stack of 75 counted 149. This transpiler makes BWM's correction 0 while
/// TD's prefix is on that method, so the stack is counted once, by TD.
/// </summary>
[StaticConstructorOnStartup]
public static class TdPackBwmStackCount
{
    private const string CountProductsName = "ImprovedWorkbenches.RecipeWorkerCounter_CountProducts_Detour:CountProducts";
    private const string TdPackHarmonyId = "Uuugggg.rimworld.TD_Enhancement_Pack.main";

    // Read on the first count, after every mod has patched; null until then
    private static bool? tdCountsStacks;

    static TdPackBwmStackCount()
    {
        if (!ModsConfig.IsActive("falconne.BWM") || !ModsConfig.IsActive("MemeGoddess.TDPack"))
            return;

        new Harmony(typeof(TdPackBwmStackCount).Namespace).TryPatch(
            AccessTools.Method(CountProductsName),
            CountProductsName,
            "bills count each stack of their product almost twice (TD Enhancement Pack and Better Workbench Management both correct vanilla's count)",
            transpiler: new HarmonyMethod(typeof(TdPackBwmStackCount), nameof(Transpiler_CountProducts))
        );
    }

    // ldfld Thing.stackCount; ldc.i4.1; sub  ->  ...; call StackCorrection
    public static IEnumerable<CodeInstruction> Transpiler_CountProducts(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var stackCount = AccessTools.Field(typeof(Thing), nameof(Thing.stackCount));
        var correction = AccessTools.Method(typeof(TdPackBwmStackCount), nameof(StackCorrection));
        var list = new List<CodeInstruction>(instructions);
        var replaced = 0;
        for (var i = 2; i < list.Count; i++)
        {
            if (list[i].opcode == OpCodes.Sub && list[i - 1].opcode == OpCodes.Ldc_I4_1 && list[i - 2].LoadsField(stackCount))
            {
                list.Insert(i + 1, new CodeInstruction(OpCodes.Call, correction));
                replaced++;
            }
        }

        if (replaced != 1)
            Log.Warning($"[Tweaks] Found {replaced} stackCount - 1 corrections in {CountProductsName}, expected 1; Better Workbench Management may have changed, so bills may count stacks twice with TD Enhancement Pack.");

        return list;
    }

    /// <summary>BWM's <c>stackCount - 1</c>, or 0 when TD Enhancement Pack already counts the whole stack.</summary>
    public static int StackCorrection(
        int extra
    ) => TdCountsStacks() ? 0 : extra;

    private static bool TdCountsStacks()
    {
        tdCountsStacks ??= Harmony.GetPatchInfo(AccessTools.Method(typeof(RecipeWorkerCounter), nameof(RecipeWorkerCounter.CountValidThings),
                                   [typeof(List<Thing>), typeof(Bill_Production), typeof(ThingDef)]))
                               ?.Prefixes.Any(p => p.owner == TdPackHarmonyId) == true;
        return tdCountsStacks.Value;
    }
}
