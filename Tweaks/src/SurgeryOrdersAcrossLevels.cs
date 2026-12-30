using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MultiFloors;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Ordering a surgery with MultiFloors, where each level of a base is its own map and vanilla only looks at the patient's
/// (see <see cref="SurgeryIngredientsAcrossLevels"/> for the ingredients and the medicine restriction):
/// - The "nobody has the skill" dialog and the "no medical beds" message count colonists and beds on every level.
/// - A xenogerm on any level can be chosen for a patient, and a patient on any level for a xenogerm. The surgery waits while
///   the two are on different levels, since the doctor's job goes straight to the xenogerm, and once the patient is in bed
///   the xenogerm is designated to be hauled beside them.
/// Dubs Mint Menus' operations list orders through the same methods. Nothing is patched without MultiFloors.
/// </summary>
[StaticConstructorOnStartup]
public static class SurgeryOrdersAcrossLevels
{
    private static readonly MethodInfo PawnsInFaction = AccessTools.Method(typeof(MapPawns), nameof(MapPawns.PawnsInFaction));
    private static readonly MethodInfo AllPawnsSpawned = AccessTools.PropertyGetter(typeof(MapPawns), nameof(MapPawns.AllPawnsSpawned));
    private static readonly FieldInfo ColonyBuildings = AccessTools.Field(typeof(ListerBuildings), nameof(ListerBuildings.allBuildingsColonist));
    private static readonly MethodInfo ThingsInGroup = AccessTools.Method(typeof(ListerThings), nameof(ListerThings.ThingsInGroup), new[] { typeof(ThingRequestGroup) });

    private static readonly MethodInfo SurgeryAvailableOnNow = AccessTools.Method(typeof(Recipe_Surgery), nameof(Recipe_Surgery.AvailableOnNow));

    // The MultiFloors fork's own way to designate a haul for a bill, which also keeps the thing from being hauled straight
    // back to better storage. The Workshop version has only the plain designation
    private static readonly MethodInfo ForkDesignate = AccessTools.TypeByName("MultiFloors.Ordo.LevelLedger") is { } ledger
        ? AccessTools.Method(ledger, "Designate")
        : null;

