using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// A gravship brings a wall attachment (<c>building.isAttachment</c>: a roll-out solar array, a wall lamp) along with its
/// wall, from the next cell, which on the outside of the hull has no substructure. The capture finds blueprints and
/// frames of attachments too (<c>GenConstruct.GetAttachedBuildings</c> goes by what they'll become), but
/// <c>Building_GravEngine.OnValidSubstructure</c> reads <c>isAttachment</c> from the thing's own def: a blueprint's has no
/// <c>building</c> and a frame's says false, so it judges them by their own cell instead of their wall, and they stay
/// behind, lost with the old map. On 2026-12-20, the player's roll-out solar array blueprints on the hull.
///
/// A postfix on <c>OnValidSubstructure</c>, and on MultiFloors' upper-deck <c>Building_SubGravEngine</c> copy of it, also
/// accepts a blueprint or frame of an attachment whose wall is on substructure. The capture already adds it at its wall's
/// offset, as for a built one.
/// </summary>
[StaticConstructorOnStartup]
public static class AttachmentBlueprintsGravship
{
    private static MethodInfo subValidSubstructureAt;

    static AttachmentBlueprintsGravship()
    {
        if (!ModsConfig.OdysseyActive)
            return;

        var harmony = new Harmony(typeof(AttachmentBlueprintsGravship).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(Building_GravEngine), nameof(Building_GravEngine.OnValidSubstructure)),
            "Building_GravEngine.OnValidSubstructure",
            "blueprints of wall attachments on a gravship's hull are left behind",
            postfix: new HarmonyMethod(typeof(AttachmentBlueprintsGravship), nameof(Postfix_OnValidSubstructure))
        );

        // MultiFloors' upper decks fly with a copy of the engine's code
        var subEngine = AccessTools.TypeByName("MultiFloors.Gravships.Building_SubGravEngine");
        subValidSubstructureAt = subEngine == null ? null : AccessTools.Method(subEngine, "ValidSubstructureAt", new[] { typeof(IntVec3) });
        if (subValidSubstructureAt != null)
        {
            harmony.TryPatch(
                AccessTools.Method(subEngine, "OnValidSubstructure"),
                "Building_SubGravEngine.OnValidSubstructure",
                "blueprints of wall attachments on an upper deck's hull are left behind",
                postfix: new HarmonyMethod(typeof(AttachmentBlueprintsGravship), nameof(Postfix_SubOnValidSubstructure))
            );
        }
    }

    // The wall an unbuilt attachment will hang on, or null if it isn't one
    private static Thing UnbuiltAttachmentWall(Thing thing)
    {
        if (thing is not (Blueprint or Frame) || !thing.Spawned)
            return null;
        if (GenConstruct.BuiltDefOf(thing.def) is not ThingDef { building.isAttachment: true })
            return null;
        return GenConstruct.GetWallAttachedTo(thing);
    }

    public static void Postfix_OnValidSubstructure(Building_GravEngine __instance, Thing thing, ref bool __result)
    {
        if (__result || !TweaksSettings.AttachmentBlueprintsGravship)
            return;
        var wall = UnbuiltAttachmentWall(thing);
        if (wall != null)
            __result = __instance.ValidSubstructureAt(wall.Position);
    }

    public static void Postfix_SubOnValidSubstructure(object __instance, Thing thing, ref bool __result)
    {
        if (__result || !TweaksSettings.AttachmentBlueprintsGravship)
            return;
        var wall = UnbuiltAttachmentWall(thing);
        if (wall != null)
            __result = (bool)subValidSubstructureAt.Invoke(__instance, new object[] { wall.Position });
    }
}
