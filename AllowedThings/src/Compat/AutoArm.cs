using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings.Compat;

/// <summary>
/// Auto Arm lists every weapon under the apparel in an apparel policy, from a postfix on vanilla's category tree, which the
/// panel doesn't draw. This tells when it would, so the panel adds the category itself.
/// </summary>
public static class AutoArm
{
    private static readonly bool Active = ModsConfig.IsActive("Snues.AutoArm");

    // True while Auto Arm sees the apparel policy window drawn
    private static readonly FieldInfo DrawingPolicies = Field("AutoArm.UI.ApparelWeaponsIntegration", "_drawingPolicyDialog");
    private static readonly FieldInfo Settings = Field("AutoArm.AutoArmMod", "settings");
    private static readonly FieldInfo Enabled = Field("AutoArm.AutoArmSettings", "modEnabled");

    // With Tweaks' weapon policies on, weapons have policies of their own, and Tweaks keeps them out of the apparel ones
    private static readonly Func<bool> TweaksSplitsPolicies = Active && ModsConfig.IsActive("Ordo.Tweaks") &&
        AccessTools.PropertyGetter(AccessTools.TypeByName("Ordo.Tweaks.WeaponPolicies"), "Enabled") is { } getter
            ? (Func<bool>)getter.CreateDelegate(typeof(Func<bool>))
            : () => false;

    public static readonly bool Supported = Active && DrawingPolicies != null && Settings != null && Enabled != null;

    static AutoArm()
    {
        if (Active && !Supported)
            Log.Warning("[AllowedThings] Couldn't read Auto Arm's state, so weapons are missing from apparel policies. The original panel still lists them.");
    }

    /// <summary>The categories to list beside the panel's own, or null.</summary>
    public static List<ThingCategoryDef> CategoriesBeside(
        ThingCategoryDef root
    ) => Supported && root == ThingCategoryDefOf.Apparel && (bool)DrawingPolicies.GetValue(null) &&
         Settings.GetValue(null) is { } settings && (bool)Enabled.GetValue(settings) && !TweaksSplitsPolicies()
        ? new List<ThingCategoryDef> { ThingCategoryDefOf.Weapons }
        : null;

    private static FieldInfo Field(
        string type,
        string name
    ) => Active && AccessTools.TypeByName(type) is { } found ? AccessTools.Field(found, name) : null;
}
