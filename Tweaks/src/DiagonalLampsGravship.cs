using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Directional Lights' diagonal wall lamps (<c>Placeworker_AttachedToWallDiagonal</c>: the diagonal wall floodlight and
/// accent spotlight) hang on a wall from the next cell, like vanilla wall lamps, but their defs set
/// <c>building.isAttachment</c> false, because the game would tie them to the wall their rotation points at rather than
/// the one (of two, in a corner) they hang on. A gravship brings a vanilla attachment along with its wall
/// (<c>GenConstruct.GetAttachedBuildings</c>, and <c>Building_GravEngine.OnValidSubstructure</c> judging it by its wall),
/// but anything else only if its own cell has substructure. So a diagonal lamp on the outside of the hull stayed behind
/// and was lost with the old map: on 2026-12-20, 12 of the player's 14 diagonal wall floodlights.
///
/// Three patches, for the ground deck's <c>Gravship</c> and MultiFloors' upper-deck <c>SubGravship</c> alike:
/// <list type="bullet">
/// <item><c>OnValidSubstructure</c> also accepts a diagonal lamp whose wall is on substructure.</item>
/// <item>After <c>CopyCellContents</c>, each diagonal lamp hanging off a carried wall from a cell without substructure
/// is added at its own offset. Every diagonal lamp carried also has its wall side noted.</item>
/// <item>Before such a lamp spawns at the landing site, its side goes to the map's <c>DiagonalWallChoices</c>, which
/// Directional Lights' own <c>SpawnSetup</c> reads. Without it the lamp guesses again from the walls already there, and
/// it can land before its walls: a corner lamp would swap walls (the two that had substructure did too).</item>
/// </list>
/// Blueprints and frames of diagonal lamps are carried the same way. Their side lives only in <c>DiagonalWallChoices</c>,
/// keyed by cell, so it's noted at capture and set again at the landing cell as they spawn (<c>Blueprint.SpawnSetup</c>,
/// and <c>Building.SpawnSetup</c> for a frame), where the built lamp will read it.
/// </summary>
[StaticConstructorOnStartup]
public static class DiagonalLampsGravship
{
    public static readonly bool Active = ModsConfig.OdysseyActive && ModsConfig.IsActive("Sugarcube.DirectionalLights.Framework");

    private static readonly HashSet<ThingDef> LampDefs = new();

    // The lamp's saved wall choice (Building_DiagonalWallLamp.onSecondWall)
    private static AccessTools.FieldRef<object, bool> onSecondWall;

    // DiagonalWallMount.WantsSecondWall(Thing): a built lamp's choice, or a blueprint's or frame's from DiagonalWallChoices
    private static MethodInfo wantsSecondWall;

    // DiagonalWallChoices, its Set(IntVec3, Rot4, bool)
    private static Type choicesType;
    private static MethodInfo choicesSet;

    // Carried lamps waiting to land, and whether each hangs on its second wall
    private static readonly Dictionary<Thing, bool> landing = new();

    private static readonly Dictionary<Type, (FieldInfo things, MethodInfo addThing)> shipMembers = new();
    private static MethodInfo subValidSubstructureAt;

