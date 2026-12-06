using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Splits construction in two: the furnish work type (<c>Ordo_Furnish</c>, added by <c>Patches/SkilledConstruction.xml</c>)
/// finishes frames of things that have a quality, whose quality the builder's skill sets, and Construction everything else.
/// Both work givers are vanilla's <c>WorkGiver_ConstructFinishFrames</c>; a prefix on its <c>JobOnThing</c> gives each one
/// its frames. The setting adds or leaves out the defs at load, so the code only checks whether the work type exists.
/// </summary>
[StaticConstructorOnStartup]
public static class SkilledConstruction
{
    private const string SimpleImproveId = "Zei33.SimpleImprove";

    public static readonly WorkTypeDef Furnish = DefDatabase<WorkTypeDef>.GetNamedSilentFail("Ordo_Furnish");

    private static readonly Dictionary<ThingDef, bool> HasQualityCache = new();

    static SkilledConstruction()
    {
        if (Furnish == null)
            return;

        var harmony = new Harmony(typeof(SkilledConstruction).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(WorkGiver_ConstructFinishFrames), nameof(WorkGiver_ConstructFinishFrames.JobOnThing)),
            "WorkGiver_ConstructFinishFrames.JobOnThing",
            "constructing and furnishing both finish every frame",
            prefix: new HarmonyMethod(typeof(SkilledConstruction), nameof(Prefix_JobOnThing))
        );

        if (!ModsConfig.IsActive(SimpleImproveId))
            return;

        PointSimpleImproveAtFurnish();
        // Rebinding the DefOfs (a def reload) would put Simple Improve's own work type back
        harmony.TryPatch(
            AccessTools.Method(typeof(DefOfHelper), nameof(DefOfHelper.RebindAllDefOfs)),
            "DefOfHelper.RebindAllDefOfs",
            "after a def reload, Simple Improve checks its own hidden work type",
            postfix: new HarmonyMethod(typeof(SkilledConstruction), nameof(Postfix_RebindAllDefOfs))
        );
    }

    /// <summary>
    /// Player pawns: frames of things with a quality are furnishing's, the rest construction's. Other pawns (raiders, quest
    /// builders) have no work types, so vanilla's work giver keeps all their frames.
    /// </summary>
    public static bool Prefix_JobOnThing(
        WorkGiver_ConstructFinishFrames __instance,
        Pawn pawn,
        Thing t,
        ref Job __result
    )
    {
        if (t is not Frame frame || Furnish == null)
            return true;

        var furnishGiver = __instance.def?.workType == Furnish;
        var skilled = pawn.Faction == Faction.OfPlayer && IsSkilled(frame);
        if (furnishGiver == skilled)
            return true;

        __result = null;
        return false;
    }

    /// <summary>
    /// Whether finishing the frame or blueprint is furnishing work: the thing it builds has a quality. Replace Stuff's frames,
    /// which rebuild a thing in another material, roll a new quality too.
    /// </summary>
    public static bool IsSkilled(
        Thing frameOrBlueprint
    ) => frameOrBlueprint.def.entityDefToBuild is ThingDef built && HasQuality(built);

    private static bool HasQuality(
        ThingDef def
    )
    {
        if (!HasQualityCache.TryGetValue(def, out var hasQuality))
        {
            hasQuality = def.comps?.Any(comp => comp.compClass != null && typeof(CompQuality).IsAssignableFrom(comp.compClass)) == true;
            HasQualityCache[def] = hasQuality;
        }

        return hasQuality;
    }

    /// <summary>
    /// Gives a pawn that has never had a furnishing priority its construction one, or its Simple Improve one when it doesn't
    /// construct. For saves made before the work type existed, where every pawn starts with furnishing off.
    /// </summary>
    public static bool CopyPriority(
        Pawn pawn
    )
    {
        var work = pawn.workSettings;
        if (Furnish == null || work is not { EverWork: true } || pawn.WorkTypeIsDisabled(Furnish) || work.GetPriority(Furnish) != 0)
            return false;

        var priority = work.GetPriority(WorkTypeDefOf.Construction);
        if (priority == 0 && DefDatabase<WorkTypeDef>.GetNamedSilentFail("WorkType_Improving") is { } improving && !pawn.WorkTypeIsDisabled(improving))
            priority = work.GetPriority(improving);
        if (priority <= 0)
            return false;

        work.SetPriority(Furnish, priority);
        return true;
    }

    public static void Postfix_RebindAllDefOfs() => PointSimpleImproveAtFurnish();

    // Simple Improve checks WorkIsActive(SimpleImproveDefOf.WorkType_Improving) before improving, and in its skill warnings.
    // The XML moved its work giver to furnishing and hid its work type, so that field must name furnishing too.
    private static void PointSimpleImproveAtFurnish()
    {
        var field = AccessTools.Field(AccessTools.TypeByName("SimpleImprove.Core.SimpleImproveDefOf"), "WorkType_Improving");
        if (field == null)
        {
            Log.Warning("[Tweaks] Simple Improve's SimpleImproveDefOf.WorkType_Improving wasn't found: improving checks its own hidden work type, so nobody improves.");
            return;
        }

        field.SetValue(null, Furnish);
    }
}

/// <summary>
/// Copies construction priorities to furnishing once per game, the first time it's loaded with the furnish work type, so an
/// existing colony keeps building furniture. New games need nothing: pawns are given every work type when they're made.
/// </summary>
public class GameComponent_FurnishPriorities : GameComponent
{
    private bool copied;

    public GameComponent_FurnishPriorities(
        Game game
    )
    {
    }

    public override void ExposeData() => Scribe_Values.Look(ref copied, "copied");

    public override void StartedNewGame() => copied = SkilledConstruction.Furnish != null;

    public override void LoadedGame()
    {
        if (SkilledConstruction.Furnish == null)
        {
            // Off for this load: the priorities are dropped with the work type, so copy them again when it's back
            copied = false;
            return;
        }

        if (copied)
            return;

        copied = true;
        var count = 0;
        foreach (var pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive.Where(pawn => pawn.Faction == Faction.OfPlayer).ToList())
        {
            if (SkilledConstruction.CopyPriority(pawn))
                count++;
        }

        Log.Message($"[Tweaks] Gave {count} pawns a furnishing priority from their construction one.");
    }
}
