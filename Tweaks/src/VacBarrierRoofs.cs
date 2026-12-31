using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Vanilla Gravship Expanded's vac barrier roof lets ships and light through: it patches <c>RoofGrid.Roofed</c> to not count
/// it. Complementary Odyssey has a roof of its own that does the same, and swaps the roof checks of launches, landing
/// areas, trade drops, turrets, solar panels, light and more for its own helpers. Those read the roof itself, so they
/// know only its own roof, and with both mods active Gravship Expanded's blocked a shuttle's launch.
///
/// The helpers' "roofed" now also needs the game's own <c>Roofed</c> to agree, with whatever other mods patched into it.
/// Complementary Odyssey's own roof is unchanged: the helpers already answer "not roofed" for it. Its helper for vacuum
/// (<c>PoweredGridRoofed</c>) is left alone, since both roofs keep air in.
/// </summary>
[StaticConstructorOnStartup]
public static class VacBarrierRoofs
{
    public static readonly bool Active =
        ModsConfig.IsActive("MrHydralisk.ComplementaryOdyssey") && ModsConfig.IsActive("vanillaexpanded.gravship");

    static VacBarrierRoofs()
    {
        if (!Active)
            return;

        const string helpers = "ComplementaryOdyssey.ComplementaryOdysseyUtility";
        const string lost = "Vanilla Gravship Expanded's vac barrier roofs block shuttle launches with Complementary Odyssey";
        var type = AccessTools.TypeByName(helpers);
        var harmony = new Harmony(typeof(VacBarrierRoofs).Namespace);
        harmony.TryPatch(
            type == null ? null : AccessTools.Method(type, "Roofed", new[] { typeof(IntVec3), typeof(Map) }),
            $"{helpers}.Roofed",
            lost,
            postfix: new HarmonyMethod(typeof(VacBarrierRoofs), nameof(Postfix_Roofed))
        );
        // Its overload for a cell calls this one
        harmony.TryPatch(
            type == null ? null : AccessTools.Method(type, "GridRoofed", new[] { typeof(RoofGrid), typeof(int) }),
            $"{helpers}.GridRoofed",
            lost,
            postfix: new HarmonyMethod(typeof(VacBarrierRoofs), nameof(Postfix_GridRoofed))
        );
    }

    // The setting is read last: these run for every cell lit or drawn, and the two rarely disagree
    public static void Postfix_Roofed(IntVec3 __0, Map __1, ref bool __result)
    {
        if (__result && !__1.roofGrid.Roofed(__0) && TweaksSettings.VacBarrierRoofs)
            __result = false;
    }

    public static void Postfix_GridRoofed(RoofGrid __0, int __1, ref bool __result)
    {
        if (__result && !__0.Roofed(__1) && TweaksSettings.VacBarrierRoofs)
            __result = false;
    }
}