    static DiagonalLampsGravship()
    {
        if (!Active)
            return;

        var placeWorker = AccessTools.TypeByName("DirectionalLights.Placeworker_AttachedToWallDiagonal");
        var lampType = AccessTools.TypeByName("DirectionalLights.Building_DiagonalWallLamp");
        choicesType = AccessTools.TypeByName("DirectionalLights.DiagonalWallChoices");
        choicesSet = choicesType == null ? null : AccessTools.Method(choicesType, "Set", new[] { typeof(IntVec3), typeof(Rot4), typeof(bool) });
        if (lampType != null && AccessTools.Field(lampType, "onSecondWall") != null)
            onSecondWall = AccessTools.FieldRefAccess<bool>(lampType, "onSecondWall");
        var mount = AccessTools.TypeByName("DirectionalLights.DiagonalWallMount");
        wantsSecondWall = mount == null ? null : AccessTools.Method(mount, "WantsSecondWall", new[] { typeof(Thing) });

        if (placeWorker != null)
        {
            foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.placeWorkers != null && def.placeWorkers.Contains(placeWorker))
                    LampDefs.Add(def);
            }
        }

        if (LampDefs.Count == 0)
        {
            Log.Warning("[Tweaks] Found no Directional Lights diagonal wall lamps, so diagonal lamps on a gravship's hull are still left behind.");
            return;
        }

        const string lost = "diagonal wall lamps on a gravship's hull are left behind";
        var harmony = new Harmony(typeof(DiagonalLampsGravship).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(Building_GravEngine), nameof(Building_GravEngine.OnValidSubstructure)),
            "Building_GravEngine.OnValidSubstructure",
            lost,
            postfix: new HarmonyMethod(typeof(DiagonalLampsGravship), nameof(Postfix_OnValidSubstructure))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Gravship), "CopyCellContents"),
            "Gravship.CopyCellContents",
            lost,
            postfix: new HarmonyMethod(typeof(DiagonalLampsGravship), nameof(Postfix_CopyCellContents))
        );
        if (choicesSet != null)
        {
            const string swap = "diagonal lamps in a gravship's corners can land on the other wall";
            var prefix = new HarmonyMethod(typeof(DiagonalLampsGravship), nameof(Prefix_SpawnSetup));
            if (lampType != null)
                harmony.TryPatch(AccessTools.Method(lampType, nameof(Thing.SpawnSetup)), "Building_DiagonalWallLamp.SpawnSetup", swap, prefix: prefix);
            // Unbuilt lamps: a blueprint, and a frame (Building's, which the lamp's own also calls, after its prefix)
            harmony.TryPatch(AccessTools.Method(typeof(Blueprint), nameof(Thing.SpawnSetup)), "Blueprint.SpawnSetup", swap, prefix: prefix);
            harmony.TryPatch(AccessTools.Method(typeof(Building), nameof(Thing.SpawnSetup)), "Building.SpawnSetup", swap, prefix: prefix);
        }

        // MultiFloors' upper decks fly as SubGravships, a copy of the game's code
        var subEngine = AccessTools.TypeByName("MultiFloors.Gravships.Building_SubGravEngine");
        var subShip = AccessTools.TypeByName("MultiFloors.Gravships.SubGravship");
        if (subEngine != null && subShip != null)
        {
            const string lostUpper = "diagonal wall lamps on an upper deck's hull are left behind";
            subValidSubstructureAt = AccessTools.Method(subEngine, "ValidSubstructureAt", new[] { typeof(IntVec3) });
            if (subValidSubstructureAt != null)
            {
                harmony.TryPatch(
                    AccessTools.Method(subEngine, "OnValidSubstructure"),
                    "Building_SubGravEngine.OnValidSubstructure",
                    lostUpper,
                    postfix: new HarmonyMethod(typeof(DiagonalLampsGravship), nameof(Postfix_SubOnValidSubstructure))
                );
            }
            harmony.TryPatch(
                AccessTools.Method(subShip, "CopyCellContents"),
                "SubGravship.CopyCellContents",
                lostUpper,
                postfix: new HarmonyMethod(typeof(DiagonalLampsGravship), nameof(Postfix_CopyCellContents))
            );
        }
    }

    // A diagonal lamp, built or not (a blueprint or frame of one)
    private static bool IsLamp(Thing thing) => thing != null && GenConstruct.BuiltDefOf(thing.def) is ThingDef def && LampDefs.Contains(def);

    // Directional Lights' own test (Placeworker_AttachedToWallDiagonal.IsWall)
    private static bool IsWall(IntVec3 cell, Map map)
    {
        if (!cell.InBounds(map))
            return false;
        foreach (var thing in cell.GetThingList(map))
        {
            if (GenConstruct.BuiltDefOf(thing.def) is ThingDef { building.supportsWallAttachments: true } def && def.Fillage == FillCategory.Full)
                return true;
        }
        return false;
    }

    // The wall a spawned lamp hangs on, as Directional Lights decides it (DiagonalWallMount.OnFirstWall): the first is
    // the cell its rotation faces, the second the one clockwise from it
    private static IntVec3 MountedWall(Thing lamp, out bool second)
    {
        var first = lamp.Position + lamp.Rotation.FacingCell;
        var secondCell = lamp.Position + lamp.Rotation.Rotated(RotationDirection.Clockwise).FacingCell;
        var wantSecond = wantsSecondWall != null
            ? (bool)wantsSecondWall.Invoke(null, new object[] { lamp })
            : onSecondWall != null && lamp is not (Blueprint or Frame) && onSecondWall(lamp);
        second = wantSecond ? IsWall(secondCell, lamp.Map) : !IsWall(first, lamp.Map) && IsWall(secondCell, lamp.Map);
        return second ? secondCell : first;
    }

    public static void Postfix_OnValidSubstructure(Building_GravEngine __instance, Thing thing, ref bool __result)
    {
        if (!__result && thing.Spawned && IsLamp(thing) && TweaksSettings.DiagonalLampsGravship)
            __result = __instance.ValidSubstructureAt(MountedWall(thing, out _));
    }

    public static void Postfix_SubOnValidSubstructure(object __instance, Thing thing, ref bool __result)
    {
        if (!__result && thing.Spawned && IsLamp(thing) && TweaksSettings.DiagonalLampsGravship)
            __result = (bool)subValidSubstructureAt.Invoke(__instance, new object[] { MountedWall(thing, out _) });
    }

    // Gravship and SubGravship alike: both have a "things" dictionary and AddThing(Thing, IntVec3)
    public static void Postfix_CopyCellContents(object __instance, Map oldMap, IntVec3 origin, HashSet<IntVec3> engineFloors)
    {
        if (!TweaksSettings.DiagonalLampsGravship)
            return;

        var type = __instance.GetType();
        if (!shipMembers.TryGetValue(type, out var members))
        {
            members = (AccessTools.Field(type, "things"), AccessTools.Method(type, "AddThing", new[] { typeof(Thing), typeof(IntVec3) }));
            shipMembers[type] = members;
        }

        if (members.addThing != null)
        {
            var hanging = new List<Thing>();
            foreach (var cell in engineFloors)
            {
                if (!IsWall(cell, oldMap))
                    continue;
                for (var i = 0; i < 4; i++)
                {
                    var next = cell + GenAdj.CardinalDirections[i];
                    // A lamp on substructure came along with its own cell
                    if (engineFloors.Contains(next) || !next.InBounds(oldMap))
                        continue;
                    foreach (var thing in next.GetThingList(oldMap))
                    {
                        if (IsLamp(thing) && thing.Position == next && MountedWall(thing, out _) == cell)
                            hanging.Add(thing);
                    }
                }
            }
            foreach (var lamp in hanging)
                members.addThing.Invoke(__instance, new object[] { lamp, lamp.Position - origin });
        }

        if (members.things?.GetValue(__instance) is IDictionary things)
        {
            foreach (var key in things.Keys)
            {
                if (key is Thing { Spawned: true } thing && IsLamp(thing))
                {
                    MountedWall(thing, out var second);
                    landing[thing] = second;
                }
            }
        }
    }

    // A built lamp reads its side from DiagonalWallChoices as it spawns; a blueprint or frame keeps it there, by cell, until built
    public static void Prefix_SpawnSetup(Thing __instance, Map map, bool respawningAfterLoad)
    {
        if (landing.Count == 0 || respawningAfterLoad || !landing.Remove(__instance, out var second))
            return;
        foreach (var component in map.components)
        {
            if (component.GetType() == choicesType)
            {
                choicesSet.Invoke(component, new object[] { __instance.Position, __instance.Rotation, second });
                return;
            }
        }
    }
}