    static SurgeryOrdersAcrossLevels()
    {
        if (!ToolsLevels.Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(SurgeryOrdersAcrossLevels).Namespace + ".SurgeryOrdersAcrossLevels");
        var swap = new HarmonyMethod(typeof(SurgeryOrdersAcrossLevels), nameof(Transpiler));
        harmony.TryPatch(
            AccessTools.Method(typeof(HealthCardUtility), nameof(HealthCardUtility.CreateSurgeryBill)),
            "HealthCardUtility.CreateSurgeryBill",
            "ordering a surgery warns about missing doctors and medical beds that are on another level",
            transpiler: swap
        );
        if (!ModsConfig.BiotechActive)
        {
            return;
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(Xenogerm), "SendImplantationLetter"),
            "Xenogerm.SendImplantationLetter",
            "the letter about implanting a xenogerm asks for a bed and medicine that are on another level",
            transpiler: swap
        );
        // The gizmo's menu is a lambda of an iterator
        foreach (var method in WithNested(typeof(Xenogerm)).Where(m => Calls(m, AllPawnsSpawned)))
        {
            harmony.TryPatch(method, $"Xenogerm.GetGizmos ({method.Name})", "a xenogerm can't be ordered for a pawn on another level", transpiler: swap);
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(Bill_Medical), nameof(Bill_Medical.PawnAllowedToStartAnew)),
            "Bill_Medical.PawnAllowedToStartAnew",
            "xenogerms on other levels aren't offered for implanting",
            postfix: new HarmonyMethod(typeof(SurgeryOrdersAcrossLevels), nameof(Postfix_PawnAllowedToStartAnew))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Recipe_ImplantXenogerm), nameof(Recipe_ImplantXenogerm.AvailableOnNow)),
            "Recipe_ImplantXenogerm.AvailableOnNow",
            "implanting a xenogerm isn't offered when it's on another level",
            postfix: new HarmonyMethod(typeof(SurgeryOrdersAcrossLevels), nameof(Postfix_AvailableOnNow))
        );
        harmony.TryPatch(
            AccessTools.Constructor(typeof(Dialog_SelectXenogerm), new[] { typeof(Pawn), typeof(Map), typeof(Xenogerm), typeof(Action<Xenogerm>) }),
            "Dialog_SelectXenogerm",
            "the list of xenogerms to implant leaves out those on other levels",
            postfix: new HarmonyMethod(typeof(SurgeryOrdersAcrossLevels), nameof(Postfix_SelectXenogerm))
        );
    }

    private static IEnumerable<MethodInfo> WithNested(Type type) =>
        AccessTools.GetDeclaredMethods(type).Concat(type.GetNestedTypes(AccessTools.all).SelectMany(WithNested));

    private static bool Calls(MethodInfo method, MethodInfo called) =>
        method.HasMethodBody() && PatchProcessor.ReadMethodBody(method).Any(instruction => Equals(instruction.Value, called));

    // Swaps the reads of one map's colony for the whole stack's
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var swapped = 0;
        foreach (var instruction in instructions)
        {
            var stack = instruction.Calls(PawnsInFaction) ? nameof(PawnsInFactionOnLevels)
                : instruction.Calls(AllPawnsSpawned) ? nameof(AllPawnsSpawnedOnLevels)
                : instruction.LoadsField(ColonyBuildings) ? nameof(ColonyBuildingsOnLevels)
                : instruction.Calls(ThingsInGroup) ? nameof(ThingsInGroupOnLevels)
                : null;
            if (stack != null)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(SurgeryOrdersAcrossLevels), stack);
                swapped++;
            }

            yield return instruction;
        }

        if (swapped == 0)
        {
            Log.Warning($"[Tweaks] Found nothing to change in {original.DeclaringType?.Name}.{original.Name}, so ordering surgeries there looks at one level only.");
        }
    }

    public static List<Pawn> PawnsInFactionOnLevels(MapPawns pawns, Faction faction) =>
        ToolsLevels.Stack(pawns.map).SelectMany(level => level.mapPawns.PawnsInFaction(faction)).ToList();

    public static IReadOnlyList<Pawn> AllPawnsSpawnedOnLevels(MapPawns pawns) =>
        ToolsLevels.Stack(pawns.map).SelectMany(level => level.mapPawns.AllPawnsSpawned).ToList();

    public static List<Building> ColonyBuildingsOnLevels(ListerBuildings lister) =>
        Find.Maps.FirstOrDefault(map => map.listerBuildings == lister) is { } map
            ? ToolsLevels.Stack(map).SelectMany(level => level.listerBuildings.allBuildingsColonist).ToList()
            : lister.allBuildingsColonist;

    public static List<Thing> ThingsInGroupOnLevels(ListerThings lister, ThingRequestGroup group) =>
        Find.Maps.FirstOrDefault(map => map.listerThings == lister) is { } map
            ? ToolsLevels.Stack(map).SelectMany(level => level.listerThings.ThingsInGroup(group)).ToList()
            : lister.ThingsInGroup(group);

    private static IEnumerable<Xenogerm> XenogermsOnOtherLevels(Map map) =>
        ToolsLevels.Stack(map).Skip(1)
            .SelectMany(level => level.listerThings.ThingsOfDef(ThingDefOf.Xenogerm))
            .OfType<Xenogerm>()
            .Where(xenogerm => !xenogerm.PositionHeld.Fogged(xenogerm.MapHeld));

    // The checks every surgery makes, without the xenogerm's own: the base method, which a plain call would send to the override
    private static bool SurgeryAvailable(Recipe_Surgery worker, Thing thing, BodyPartRecord part) =>
        ((Func<Thing, BodyPartRecord, bool>)Activator.CreateInstance(typeof(Func<Thing, BodyPartRecord, bool>), worker,
            SurgeryAvailableOnNow.MethodHandle.GetFunctionPointer()))(thing, part);

    public static void Postfix_AvailableOnNow(Recipe_ImplantXenogerm __instance, Thing thing, BodyPartRecord part, ref bool __result)
    {
        if (!__result && thing is Pawn { Spawned: true } pawn
            && XenogermsOnOtherLevels(pawn.Map).Any(xenogerm => !xenogerm.IsForbidden(Faction.OfPlayer)))
        {
            __result = SurgeryAvailable(__instance, thing, part);
        }
    }

    public static void Postfix_SelectXenogerm(Dialog_SelectXenogerm __instance, Map map) =>
        __instance.xenogerms.AddRange(XenogermsOnOtherLevels(map));

    // Asked for each doctor who might start the bill
    public static void Postfix_PawnAllowedToStartAnew(Bill_Medical __instance, ref bool __result)
    {
        if (!__result || __instance.xenogerm is not { Destroyed: false } xenogerm || __instance.GiverPawn is not { MapHeld: { } map } patient
            || xenogerm.MapHeld == map)
        {
            return;
        }

        __result = false;
        // Not before the patient is in bed: their bed may be on the xenogerm's level
        if (xenogerm.Spawned && patient.InBed() && !xenogerm.IsForbidden(Faction.OfPlayer) && ToolsLevels.Stack(map).Contains(xenogerm.Map))
        {
            Bring(xenogerm, patient);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Bring(Xenogerm xenogerm, Pawn patient)
    {
        var from = xenogerm.Map;
        var map = patient.MapHeld;
        if (from.GetHaulDesignationOn(xenogerm)?.DesignationDestMap() == map || from.reservationManager.IsReservedByAnyoneOf(xenogerm, Faction.OfPlayer))
        {
            return;
        }

        var bed = patient.CurrentBed();
        var cell = GenAdj.CellsAdjacent8Way(bed)
            .Where(near => near.InBounds(map) && near.Standable(map) && near.GetFirstItem(map) == null)
            .DefaultIfEmpty(IntVec3.Invalid).First();
        if (ForkDesignate != null)
        {
            var requester = Enum.Parse(ForkDesignate.GetParameters().Last().ParameterType, "Bills");
            ForkDesignate.Invoke(null, new[] { from, xenogerm, cell, map, 1, requester });
            return;
        }

        DesignationUtility.AddHaulToOtherLevelDesignation(from, xenogerm, cell, map, 1);
    }
}
