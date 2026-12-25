using System.Collections.Generic;
using System.Linq;
using RimWorld;
using SimpleImprove;
using SimpleImprove.Core;
using Verse;

namespace Ordo.ImproveTab;

// Every call into Simple Improve. It keeps whether a building is marked on its SimpleImproveComp, and the target
// quality in its SimpleImproveMapComponent by thing ID. Its comp is added to a building only when the building's gizmos
// are first drawn, by a GetGizmos prefix, so a building the player never selected has none; this adds it the same way.
public static class SimpleImproveAdapter
{
    // Simple Improve's own test for what it can improve (Designator_MarkForImprovement.CanDesignateThing and its
    // DynamicComponentPatch): a quality building the player can build from the Architect menu. Art is crafted, so it
    // has no blueprintDef and can't be improved.
    public static bool CanEverImprove(Thing thing) =>
        thing is ThingWithComps && thing.TryGetComp<CompQuality>() != null && thing.def.blueprintDef != null;

    public static bool IsMarked(Thing thing) => Comp(thing, add: false)?.IsMarkedForImprovement ?? false;

    // Null when it isn't marked, or is marked for any improvement
    public static QualityCategory? Target(Thing thing)
    {
        SimpleImproveComp comp = Comp(thing, add: false);
        return comp is { IsMarkedForImprovement: true } ? comp.TargetQuality : null;
    }

    // As Simple Improve's "Improve" gizmo does for a group: marks each one below the target (any one not legendary, for
    // any improvement) and sets its target. One already marked gets the new target. Returns how many it marked.
    public static int Mark(
        IEnumerable<Thing> things,
        QualityCategory? target)
    {
        int marked = 0;
        foreach (Thing thing in things)
        {
            if (!CanEverImprove(thing) || !thing.Spawned)
                continue;
            QualityCategory quality = thing.TryGetComp<CompQuality>().Quality;
            if (quality == QualityCategory.Legendary || target.HasValue && quality >= target.Value)
                continue;
            SimpleImproveComp comp = Comp(thing, add: true);
            if (comp == null)
                continue;
            comp.TargetQuality = target;
            comp.IsMarkedForImprovement = true;
            marked++;
        }
        return marked;
    }

    // Unmarking drops any materials already delivered, as Simple Improve's Cancel does
    public static int Cancel(IEnumerable<Thing> things)
    {
        int cancelled = 0;
        foreach (Thing thing in things)
        {
            SimpleImproveComp comp = Comp(thing, add: false);
            if (comp is not { IsMarkedForImprovement: true })
                continue;
            comp.IsMarkedForImprovement = false;
            comp.TargetQuality = null;
            cancelled++;
        }
        return cancelled;
    }

    // Simple Improve's warnings for a target: legendary needs an inspiration or a role, and no colonist doing
    // Improving work may have the Construction skill for it. Given once per click, as its gizmo does.
    public static void WarnAbout(
        QualityCategory? target,
        Map map)
    {
        if (target == QualityCategory.Legendary)
            Messages.Message("SimpleImprove_LegendaryWarning".Translate(), MessageTypeDefOf.CautionInput, historical: false);
        if (!target.HasValue || map == null)
            return;
        SimpleImproveSettings settings = SimpleImproveMod.Settings;
        int required = settings.GetSkillRequirement(target.Value);
        bool anyCan = MultiFloorsStack.WithLevels(map).SelectMany(level => level.mapPawns.FreeColonistsSpawned).Any(pawn =>
            pawn.workSettings != null && pawn.workSettings.WorkIsActive(SimpleImproveDefOf.WorkType_Improving)
            && pawn.skills?.GetSkill(SkillDefOf.Construction).Level >= settings.GetSkillRequirement(target.Value, pawn));
        if (anyCan)
            return;
        int bestCase = settings.GetBestCaseSkillRequirement(target.Value, map);
        string key = ModsConfig.IdeologyActive
            ? "SimpleImprove_TargetQualitySkillWarningIdeology"
            : "SimpleImprove_TargetQualitySkillWarning";
        Messages.Message(key.Translate(target.Value.GetLabel(), required, bestCase), MessageTypeDefOf.CautionInput,
            historical: false);
    }

    private static SimpleImproveComp Comp(
        Thing thing,
        bool add)
    {
        if (thing is not ThingWithComps withComps)
            return null;
        var comp = withComps.GetComp<SimpleImproveComp>();
        if (comp != null || !add || !CanEverImprove(thing))
            return comp;

        // As DynamicComponentPatch.AddSimpleImproveComp does. Its prefix skips a thing that already has the comp.
        var props = new CompProperties_SimpleImprove();
        comp = new SimpleImproveComp { props = props, parent = withComps };
        withComps.AllComps.Add(comp);
        comp.Initialize(props);
        if (withComps.Spawned)
            comp.PostSpawnSetup(false);
        return comp;
    }
}
