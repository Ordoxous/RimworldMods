using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.PolicyThings;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Exceptions of apparel policies. The policies are never added to the save's.
public static class PolicyThingsApparelScenarios
{
    // Suite: "apparel"
    public static readonly List<Scenario> All = new()
    {
        new("apparel_setup", "apparel setup", Setup),
        new("apparel_exception_decides", "apparel", Decides),
        new("apparel_taken_off", "apparel", TakenOff),
        new("apparel_put_on", "apparel", PutOn),
        new("apparel_saved_and_copied", "apparel", SavedAndCopied),
        new("apparel_window", "apparel", Window)
    };

    public static ThingDef Shirt => DefDatabase<ThingDef>.GetNamed("Apparel_BasicShirt");
    public static ThingDef Pants => DefDatabase<ThingDef>.GetNamed("Apparel_Pants");

    public static ApparelPolicy ExcellentOnly()
    {
        var policy = new ApparelPolicy(-1, "test exceptions");
        policy.filter.SetAllow(ThingCategoryDefOf.Apparel, true);
        policy.filter.AllowedQualityLevels = new QualityRange(QualityCategory.Excellent, QualityCategory.Legendary);
        return policy;
    }

    public static ApparelException AddException(
        ApparelPolicy policy,
        QualityCategory atLeast,
        params ThingDef[] defs
    )
    {
        var exception = ApparelException.From(policy.filter);
        foreach (var def in defs)
            exception.filter.SetAllow(def, true);
        exception.filter.AllowedQualityLevels = new QualityRange(atLeast, QualityCategory.Legendary);
        ApparelExceptions.Of(policy).Add(exception);
        return exception;
    }

    private static Apparel Make(
        ThingDef def,
        QualityCategory quality
    )
    {
        var apparel = (Apparel)ThingMaker.MakeThing(def, ThingDefOf.Cloth);
        apparel.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
        return apparel;
    }

    private static Job Optimize(
        Pawn pawn
    )
    {
        pawn.mindState.nextApparelOptimizeTick = 0;
        return new JobGiver_OptimizeApparel().TryGiveJob(pawn);
    }

    private static Task Setup(
        ScenarioContext context
    )
    {
        foreach (var method in new[]
                 {
                     AccessTools.Method(typeof(JobGiver_OptimizeApparel), "TryGiveJob"), AccessTools.Method(typeof(Dialog_ManageApparelPolicies), "DoContentsRect"),
                     AccessTools.Method(typeof(ApparelPolicy), "ExposeData"), AccessTools.Method(typeof(ApparelPolicy), "CopyFrom")
                 })
        {
            var info = Harmony.GetPatchInfo(method);
            context.Check($"{method.DeclaringType.Name}.{method.Name} is patched",
                info != null && info.Transpilers.Concat(info.Postfixes).Any(patch => patch.owner == PolicyThingsMod.HarmonyId));
        }

        return Task.CompletedTask;
    }

    private static Task Decides(
        ScenarioContext context
    )
    {
        var policy = ExcellentOnly();
        var good = Make(Shirt, QualityCategory.Good);
        bool Allowed(Thing thing) => ApparelExceptions.Allows(policy, thing);
        context.Check("without exceptions, a good shirt isn't allowed", !Allowed(good));

        policy.filter.SetAllow(SpecialThingFilterDefOf.AllowDeadmansApparel, false);
        var started = ApparelException.From(policy.filter);
        context.Check("a new exception is for nothing, with the policy's conditions", started.filter.AllowedDefCount == 0
            && started.filter.AllowedQualityLevels == policy.filter.AllowedQualityLevels && !started.filter.Allows(SpecialThingFilterDefOf.AllowDeadmansApparel));

        var exception = AddException(policy, QualityCategory.Good, Shirt);
        context.Check("a good shirt is allowed", Allowed(good));
        context.Check("a normal one isn't", !Allowed(Make(Shirt, QualityCategory.Normal)));
        context.Check("nor are good pants, but excellent ones are", !Allowed(Make(Pants, QualityCategory.Good)) && Allowed(Make(Pants, QualityCategory.Excellent)));

        policy.filter.SetAllow(Shirt, false);
        context.Check("a shirt the policy doesn't tick is allowed by its exception", Allowed(good));

        var tainted = Make(Shirt, QualityCategory.Good);
        tainted.WornByCorpse = true;
        context.Check("tainted ones aren't, as in the policy", !Allowed(tainted));
        exception.filter.SetAllow(SpecialThingFilterDefOf.AllowDeadmansApparel, true);
        context.Check("until the exception allows them", Allowed(tainted));

        var worn = Make(Shirt, QualityCategory.Good);
        worn.HitPoints = worn.MaxHitPoints / 4;
        context.Check("worn out ones are allowed", Allowed(worn));
        exception.filter.AllowedHitPointsPercents = new FloatRange(0.5f, 1f);
        context.Check("until the exception wants half the hit points", !Allowed(worn));

        AddException(policy, QualityCategory.Awful, Shirt);
        context.Check("the first exception for an item counts", !Allowed(Make(Shirt, QualityCategory.Normal)));
        AddException(policy, QualityCategory.Legendary, Pants);
        context.Check("an exception can be stricter than the policy", !Allowed(Make(Pants, QualityCategory.Excellent)));
        return Task.CompletedTask;
    }

