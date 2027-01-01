using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AutoSurgeryPolicy;
using HarmonyLib;
using Ordo.Tweaks;
using ReSpliceCore;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Xenogerms by kind: orders for ReSplice's duplicator (XenogermDuplicatorOrders), the window that picks one to implant
// (XenogermSelectionGrouped) and Auto Surgery Policy leaving the last one (AutoSurgeryKeepLastXenogerm). ReSplice's and Auto
// Surgery Policy's types stay inside method bodies.
public static partial class TweaksScenarios
{
    private const string ReSpliceId = "ReSplice.XOTR.Core";

    private const string XenogermName = "Ordotest";

    private static List<GeneDef> XenogermGenes(bool archite, int count) =>
        DefDatabase<GeneDef>.AllDefsListForReading.Where(gene => gene.biostatArc > 0 == archite && gene.prerequisite == null).Take(count).ToList();

    // Three plain genes and three archite ones, or fewer archite ones
    private static Xenogerm TestXenogerm(ScenarioContext context, int x, int z, int archites = 3)
    {
        var xenogerm = (Xenogerm)context.Place(ThingDefOf.Xenogerm, x, z);
        xenogerm.Initialize([], XenogermName, XenotypeIconDefOf.Basic);
        foreach (var gene in XenogermGenes(false, 3).Concat(XenogermGenes(true, 3).Take(archites)))
        {
            xenogerm.GeneSet.AddGene(gene);
        }

        return xenogerm;
    }

    private static Building TestDuplicator(ScenarioContext context, int x, int z) =>
        context.Build(ThingDef.Named("RS_XenoGermDuplicator"), x, z, powered: true);

    private static List<Xenogerm> TestXenogerms(ScenarioContext context) =>
        context.Map.listerThings.ThingsOfDef(ThingDefOf.Xenogerm).OfType<Xenogerm>().ToList();

    private static void Fuel(Building duplicator, float amount) =>
        AccessTools.Field(typeof(CompRefuelable), "fuel").SetValue(duplicator.TryGetComp<CompRefuelable>(), amount);

    // Puts the xenogerm the order chose inside, as a hauler would
    private static void Insert(Building duplicator)
    {
        var machine = (Building_XenogermDuplicator)duplicator;
        var chosen = machine.xenogermToDuplicate;
        chosen.DeSpawn();
        machine.TryAcceptThing(chosen);
        machine.StartJob();
    }

    // Leaves a few ticks of the copy to do
    private static void NearlyDone(Building duplicator)
    {
        var machine = (Building_XenogermDuplicator)duplicator;
        machine.ticksDone = machine.DuplicationDuration(machine.StoredXenogerm) - 5;
    }

