using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// With Complementary Odyssey and Vanilla Gravship Expanded, Gravship Expanded's painted vac barrier roof needs Complementary
/// Odyssey's powered projector, and replaces its constructed vac roof. Patches/VacBarrierRoofsNeedProjector.xml does that:
/// it gives the roof the def extension Complementary Odyssey knows its own by, and takes the constructed one out of the
/// build menu. What's left is the projector's own button for building that roof, which here becomes Gravship Expanded's
/// area designator.
/// </summary>
[StaticConstructorOnStartup]
public static class VacBarrierRoofsNeedProjector
{
    private const string RoofExtension = "ComplementaryOdyssey.ComplementaryOdysseyDefModExtension";
    private const string BuildRoof = "ComplementaryOdyssey.Designator_BuildVacRoof";
    private const string RoofArea = "VanillaGravshipExpanded.Designator_AreaBuildVacBarrierRoof";

    private static readonly RoofDef Roof = DefDatabase<RoofDef>.GetNamedSilentFail("VGE_VacBarrierRoof");
    private static readonly Type BuildRoofType;
    private static readonly Func<Designator> FindRoofArea;

    static VacBarrierRoofsNeedProjector()
    {
        // The setting is the patch's, so it applies from the next start
        if (!VacBarrierRoofs.Active || !Active)
            return;

        const string lost = "the vac barrier projector still offers Complementary Odyssey's constructed vac roof";
        BuildRoofType = AccessTools.TypeByName(BuildRoof);
        var roofArea = AccessTools.TypeByName(RoofArea);
        if (BuildRoofType == null || roofArea == null)
        {
            Log.Warning($"[Tweaks] Couldn't find {(BuildRoofType == null ? BuildRoof : RoofArea)}, so {lost}.");
            return;
        }

        FindRoofArea = AccessTools.MethodDelegate<Func<Designator>>(
            AccessTools.Method(typeof(DesignatorUtility), nameof(DesignatorUtility.FindAllowedDesignator)).MakeGenericMethod(roofArea));

        const string projector = "ComplementaryOdyssey.CompVacBarrierProjector";
        var type = AccessTools.TypeByName(projector);
        new Harmony(typeof(VacBarrierRoofsNeedProjector).Namespace).TryPatch(
            type == null ? null : AccessTools.DeclaredMethod(type, "CompGetGizmosExtra"),
            $"{projector}.CompGetGizmosExtra",
            lost,
            postfix: new HarmonyMethod(typeof(VacBarrierRoofsNeedProjector), nameof(Postfix_CompGetGizmosExtra))
        );
    }

    /// <summary>Whether the XML patch applied, so the projector powers Gravship Expanded's roof.</summary>
    private static bool Active => Roof?.modExtensions?.Any(extension => extension.GetType().FullName == RoofExtension) == true;

    public static IEnumerable<Gizmo> Postfix_CompGetGizmosExtra(IEnumerable<Gizmo> __result)
    {
        foreach (var gizmo in __result)
        {
            yield return BuildRoofType.IsInstanceOfType(gizmo) ? FindRoofArea() : gizmo;
        }
    }
}
