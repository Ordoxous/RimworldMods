using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Biotech for Gravship has a "mounted band node" (<c>BfG_BandNode</c>), built over a wall. Every time a save loads, its
/// <c>BandNodeTransform.LoadedGame</c> swaps each vanilla band node for the mounted one if
/// <c>position.GetThingList(map).Count &gt; 1</c>. That's meant to catch a band node on a wall, from before the mounted
/// version existed, but anything else on the cell sets it off: a power conduit, an item, filth, a pawn. On 2026-12-25 the
/// author's band nodes on a MultiFloors level 3 kept turning into mounted ones.
///
/// A transpiler hands that check, in place of the cell's thing list, the same list only when a wall (what a mounted node
/// may be placed over: <c>isPlaceOverableWall</c> or smoothed stone, as <c>GenConstruct.CanPlaceBlueprintOver</c> has
/// it) shares the cell, and an empty one otherwise. Biotech for Gravship's own setting still turns the whole thing off.
/// </summary>
[StaticConstructorOnStartup]
public static class BandNodeWallMount
{
    public static readonly bool Active = ModsConfig.BiotechActive && ModsConfig.IsActive("als.biotechgravship");

    private static readonly List<Thing> Empty = [];

    static BandNodeWallMount()
    {
        if (!Active)
            return;

        new Harmony(typeof(BandNodeWallMount).Namespace).TryPatch(
            AccessTools.Method(AccessTools.TypeByName("als.BfG.BandNodeTransform"), "LoadedGame"),
            "BandNodeTransform.LoadedGame",
            "band nodes sharing a cell with anything are still turned into mounted band nodes",
            transpiler: new HarmonyMethod(typeof(BandNodeWallMount), nameof(Transpiler_LoadedGame))
        );
    }

    public static IEnumerable<CodeInstruction> Transpiler_LoadedGame(IEnumerable<CodeInstruction> instructions)
    {
        var getThingList = AccessTools.Method(typeof(GridsUtility), nameof(GridsUtility.GetThingList));
        var helper = AccessTools.Method(typeof(BandNodeWallMount), nameof(OnlyWithWall));
        var found = false;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.Calls(getThingList))
            {
                yield return new CodeInstruction(OpCodes.Call, helper);
                found = true;
            }
        }

        if (!found)
            Log.Warning("[Tweaks] Biotech for Gravship's band node conversion has no GetThingList, so band nodes sharing a cell with anything are still turned into mounted band nodes.");
    }

    // The cell's things, if one is a wall a mounted band node could hang on; else none, so the band node stays as it is
    public static List<Thing> OnlyWithWall(List<Thing> things)
    {
        if (!TweaksSettings.BandNodeWallMount)
            return things;

        foreach (var thing in things)
        {
            if (thing.def.building is { } building && (building.isPlaceOverableWall || thing.def.IsSmoothed))
                return things;
        }

        return Empty;
    }
}
