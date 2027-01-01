using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using VEF.Abilities;
using Verse;
using Verse.AI;
using Ability = VEF.Abilities.Ability;

namespace Ordo.Tweaks;

/// <summary>
/// Better Autocast mends and enchants what's in stockpiles and storage buildings. Here Mend and Enchant quality also reach
/// the items loaded in the player's shuttles and transport pods, once it finds nothing of its own to cast on.
/// <para>
/// The cast job ends when its target isn't spawned, which a loaded item never is. So the job's target is a cell beside the
/// transporter, and the item goes only in <see cref="CompAbilities.currentlyCastingTargets"/>, which the cast itself reads.
/// The building can't be the target either: Vanilla Expanded Framework's job looks for a place to stand only in the 8 cells
/// around the target's centre, all inside a shuttle, and when it finds none it casts from wherever the pawn is.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class AutocastInTransporters
{
    public static readonly bool Active = ModsConfig.IsActive("dev.tobot.vpe.betterautocast");

    static AutocastInTransporters()
    {
        if (!Active)
            return;

        var harmony = new Harmony(typeof(AutocastInTransporters).Namespace);
        Patch("HandleMend", nameof(Postfix_HandleMend), "Mend isn't autocast on items in shuttles and transport pods");
        Patch("HandleEnchant", nameof(Postfix_HandleEnchant), "Enchant quality isn't autocast on items in shuttles and transport pods");

        void Patch(string method, string postfix, string lost)
        {
            var target = "BetterAutocastVPE.PsycastingHandler:" + method;
            harmony.TryPatch(AccessTools.Method(target), target, lost, postfix: new HarmonyMethod(typeof(AutocastInTransporters), postfix));
        }
    }

    public static void Postfix_HandleMend(Pawn pawn, Ability ability, ref bool __result)
    {
        if (__result || !TweaksSettings.AutocastInTransporters)
            return;

        var threshold = BetterAutocastVPE.BetterAutocastVPE.Settings.MendHealthThreshold;
        __result = TryCast(
            pawn,
            ability,
            thing => thing.def.useHitPoints && thing.HitPoints < thing.MaxHitPoints * threshold,
            thing => (float)thing.HitPoints / thing.MaxHitPoints
        );
    }

    public static void Postfix_HandleEnchant(Pawn pawn, Ability ability, ref bool __result)
    {
        if (__result || !TweaksSettings.AutocastInTransporters)
            return;

        // The psycast takes the psyfocus for a book, then leaves it as it was. Its own check of the target turns away what's
        // already at the best quality the pawn can reach
        __result = TryCast(
            pawn,
            ability,
            thing => thing is not Book && thing.TryGetQuality(out _),
            thing => thing.TryGetQuality(out var quality) ? (int)quality + 1f : 0f
        );
    }

    // The weights are Better Autocast's own: what's nearest done is likeliest to be picked
    private static bool TryCast(Pawn pawn, Ability ability, Predicate<Thing> wanted, Func<Thing, float> weight)
    {
        if (!pawn.Spawned)
            return false;

        var found = new List<(Thing Item, CompTransporter Transporter, IntVec3 Cell)>();
        foreach (var building in pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.Transporter))
        {
            if (building.Faction != Faction.OfPlayer || building.TryGetComp<CompTransporter>() is not { } transporter)
                continue;

            var cell = IntVec3.Invalid;
            foreach (var item in transporter.innerContainer)
            {
                if (item.def.category != ThingCategory.Item || !wanted(item) || !pawn.CanReserve(item) || !ability.ValidateTarget(item, false))
                    continue;

                // Only looked for once there's something to cast on
                if (!cell.IsValid)
                    cell = CellBeside(building, pawn);
                if (!cell.IsValid)
                    break;
                found.Add((item, transporter, cell));
            }
        }

        if (!found.TryRandomElementByWeight(candidate => weight(candidate.Item), out var chosen))
            return false;

        Cast(pawn, ability, chosen.Item, chosen.Transporter, chosen.Cell);
        return true;
    }

    private static void Cast(Pawn pawn, Ability ability, Thing item, CompTransporter transporter, IntVec3 cell)
    {
        ability.CreateCastJob(new[] { new GlobalTargetInfo(cell, pawn.Map) });
        var comp = ability.Comp;
        if (comp.currentlyCasting != ability || pawn.CurJob is not { } job || job.def != ability.def.jobDef)
            return;

        // The pawn has only started walking, so nothing has read the targets yet
        comp.currentlyCastingTargets = [new GlobalTargetInfo(item)];
        // So that no one else casts on it meanwhile
        pawn.Reserve(item, job, errorOnFailed: false);
        // The transporter left, or the item was taken out. Not kept in a save made during the cast
        pawn.jobs.curDriver.AddFailCondition(() => !transporter.parent.Spawned || item.ParentHolder != transporter);
    }

    private static IntVec3 CellBeside(Thing building, Pawn pawn)
    {
        if (!pawn.Drafted && building.IsForbidden(pawn))
            return IntVec3.Invalid;

        var map = pawn.Map;
        var danger = pawn.Drafted ? Danger.Deadly : pawn.NormalMaxDanger();
        var best = IntVec3.Invalid;
        foreach (var cell in building.OccupiedRect().ExpandedBy(1).EdgeCells)
        {
            if (cell.InBounds(map) && cell.Standable(map)
                && (!best.IsValid || cell.DistanceToSquared(pawn.Position) < best.DistanceToSquared(pawn.Position))
                && (pawn.Drafted || !cell.IsForbidden(pawn))
                && pawn.CanReach(cell, PathEndMode.OnCell, danger))
            {
                best = cell;
            }
        }

        return best;
    }
}