    // The window lists kinds, a hauler brings the nearest free one and the capsules with the target level at 0, the copies have
    // every gene, and the original comes out at the end
    private static async Task XenogermDuplicatorOrder(ScenarioContext context)
    {
        var duplicator = TestDuplicator(context, 0, 0);
        var machine = (Building_XenogermDuplicator)duplicator;
        var far = TestXenogerm(context, -9, -6);
        var near = TestXenogerm(context, -4, 0);
        var forbidden = TestXenogerm(context, -2, 0);
        forbidden.SetForbidden(true);
        var lacking = TestXenogerm(context, 3, 0, archites: 1);
        context.Place(ThingDefOf.ArchiteCapsule, -6, 4, stackCount: 5);
        context.Place(ThingDefOf.ArchiteCapsule, -7, 4, stackCount: 5);

        Stage.Select(duplicator);
        string label = "RS.DuplicateXenogerm".Translate() + "...";
        var button = duplicator.GetGizmos().OfType<Command_Action>().Where(gizmo => gizmo.defaultLabel == label).ToList();
        context.Check($"one duplicate button ({button.Count})", button.Count == 1);
        button.FirstOrDefault()?.action();
        var dialog = Find.WindowStack.WindowOfType<Dialog_DuplicateXenogerm>();
        context.Check("it opens the window", dialog != null);
        if (dialog == null)
        {
            return;
        }

        try
        {
            var groups = dialog.Groups;
            context.Check($"a row per kind: {string.Join(", ", groups.Select(group => group.all.Count))}", groups.Count == 2 && groups[0].all.Count == 3 && groups[1].all.Count == 1);
            context.Check($"the fuller one has two free ({groups[0].free.Count})", groups[0].free.Count == 2 && groups[0].missing.Count == 0);
            context.Check($"the other says what it lacks ({groups[1].missing.Count})", groups[1].all[0] == lacking && groups[1].missing.Count == 2);
            context.Check("nothing chosen, so it can't be accepted", dialog.Problem() != null);
            dialog.selected = groups[0].kind;
            dialog.target = 2;
            context.Check("then it can", dialog.Problem() == null);
            dialog.Accept();
        }
        finally
        {
            Find.WindowStack.TryRemove(dialog, false);
        }

        context.Check("the nearest that isn't forbidden is chosen", machine.xenogermToDuplicate == near);
        // Used elsewhere meanwhile: another takes its place
        near.SetForbidden(true);
        await context.Step(120);
        context.Check("another is chosen once it's forbidden", machine.xenogermToDuplicate == far);

        var hauler = context.Worker(-3, -3, WorkTypeDefOf.Hauling);
        await context.Until($"it's inside, {Stage.Describe(hauler)}", () => machine.StoredXenogerm == far, 6000);
        var refuelable = duplicator.TryGetComp<CompRefuelable>();
        await context.Until($"the capsules are brought ({refuelable.Fuel})", () => refuelable.Fuel >= 3f, 6000);
        await context.Step(30);
        context.Check($"it works ({machine.ticksDone})", machine.ticksDone > 0);
        NearlyDone(duplicator);
        await context.Step(30);
        context.Check($"one copy: {TestXenogerms(context).Count}", TestXenogerms(context).Count == 4);
        context.Check("the original stays inside", machine.StoredXenogerm == far);
        await context.Until($"capsules for the second are brought ({refuelable.Fuel})", () => refuelable.Fuel >= 3f && machine.ticksDone > 0, 6000);
        NearlyDone(duplicator);
        await context.Step(30);
        var whole = TestXenogerms(context).Count(xenogerm => xenogerm.GeneSet.GenesListForReading.Count == 6);
        context.Check($"two copies with every gene, and the original is out: {whole}", whole == 5 && far.Spawned && machine.StoredXenogerm == null);
        context.Check("the order is done", duplicator.TryGetComp<CompXenogermDuplicatorOrder>().order == null && machine.xenogermToDuplicate == null);
        context.Check($"the target level is the player's again ({refuelable.TargetFuelLevel})", refuelable.TargetFuelLevel == 0f);
    }

    // One capsule of three: refueled from there, and no work until it has them. ReSplice alone does neither
    private static Task XenogermCapsules(ScenarioContext context, bool on) =>
        WithSetting("XenogermDuplicatorOrders", on ? "true" : "false", async () =>
        {
            var duplicator = TestDuplicator(context, 0, 0);
            var machine = (Building_XenogermDuplicator)duplicator;
            var original = TestXenogerm(context, -4, 0);
            var refuelable = duplicator.TryGetComp<CompRefuelable>();
            Fuel(duplicator, 1f);
            if (on)
            {
                duplicator.TryGetComp<CompXenogermDuplicatorOrder>().Place(new XenogermOrder(XenogermKind.Of(original), false, XenogermRepeat.Count, 1));
            }
            else
            {
                context.Check("ReSplice's own button is there", duplicator.GetGizmos().OfType<Command_Action>().Any(gizmo => gizmo.defaultLabel == "RS.DuplicateXenogerm".Translate()));
                refuelable.TargetFuelLevel = 3f;
                machine.xenogermToDuplicate = original;
            }

            context.Check($"refueled from 1 of 3: {refuelable.ShouldAutoRefuelNow}", refuelable.ShouldAutoRefuelNow == on);
            Insert(duplicator);
            await context.Step(60);
            context.Check($"works with 1 of 3 capsules: {machine.ticksDone}", machine.ticksDone > 0 != on);
            if (on)
            {
                var text = duplicator.GetInspectString();
                context.Check($"it says what it waits for: {text}", text.Contains("Ordo_Tweaks_XenogermCapsules".Translate(2)));
                Fuel(duplicator, 3f);
                await context.Step(10);
                context.Check($"it works with 3 ({machine.ticksDone})", machine.ticksDone > 0);
            }

            NearlyDone(duplicator);
            await context.Step(30);
            var copies = TestXenogerms(context).Where(xenogerm => xenogerm != original).ToList();
            var genes = copies.Count == 1 ? copies[0].GeneSet.GenesListForReading.Count : -1;
            context.Check($"the copy has {(on ? "all 6" : "4")} genes: {genes}", genes == (on ? 6 : 4));
            context.Check("the original is out", original.Spawned);
        });

