using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// World Map in Motion draws a flying gravship's glow, spark and contrail (<c>WMLLife.DrawFlight</c>) at a height above
/// the planet, <c>size * 2.2</c> (many tiles up), to show the ship climbing. Its own debug ship is drawn at that height
/// too, but for a real gravship (<c>drawShip: false</c>) the ship is vanilla's marker, drawn on the surface. Seen at any
/// angle but straight down, the raised effects shift away from the marker by parallax, so the starburst floats
/// several tiles off the ship. This sets that height to 0 for real gravships, so the effects sit on the marker; the
/// small fixed offsets the mod adds on top keep their order.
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

    // The effects' height: num11 = num7 * 2.2f * Mathf.Min(num9, num10). Passes it through Height before it's stored.
    public static IEnumerable<CodeInstruction> Transpiler_DrawFlight(IEnumerable<CodeInstruction> instructions)
    {
        var matcher = new CodeMatcher(instructions)
            .MatchStartForward(new CodeMatch(i => i.opcode == OpCodes.Ldc_R4 && i.operand is float f && f == 2.2f))
            .MatchStartForward(new CodeMatch(i => i.IsStloc()));
        if (matcher.IsInvalid)
        {
            Log.Warning("[Tweaks] World Map in Motion's DrawFlight has changed; its gravship effects still float off the ship.");
            return instructions;
        }

        return matcher
            .Insert(
                new CodeInstruction(OpCodes.Ldarg_S, (byte)DrawShipArg),
                CodeInstruction.Call(typeof(WorldMapInMotionGravship), nameof(Height))
            )
            .InstructionEnumeration();
    }

    public static float Height(float height, bool drawShip) =>
        drawShip || !TweaksSettings.WorldMapInMotionGravship ? height : 0f;
}
