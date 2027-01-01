using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.BillThings;

public enum BillStateKind
{
    Working,
    Ready,
    Blocked,
    Suspended,
    Satisfied,
}

// Whether a bill is being worked on, and if not, why. Working it out looks at every worker and the map's items, so a
// result is kept for a second and only a few are renewed in one frame. Changing the bill's settings drops it.
public class BillState
{
    private const float MaxAge = 1f;
    private const int RenewalsPerFrame = 2;

    private static readonly Dictionary<Bill, BillState> cache = new();
    private static int renewalFrame;
    private static int renewals;

    public readonly BillStateKind Kind;
    public readonly string Text;
    // What's been started of it, or null
    public readonly BillWork Work;
    private float time;
    private (bool, BillRepeatModeDef, int, int, bool, int) key;

    private BillState(
        BillStateKind kind,
        string text,
        BillWork work = null,
        bool showDone = false
    )
    {
        Kind = kind;
        Work = work;
        Text = showDone && BillThingsMod.Settings.workProgress && work?.Done is { } done
            ? "Ordo_BillThings_TextDone".Translate(text, done.ToStringPercent()).ToString()
            : text;
    }

    public static BillState Of(
        Bill bill,
        Building_WorkTable bench
    )
    {
        var key = KeyOf(bill);
        if (cache.TryGetValue(bill, out var state) && state.key == key)
        {
            if (Time.realtimeSinceStartup - state.time < MaxAge)
                return state;
            if (renewalFrame != Time.frameCount)
            {
                renewalFrame = Time.frameCount;
                renewals = 0;
            }

            if (++renewals > RenewalsPerFrame)
                return state;
        }

        if (cache.Count > 300)
            cache.Clear();
        state = Read(bill, bench);
        state.time = Time.realtimeSinceStartup;
        // Reading a bill can pause or unpause it
        state.key = KeyOf(bill);
        return cache[bill] = state;
    }

    private static (bool, BillRepeatModeDef, int, int, bool, int) KeyOf(
        Bill bill
    ) => bill is Bill_Production production
        ? (bill.suspended, production.repeatMode, production.targetCount, production.repeatCount, production.paused, production.unpauseWhenYouHave)
        : (bill.suspended, null, 0, 0, false, 0);

    // Uncached
    public static BillState Read(
        Bill bill,
        Building_WorkTable bench
    )
    {
        var pawns = Workers.On(bench.Map);
        var work = BillWork.Of(bill, bench, pawns);
        if (bill.suspended)
            return new BillState(BillStateKind.Suspended, "Ordo_BillThings_Suspended".Translate(), work, true);
        if (work?.Worker != null)
            return new BillState(BillStateKind.Working, "Ordo_BillThings_Working".Translate(work.Worker.LabelShortCap), work, true);
        if (bill is Bill_Autonomous { State: not FormingState.Gathering } forming)
            return new BillState(BillStateKind.Working, forming.StatusString.NullOrEmpty() ? "Ordo_BillThings_InProgress".Translate().ToString() : forming.StatusString.Trim());
        if (!bill.ShouldDoNow())
            return NotNow(bill, work);

        var blocked = BenchProblem(bench);
        if (blocked == null && work?.Item != null)
        {
            var problem = FinishingProblem(bill, bench, pawns, work);
            if (problem == null)
                return new BillState(BillStateKind.Ready, WillFinish(bill, work), work, true);
            // The bill waits for the item it's bound to; without one, someone else starts another
            if (work.Bound)
                blocked = problem;
        }

        blocked ??= WorkerProblem(bill, bench, pawns) ?? IngredientProblem(bill, bench);
        return blocked != null
            ? new BillState(BillStateKind.Blocked, blocked, work)
            : new BillState(BillStateKind.Ready, "Ordo_BillThings_Ready".Translate(), work);
    }

    private static string WillFinish(
        Bill bill,
        BillWork work
    )
    {
        if (!work.Shared)
            return "Ordo_BillThings_WillFinish".Translate(work.StarterName);
        return bill.PawnRestriction is { } only ? "Ordo_BillThings_WillFinish".Translate(only.LabelShortCap) : "Ordo_BillThings_AnyoneFinishes".Translate();
    }

    // Why the colonist who started the item, or anyone when they can all finish it, can't finish it here, or null
    private static string FinishingProblem(
        Bill bill,
        Building_WorkTable bench,
        List<Pawn> pawns,
        BillWork work
    )
    {
        if (work.Item.IsForbidden(Faction.OfPlayer))
            return "Ordo_BillThings_ItemForbidden".Translate();
        if (work.Shared)
            return WorkerProblem(bill, bench, pawns);
        var starter = work.Item.Creator;
        var givers = Workers.GiversFor(bench.def, bill.recipe);
        if (!pawns.Contains(starter) || starter.Downed || givers.Count > 0 && !Workers.Assigned(starter, givers))
            return "Ordo_BillThings_StarterAway".Translate(work.StarterName);
        var allowed = bill.PawnAllowedToStartAnew(starter) && bill.recipe.PawnSatisfiesSkillRequirements(starter);
        JobFailReason.Clear();
        return allowed ? null : "Ordo_BillThings_StarterNotAllowed".Translate(work.StarterName);
    }

