using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// World Map in Motion draws a flying gravship's glow, spark and contrail (<c>WMLLife.DrawFlight</c>) at a height above
/// the planet, <c>size * 2.2</c> (many tiles up), to show the ship climbing. Its own debug ship is drawn at that height
/// too, but for a real gravship (<c>drawShip: false</c>) the ship is vanilla's marker, drawn on the surface. Seen at any
/// angle but straight down, the raised effects shift away from the marker by parallax, so the starburst floats
/// several tiles off the ship. The spark and glow are also drawn behind the ship as its exhaust (<c>size * 0.42</c>), and
/// the landing glow ahead of it (<c>size * 0.4</c>). That suits the debug ship, about 7 tiles long, but is about 3 tiles away
/// from vanilla's small marker. This sets the height and both distances to 0 for real gravships, so the effects sit on the
/// marker; the small fixed heights the mod adds on top keep their order.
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
    }

    // DrawFlight(View v, Vector3 from, Vector3 to, float pct, int id, bool drawShip, Faction owner), static
    private const int DrawShipArg = 5;

    // Passes three values through OnMarker:
    // - the effects' height, before it's stored: num11 = num7 * 2.2f * Mathf.Min(num9, num10)
    // - how far the spark and glow are behind the ship: val - normalized2 * (num7 * 0.42f)
    // - how far the landing glow is ahead of it: val + normalized2 * (num7 * 0.4f)
    public static IEnumerable<CodeInstruction> Transpiler_DrawFlight(IEnumerable<CodeInstruction> instructions)
    {
        var matcher = new CodeMatcher(instructions)
            .MatchStartForward(LoadsFloat(2.2f))
            .MatchStartForward(new CodeMatch(i => i.IsStloc()));
        InsertOnMarker(matcher);
        foreach (var factor in new[] { 0.42f, 0.4f })
        {
            // Only these multiply a direction by the size times the factor; the other 0.4s are in effect sizes and colours
            matcher.MatchEndForward(
                LoadsFloat(factor),
                new CodeMatch(OpCodes.Mul),
                new CodeMatch(i => i.opcode == OpCodes.Call && i.operand is MethodInfo { Name: "op_Multiply" })
            );
            InsertOnMarker(matcher);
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
    private static void InsertOnMarker(CodeMatcher matcher)
    {
        if (matcher.IsValid)
        {
            matcher.InsertAndAdvance(
                new CodeInstruction(OpCodes.Ldarg_S, (byte)DrawShipArg),
                CodeInstruction.Call(typeof(WorldMapInMotionGravship), nameof(OnMarker))
            );
        }
    }

    public static float OnMarker(float offset, bool drawShip) =>
        drawShip || !TweaksSettings.WorldMapInMotionGravship ? offset : 0f;
}