    // Without archite genes: no capsules, and a name of its own
    private static async Task XenogermWithoutArchites(ScenarioContext context)
    {
        var duplicator = TestDuplicator(context, 0, 0);
        var original = TestXenogerm(context, -4, 0);
        var comp = duplicator.TryGetComp<CompXenogermDuplicatorOrder>();
        comp.Place(new XenogermOrder(XenogermKind.Of(original), true, XenogermRepeat.Forever, 1));
        Insert(duplicator);
        await context.Step(10);
        NearlyDone(duplicator);
        await context.Step(30);
        var copy = TestXenogerms(context).FirstOrDefault(xenogerm => xenogerm != original);
        context.Check($"the copy has the 3 plain genes: {copy?.GeneSet}", copy?.GeneSet.GenesListForReading.Count == 3);
        context.Check($"and another name: {copy?.xenotypeName}", copy != null && copy.xenotypeName != XenogermName);
        context.Check($"forever goes on: {comp.order?.made}", comp.order?.made == 1);
        comp.Cancel();
        context.Check("canceled: the original is out and there's no order", original.Spawned && comp.order == null);
    }

    // Keep 1 in stock: starts again once the copy is meant for somebody. The order survives a save
    private static async Task XenogermStock(ScenarioContext context)
    {
        var duplicator = TestDuplicator(context, 0, 0);
        var machine = (Building_XenogermDuplicator)duplicator;
        var original = TestXenogerm(context, -4, 0, archites: 0);
        var comp = duplicator.TryGetComp<CompXenogermDuplicatorOrder>();
        comp.Place(new XenogermOrder(XenogermKind.Of(original), false, XenogermRepeat.Stock, 1));
        Insert(duplicator);
        await context.Step(120);
        context.Check($"the one inside isn't stock, so it works ({machine.ticksDone})", machine.ticksDone > 0);
        NearlyDone(duplicator);
        await context.Step(200);
        context.Check($"with one in stock it stops ({machine.ticksDone})", machine.ticksDone == 0 && machine.StoredXenogerm == original);
        var copy = TestXenogerms(context).FirstOrDefault();
        if (copy == null)
        {
            context.Fail("there's no copy");
            return;
        }

        var path = Path.Combine(Path.GetTempPath(), "ordo_xenogermorder_test.xml");
        try
        {
            var saved = comp.order;
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref saved, "order");
            Scribe.saver.FinalizeSaving();
            XenogermOrder loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "order");
            Scribe.loader.FinalizeLoading();
            context.Check("the order loads as it was saved", loaded != null && loaded.original.Matches(original) && loaded.product.Matches(original)
                && loaded.repeat == XenogermRepeat.Stock && loaded.target == 1 && loaded.made == 1);
        }
        finally
        {
            File.Delete(path);
        }

        var pawn = context.Colonist(4, 4);
        copy.targetPawn = pawn;
        await context.Step(120);
        context.Check($"once it's meant for somebody, it makes another ({machine.ticksDone})", machine.ticksDone > 0);
        copy.targetPawn = null;
        comp.Cancel();

        // The original and the copy are both out, so with one on its way in, the other is the stock
        comp.Place(new XenogermOrder(XenogermKind.Of(original), false, XenogermRepeat.Stock, 1));
        await context.Step(60);
        context.Check($"enough in stock before the original is in: {comp.Waiting()}",
            machine.StoredXenogerm == null && comp.Waiting() == "Ordo_Tweaks_XenogermStocked".Translate());
        comp.Cancel();
    }

    // Three of a kind, one meant for somebody, and one that lacks genes
    private static Task XenogermSelectionScenario(ScenarioContext context, bool on) =>
        WithSetting("XenogermSelectionGrouped", on ? "true" : "false", () =>
        {
            var pawn = context.Colonist(0, 0);
            var other = context.Colonist(6, 6);
            var taken = TestXenogerm(context, 1, 0);
            taken.targetPawn = other;
            var far = TestXenogerm(context, 8, 0);
            var near = TestXenogerm(context, 3, 0);
            var lacking = TestXenogerm(context, 2, 0, archites: 0);
            var dialog = new Dialog_SelectXenogerm(pawn, pawn.Map, taken, _ => { });
            if (on)
            {
                context.Check($"a row per kind, with the nearest free one: {dialog.xenogerms.Count}", dialog.xenogerms.SequenceEqual([near, lacking]));
                context.Check("one chosen before stands for its kind", dialog.selected == near);
                var note = XenogermRows.Note(XenogermGroup.Make([taken, far, near])[0]);
                context.Check($"the note says who one is for: {note}", note.Contains(other.LabelShortCap));
            }
            else
            {
                context.Check($"a row for each: {dialog.xenogerms.Count}", dialog.xenogerms.Count == 4 && dialog.selected == taken);
            }

            taken.targetPawn = null;
            return Task.CompletedTask;
        });

    // The rule's xenogerm: never the one that lacks genes, and with a duplicator not the last whole one
    private static Task AutoSurgeryKeepsXenogerm(ScenarioContext context, bool on) =>
        WithSetting("AutoSurgeryKeepLastXenogerm", on ? "true" : "false", () =>
        {
            Xenogerm Found() => AutoSurgeryWorker.FindAvailableXenogerm(context.Map, XenogermName);

            var lacking = TestXenogerm(context, 2, 0, archites: 0);
            var whole = TestXenogerm(context, 4, 0);
            if (!on)
            {
                TestDuplicator(context, -4, 0);
                context.Check("off: the first of the name is taken", Found() != null);
                whole.Destroy();
                context.Check("off: the last one too", Found() == lacking);
                return Task.CompletedTask;
            }

            context.Check("without a duplicator, the last whole one is taken", Found() == whole);
            var duplicator = TestDuplicator(context, -4, 0);
            context.Check("with one, it's kept", Found() == null);
            var second = TestXenogerm(context, 6, 0);
            context.Check("one of two is taken", Found() is { } found && (found == whole || found == second));
            second.SetForbidden(true);
            context.Check("a forbidden one is one kept", Found() == whole);
            second.Destroy();
            var third = TestXenogerm(context, 8, 0);
            duplicator.TryGetComp<CompXenogermDuplicatorOrder>().Place(new XenogermOrder(XenogermKind.Of(whole), false, XenogermRepeat.Forever, 1));
            context.Check("the one waiting to be copied isn't taken, the other is", Found() is { } free && free != XenogermDuplicators.WantedBy(duplicator));
            Insert(duplicator);
            context.Check("with one inside the duplicator, the last outside is taken", Found() == whole || Found() == third);
            duplicator.TryGetComp<CompXenogermDuplicatorOrder>().Cancel();
            return Task.CompletedTask;
        });

    // Both windows drawn, with everything a row can say
    private static async Task XenogermWindowsDraw(ScenarioContext context)
    {
        var duplicator = TestDuplicator(context, 0, 0);
        var pawn = context.Colonist(-6, 0);
        TestXenogerm(context, 3, 0);
        TestXenogerm(context, 4, 0).targetPawn = pawn;
        TestXenogerm(context, 5, 0).SetForbidden(true);
        TestXenogerm(context, 6, 0, archites: 0);
        context.Place(ThingDefOf.ArchiteCapsule, -6, 4, stackCount: 5);
        var comp = duplicator.TryGetComp<CompXenogermDuplicatorOrder>();
        Window dialog = new Dialog_DuplicateXenogerm(comp);
        ((Dialog_DuplicateXenogerm)dialog).selected = ((Dialog_DuplicateXenogerm)dialog).Groups[0].kind;
        Find.WindowStack.Add(dialog);
        try
        {
            await context.Frames(10);
            await context.Screenshot("xenogerm_duplicator_window");
            context.Check("the duplicator's window is still open after drawing", Find.WindowStack.IsOpen(dialog));
            ((Dialog_DuplicateXenogerm)dialog).Accept();
            Stage.Select(duplicator);
            await context.Frames(10);
            await context.Screenshot("xenogerm_duplicator_selected");
            dialog = new Dialog_SelectXenogerm(pawn, pawn.Map, null, _ => { });
            Find.WindowStack.Add(dialog);
            await context.Frames(10);
            await context.Screenshot("xenogerm_select_window");
            context.Check("the implant window is still open after drawing", Find.WindowStack.IsOpen(dialog));
        }
        finally
        {
            Find.WindowStack.TryRemove(dialog, false);
            comp.Cancel();
            foreach (var xenogerm in TestXenogerms(context))
            {
                xenogerm.targetPawn = null;
            }
        }
    }
}
