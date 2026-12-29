using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// World Map in Motion draws a flying gravship's glow, spark and contrail (<c>WMLLife.DrawFlight</c>) at a height above
/// the planet, <c>size * 2.2</c> (many tiles up), to show the ship climbing. Its own debug ship is drawn at that height
/// too, but for a real gravship (<c>drawShip: false</c>) the ship is vanilla's marker, drawn on the surface. Seen at any
/// angle but straight down, the raised effects shift away from the marker by parallax, so the starburst floats
/// several tiles off the ship. The spark and glow are also drawn behind the ship as its exhaust (<c>size * 0.42</c>), and
/// the landing glow ahead of it (<c>size * 0.4</c>). That suits the debug ship, about 7 tiles long, but is about 3 tiles away
/// from vanilla's small marker. This sets both distances to 0 for real gravships and the height to nearly 0, so the effects sit on
/// the marker; the small fixed heights the mod adds on top keep their order.
/// <para>
/// At launch and landing the mod also draws a lens (<c>WMLAssets.GravLens</c>) that magnifies a snapshot of the screen,
/// taken at render queue 3604 (set in its ShaderDef, so moving the lens itself doesn't change it). Vanilla's marker, at 3550,
/// was in the snapshot and showed up a second time, larger, beside the real one. The marker is now drawn after the lens, so
/// it's not in the snapshot; the ground, roads and settlements still bend.
/// </para>
/// <para>
/// Smoke from settlements (heights up to 0.14, <c>WMLLife.SettlementSmoke</c>) hides whatever is drawn after it and is lower, which cut a hole in the spark at
/// launch and would hide the marker now that it's drawn later. So the marker and the effects are raised to just above the smoke.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class WorldMapInMotionGravship
{
    public static readonly bool Active = ModsConfig.IsActive("choco.worldmapinmotion");

    static WorldMapInMotionGravship()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(WorldMapInMotionGravship).Namespace);
        harmony.TryPatch(
            AccessTools.Method(AccessTools.TypeByName("WorldMapLife.WMLLife"), "DrawFlight"),
            "WorldMapLife.WMLLife.DrawFlight",
            "World Map in Motion's gravship effects still float off the ship",
            transpiler: new HarmonyMethod(typeof(WorldMapInMotionGravship), nameof(Transpiler_DrawFlight))
        );
        harmony.TryPatch(
            AccessTools.PropertyGetter(typeof(Gravship), nameof(Gravship.Material)),
            "Gravship.Material",
            "World Map in Motion's lens shows a second gravship marker at launch and landing",
            postfix: new HarmonyMethod(typeof(WorldMapInMotionGravship), nameof(Postfix_Material))
        );
    }

    // DrawFlight(View v, Vector3 from, Vector3 to, float pct, int id, bool drawShip, Faction owner), static
    private const int DrawShipArg = 5;

    // Passes the effects' height through AboveSmoke, and two distances through OnMarker:
    // - the height, before it's stored: num11 = num7 * 2.2f * Mathf.Min(num9, num10)
    // - how far the spark and glow are behind the ship: val - normalized2 * (num7 * 0.42f)
    // - how far the landing glow is ahead of it: val + normalized2 * (num7 * 0.4f)
    public static IEnumerable<CodeInstruction> Transpiler_DrawFlight(IEnumerable<CodeInstruction> instructions)
    {
        var matcher = new CodeMatcher(instructions)
            .MatchStartForward(LoadsFloat(2.2f))
            .MatchStartForward(new CodeMatch(i => i.IsStloc()));
        InsertOnMarker(matcher, nameof(AboveSmoke));
        foreach (var factor in new[] { 0.42f, 0.4f })
        {
            // Only these multiply a direction by the size times the factor; the other 0.4s are in effect sizes and colours
            matcher.MatchEndForward(
                LoadsFloat(factor),
                new CodeMatch(OpCodes.Mul),
                new CodeMatch(i => i.opcode == OpCodes.Call && i.operand is MethodInfo { Name: "op_Multiply" })
            );
            InsertOnMarker(matcher, nameof(OnMarker));
        }

        if (matcher.IsInvalid)
        {
            Log.Warning("[Tweaks] World Map in Motion's DrawFlight has changed; its gravship effects still float off the ship.");
            return instructions;
        }

        return matcher.InstructionEnumeration();
    }

    private static CodeMatch LoadsFloat(float value) =>
        new(i => i.opcode == OpCodes.Ldc_R4 && i.operand is float f && f == value);

    // Wraps the float on the stack before the matched instruction
    private static void InsertOnMarker(CodeMatcher matcher, string method)
    {
        if (matcher.IsValid)
        {
            matcher.InsertAndAdvance(
                new CodeInstruction(OpCodes.Ldarg_S, (byte)DrawShipArg),
                CodeInstruction.Call(typeof(WorldMapInMotionGravship), method)
            );
        }
    }

    public static float OnMarker(float offset, bool drawShip) =>
        drawShip || !TweaksSettings.WorldMapInMotionGravship ? offset : 0f;

    // Heights above the planet. The marker's is 0.03 plus up to 0.01 (WorldObject.Draw), so 0.15 to 0.16 when raised; the
    // spark is 0.035 above the effects' height, so 0.165
    private const float EffectsHeight = 0.13f;
    private const float MarkerRaise = 0.12f;

    public static float AboveSmoke(float height, bool drawShip) =>
        drawShip || !TweaksSettings.WorldMapInMotionGravship ? height : EffectsHeight;

    // After the lens (3604) and the effects' glow and contrail (3605), and before the spark (3607)
    private const int MarkerQueue = 3606;

    private static float? defRaise;

    // WorldObject.Draw reads the material just before the def's raise, so both are set here and follow the setting
    public static void Postfix_Material(Gravship __instance, ref Material __result)
    {
        defRaise ??= __instance.def.drawAltitudeOffset;
        var on = TweaksSettings.WorldMapInMotionGravship;
        __instance.def.drawAltitudeOffset = defRaise.Value + (on ? MarkerRaise : 0f);
        if (on && __result != null)
        {
            __result = MaterialPool.MatFrom(__instance.def.texture, __result.shader, __result.color, MarkerQueue);
        }
    }
}
