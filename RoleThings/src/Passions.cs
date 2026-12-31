using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;
using VSE.Passions;

namespace Ordo.RoleThings;

// What a passion is worth and looks like. Vanilla Skills Expanded adds passions of its own as further values of the enum
public static class Passions
{
    private static readonly bool VseActive = ModsConfig.IsActive("vanillaexpanded.skills");

    // In skill levels: minor 1, major 2
    public static float Bonus(
        Passion passion
    ) => passion switch
    {
        Passion.None => 0f,
        Passion.Minor => 1f,
        Passion.Major => 2f,
        _ => VseActive ? VseBonus(passion) : 0f
    };

    public static Texture2D Icon(
        Passion passion
    ) => passion switch
    {
        Passion.None => null,
        Passion.Minor => SkillUI.PassionMinorIcon,
        Passion.Major => SkillUI.PassionMajorIcon,
        _ => VseActive ? VseIcon(passion) : null
    };

    // On the scale of the game's own learning rates, where none is 0.35, minor 1 and major 1.5
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float VseBonus(
        Passion passion
    ) => PassionManager.PassionToDef(passion) is { } def ? Mathf.Clamp((def.learnRateFactor - 0.35f) * 1.7f, -2f, 3f) : 0f;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Texture2D VseIcon(
        Passion passion
    ) => PassionManager.PassionToDef(passion)?.Icon;
}