    private static BillState NotNow(
        Bill bill,
        BillWork work
    )
    {
        if (bill is Bill_Production production)
        {
            if (production.paused)
                return new BillState(BillStateKind.Satisfied, "Ordo_BillThings_PausedUntil".Translate(production.unpauseWhenYouHave), work);
            if (production.repeatMode == BillRepeatModeDefOf.RepeatCount && production.repeatCount <= 0)
                return new BillState(BillStateKind.Satisfied, "Ordo_BillThings_Done".Translate(), work);
            // Mods add repeat modes of their own; with those, what isn't due counts as satisfied
            if (production.repeatMode != BillRepeatModeDefOf.RepeatCount && production.repeatMode != BillRepeatModeDefOf.Forever
                && !(production.repeatMode == BillRepeatModeDefOf.TargetCount && bill.recipe.WorkerCounter.CountProducts(production) < production.targetCount))
                return new BillState(BillStateKind.Satisfied, "Ordo_BillThings_Satisfied".Translate(), work);
        }

        // Another mod holds it back, such as Defaults for a recipe that isn't researched
        return new BillState(BillStateKind.Blocked, (bill.recipe.AvailableNow ? "Ordo_BillThings_NotAvailable" : "Ordo_BillThings_NotResearched").Translate(), work);
    }

    private static string BenchProblem(
        Building_WorkTable bench
    )
    {
        if (bench.GetComp<CompBreakdownable>() is { BrokenDown: true })
            return "Ordo_BillThings_BrokenDown".Translate();
        if (!bench.CanWorkWithoutPower && bench.GetComp<CompPowerTrader>() is not { PowerOn: true })
            return "Ordo_BillThings_NoPower".Translate();
        // An empty bench is only a problem with nothing to refuel it
        if (bench.GetComp<CompRefuelable>() is { HasFuel: false } fuel && !Stock.Of(bench.Map).HasAny(fuel.Props.fuelFilter))
            return "Ordo_BillThings_NoFuel".Translate();
        return null;
    }

    private static string WorkerProblem(
        Bill bill,
        Building_WorkTable bench,
        List<Pawn> pawns
    )
    {
        var recipe = bill.recipe;
        var givers = Workers.GiversFor(bench.def, recipe);
        if (givers.Count == 0)
            return null;
        var work = givers[0].workType.labelShort.CapitalizeFirst();
        var assigned = pawns.Where(pawn => Workers.Assigned(pawn, givers)).ToList();
        if (bill.PawnRestriction is { } only)
        {
            if (!pawns.Contains(only))
                return "Ordo_BillThings_PawnNotHere".Translate(only.LabelShortCap);
            if (!assigned.Contains(only))
                return "Ordo_BillThings_PawnNotAssigned".Translate(only.LabelShortCap, work);
        }

        if (assigned.Count == 0)
            return "Ordo_BillThings_NoneAssigned".Translate(work);
        var allowed = assigned.Where(pawn => bill.PawnAllowedToStartAnew(pawn)).ToList();
        JobFailReason.Clear();
        if (allowed.Count == 0)
        {
            var range = bill.allowedSkillRange;
            return recipe.workSkill != null && (range.min > 0 || range.max < 20)
                ? "Ordo_BillThings_SkillRange".Translate(recipe.workSkill.LabelCap, range.min, range.max)
                : "Ordo_BillThings_WorkerLimits".Translate();
        }

        var skilled = allowed.Where(recipe.PawnSatisfiesSkillRequirements).ToList();
        if (skilled.Count == 0)
        {
            var requirement = recipe.skillRequirements.FirstOrDefault(needed => !allowed.Any(needed.PawnSatisfies)) ?? recipe.skillRequirements[0];
            return "Ordo_BillThings_NeedsSkill".Translate(requirement.skill.LabelCap, requirement.minLevel);
        }

        return skilled.All(pawn => pawn.Downed) ? "Ordo_BillThings_Downed".Translate(skilled.Select(pawn => pawn.LabelShortCap).ToCommaList()) : null;
    }

    private static string IngredientProblem(
        Bill bill,
        Building_WorkTable bench
    )
    {
        var missing = Stock.Of(bench.Map).Missing(bill.recipe, bill, bench);
        return missing.Count == 0 ? null : "Ordo_BillThings_Missing".Translate(missing.Select(Describe).ToCommaList());
    }

    private static string Describe(
        MissingIngredient missing
    )
    {
        var text = missing.Needed.ToString("0.##") + "x " + (missing.OnlyDef?.label ?? missing.Ingredient.filter.Summary);
        var have = missing.OnlyDef != null && missing.Have > 0f ? missing.Have.ToString("0") : null;
        if (missing.Elsewhere > 0)
            return have != null
                ? "Ordo_BillThings_MissingHaveElsewhere".Translate(text, have, missing.Elsewhere)
                : "Ordo_BillThings_MissingElsewhere".Translate(text, missing.Elsewhere);
        return have != null ? "Ordo_BillThings_MissingHave".Translate(text, have) : text;
    }
}