    private static Task TakenOff(
        ScenarioContext context
    )
    {
        var policy = ExcellentOnly();
        var pawn = context.Colonist(0, 0);
        var shirt = Make(Shirt, QualityCategory.Good);
        var pants = Make(Pants, QualityCategory.Good);
        pawn.apparel.Wear(shirt);
        pawn.apparel.Wear(pants);
        pawn.outfits.CurrentApparelPolicy = policy;
        AddException(policy, QualityCategory.Good, Shirt);

        var job = Optimize(pawn);
        context.Check($"the good pants come off: {job}", job?.def == JobDefOf.RemoveApparel && job.targetA.Thing == pants);
        pawn.apparel.Remove(pants);
        pants.Destroy();
        job = Optimize(pawn);
        context.Check($"the good shirt stays on: {job}", job == null);
        ApparelExceptions.Of(policy).Clear();
        job = Optimize(pawn);
        context.Check($"and comes off without the exception: {job}", job?.def == JobDefOf.RemoveApparel && job.targetA.Thing == shirt);
        return Task.CompletedTask;
    }

    private static Task PutOn(
        ScenarioContext context
    )
    {
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
        context.Map.zoneManager.RegisterZone(zone);
        foreach (var cell in CellRect.FromLimits(context.Cell(-4, 0), context.Cell(-2, 0)))
            zone.AddCell(cell);
        Thing Store(ThingDef def, QualityCategory quality, int x)
        {
            var thing = context.Place(def, x, 0, ThingDefOf.Cloth);
            thing.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
            return thing;
        }

        Store(Shirt, QualityCategory.Normal, -4);
        Store(Pants, QualityCategory.Good, -3);
        var good = Store(Shirt, QualityCategory.Good, -2);
        var policy = ExcellentOnly();
        var pawn = context.Colonist(0, 0);
        pawn.outfits.CurrentApparelPolicy = policy;
        var job = Optimize(pawn);
        context.Check($"nothing here is excellent: {job}", job == null);
        AddException(policy, QualityCategory.Good, Shirt);
        job = Optimize(pawn);
        context.Check($"with the exception, the good shirt is put on: {job}", job?.def == JobDefOf.Wear && job.targetA.Thing == good);
        return Task.CompletedTask;
    }

    private static Task SavedAndCopied(
        ScenarioContext context
    )
    {
        var plain = Scribe.saver.DebugOutputFor(ExcellentOnly());
        context.Check("a policy without exceptions saves nothing extra", !plain.Contains("ordoExceptions"));

        var policy = ExcellentOnly();
        AddException(policy, QualityCategory.Good, Shirt);
        AddException(policy, QualityCategory.Normal, Pants);
        var path = Path.Combine(Path.GetTempPath(), "ordo_policythings_apparel_test.xml");
        ApparelPolicy loaded = null;
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref policy, "policy");
            Scribe.saver.FinalizeSaving();
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "policy");
            Scribe.loader.FinalizeLoading();
        }
        finally
        {
            File.Delete(path);
        }

        static string Describe(ApparelPolicy policy) => string.Join("; ", ApparelExceptions.Of(policy)
            .Select(exception => $"{string.Join(",", exception.filter.AllowedThingDefs)} {exception.filter.AllowedQualityLevels}"));
        context.Check($"exceptions are saved and loaded: {Describe(loaded)}", ApparelExceptions.Of(loaded).Count == 2 && Describe(loaded) == Describe(policy));

        var copy = new ApparelPolicy(-2, "copy");
        copy.CopyFrom(policy);
        context.Check($"and copied with the policy: {Describe(copy)}", Describe(copy) == Describe(policy));
        ApparelExceptions.Of(copy)[0].filter.SetAllow(Shirt, false);
        context.Check("the copy's are its own", ApparelExceptions.Of(policy)[0].Covers(Shirt));
        return Task.CompletedTask;
    }

    // Which filter the panel is given, for the policy and for a picked exception. The row of buttons is checked by eye.
    private static Task Window(
        ScenarioContext context
    )
    {
        var policy = ExcellentOnly();
        var exception = AddException(policy, QualityCategory.Good, Shirt);
        var window = new Dialog_ManageApparelPolicies(policy);
        ThingFilter Drawn()
        {
            ExceptionTabs.Show(window);
            return ExceptionTabs.FilterShown(window.SelectedPolicy);
        }

        context.Check("the policy's own filter is shown first", Drawn() == policy.filter && ExceptionTabs.StateShown(window) == window.thingFilterState);
        ExceptionTabs.Pick(window, exception);
        context.Check("then the picked exception's", Drawn() == exception.filter && ExceptionTabs.StateShown(window) == exception.state);
        var other = ExcellentOnly();
        window.SelectedPolicy = other;
        context.Check("not while another policy is selected", Drawn() == other.filter);
        window.SelectedPolicy = policy;
        ApparelExceptions.Of(policy).Remove(exception);
        context.Check("nor once it's deleted", Drawn() == policy.filter);
        return Task.CompletedTask;
    }
}
