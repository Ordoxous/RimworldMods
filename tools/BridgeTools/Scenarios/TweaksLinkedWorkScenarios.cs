using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.Tweaks;
using RimWorld;
using Verse;
using Event = UnityEngine.Event;
using EventType = UnityEngine.EventType;
using Rect = UnityEngine.Rect;

namespace Ordo.BridgeTools.Scenarios;

// LinkedWorkTypes: a work type linked in Fluffy's Work Tab has one level across the colony. The logic runs headless through the
// calls the cell patches make around a real edit; linked_work_tab_clicks sends clicks to the tab's own cells and headers.
public static partial class TweaksScenarios
{
    private const string WorkTabId = "Fluffy.WorkTab";

    // Three colonists and a work type all of them can do, unlinked again afterwards along with whatever else was linked
    private static async Task WithLinkedWork(
        ScenarioContext context,
        Func<Pawn[], WorkTypeDef, Task> run
    )
    {
        var pawns = new[] { context.Colonist(-2, 0), context.Colonist(0, 0), context.Colonist(2, 0) };
        var everyone = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
        var type = new[] { "Hauling", "Cleaning", "PatientBedRest", "BasicWorker" }.Select(name => DefDatabase<WorkTypeDef>.GetNamed(name))
            .FirstOrDefault(work => everyone.All(pawn => !pawn.WorkTypeIsDisabled(work)));
        context.Check($"every colonist can do one work type: {type?.defName}", type != null);
        if (type == null)
        {
            return;
        }

        var links = GameComponent_LinkedWork.Instance;
        var linked = links.Members.ToDictionary(pair => pair.Key, pair => pair.Value);
        var manual = Find.PlaySettings.useWorkPriorities;
        links.Members.Clear();
        Find.PlaySettings.useWorkPriorities = true;
        try
        {
            await WithSetting("LinkedWorkTypes", "true", () => run(pawns, type));
        }
        finally
        {
            links.Members.Clear();
            links.Members.AddRange(linked);
            Find.PlaySettings.useWorkPriorities = manual;
        }
    }

    // As a cell does around a click on it
    private static void EditInTab(
        Pawn pawn,
        WorkTypeDef type,
        Action edit
    )
    {
        var before = LinkedWork.BeforeEdit(pawn, type);
        edit();
        LinkedWork.AfterEdit(pawn, type, before);
    }

    private static string Levels(
        IEnumerable<Pawn> pawns,
        WorkTypeDef type
    ) => string.Join(" ", pawns.Select(pawn => pawn.workSettings.GetPriority(type)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetTaskHour(
        Pawn pawn,
        WorkGiverDef task,
        int priority,
        int hour
    ) => WorkTab.PriorityManager.Get[pawn].SetPriority(task, priority, hour);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int TaskHour(
        Pawn pawn,
        WorkGiverDef task,
        int hour
    ) => WorkTab.PriorityManager.Get[pawn].GetPriority(task, hour);

    private static Task LinkedWorkEditSpreads(
        ScenarioContext context
    ) => WithLinkedWork(context, (pawns, type) =>
    {
        var other = DefDatabase<WorkTypeDef>.AllDefs.First(work => work != type && pawns.All(pawn => !pawn.WorkTypeIsDisabled(work)));
        pawns[0].workSettings.SetPriority(type, 1);
        pawns[1].workSettings.SetPriority(type, 2);
        pawns[2].workSettings.SetPriority(type, 0);
        LinkedWork.Toggle(type);
        context.Check($"linking changes nothing by itself: {Levels(pawns, type)}", Levels(pawns, type) == "1 2 0");
        context.Check("the header knows they differ", LinkedWork.IsLinked(type) && LinkedWork.IsMixed(type));

        EditInTab(pawns[1], type, () => pawns[1].workSettings.SetPriority(type, 4));
        context.Check($"changing one changes all: {Levels(pawns, type)}", Levels(pawns, type) == "4 4 4");
        context.Check("the header knows they agree", !LinkedWork.IsMixed(type));

        var task = type.workGiversByPriority[0];
        EditInTab(pawns[0], type, () => SetTaskHour(pawns[0], task, 1, 5));
        var hours = string.Join(" ", pawns.Select(pawn => $"{TaskHour(pawn, task, 5)}/{TaskHour(pawn, task, 6)}"));
        context.Check($"one task at one hour spreads too, the next hour unchanged: {hours}", hours == "1/4 1/4 1/4");

        EditInTab(pawns[2], type, () => pawns[2].workSettings.SetPriority(type, 0));
        context.Check($"off spreads: {Levels(pawns, type)}", Levels(pawns, type) == "0 0 0");
        context.Check("a colonist's work list follows", !pawns[0].workSettings.WorkGiversInOrderNormal.Any(giver => giver.def.workType == type));

        foreach (var pawn in pawns)
        {
            pawn.workSettings.SetPriority(other, 3);
        }

        EditInTab(pawns[0], other, () => pawns[0].workSettings.SetPriority(other, 1));
        context.Check($"a work type that isn't linked doesn't spread: {Levels(pawns, other)}", Levels(pawns, other) == "1 3 3");

        LinkedWork.Toggle(type);
        EditInTab(pawns[0], type, () => pawns[0].workSettings.SetPriority(type, 2));
        context.Check($"unlinked, it doesn't spread: {Levels(pawns, type)}", Levels(pawns, type) == "2 0 0");
        return Task.CompletedTask;
    });

    // What sets priorities outside the tab's cells: a policy (as Better Pawn Control does), a pawn's work set up again
    private static Task LinkedWorkOnlyEditsSpread(
        ScenarioContext context
    ) => WithLinkedWork(context, (pawns, type) =>
    {
        foreach (var pawn in pawns)
        {
            pawn.workSettings.SetPriority(type, 3);
        }

        LinkedWork.Toggle(type);
        pawns[0].workSettings.SetPriority(type, 1);
        context.Check($"a priority set by code doesn't spread: {Levels(pawns, type)}", Levels(pawns, type) == "1 3 3");
        pawns[0].workSettings.DisableAll();
        LinkedWork.AdoptNewcomers();
        context.Check($"nor does a pawn losing all work: {Levels(pawns, type)}", Levels(pawns, type) == "0 3 3");
        pawns[0].workSettings.EnableAndInitialize();
        return Task.CompletedTask;
    });

    private static Task LinkedWorkNewcomerAndPaste(
        ScenarioContext context
    ) => WithLinkedWork(context, (pawns, type) =>
    {
        foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.ToList())
        {
            pawn.workSettings.SetPriority(type, 4);
        }

        LinkedWork.Toggle(type);
        Pawn newcomer = null;
        for (var tries = 0; tries < 50 && (newcomer == null || newcomer.WorkTypeIsDisabled(type)); tries++)
        {
            newcomer?.Destroy();
            newcomer = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        }

        try
        {
            newcomer.workSettings.EnableAndInitialize();
            newcomer.workSettings.SetPriority(type, 1);
            GenSpawn.Spawn(newcomer, context.Map.Center, context.Map);
            LinkedWork.AdoptNewcomers();
            context.Check($"a new colonist takes the colony's level: {Levels([newcomer], type)}", Levels([newcomer], type) == "4");

            newcomer.workSettings.SetPriority(type, 2);
            LinkedWork.AdoptNewcomers();
            context.Check($"only once, on joining: {Levels([newcomer], type)}", Levels([newcomer], type) == "2");
        }
        finally
        {
            newcomer?.Destroy();
        }

        // The tab's row copy and paste, from a colonist whose linked level was different when copied
        var column = DefDatabase<PawnColumnDef>.GetNamed("CopyPasteWorkPriorities").Worker as PawnColumnWorker_CopyPasteWorkPriorities;
        var other = DefDatabase<WorkTypeDef>.AllDefs.First(work => work != type && pawns.All(pawn => !pawn.WorkTypeIsDisabled(work)));
        AccessTools.Field(AccessTools.TypeByName("WorkTab.PawnColumnWorker_CopyPasteWorkPriorities_CopyFrom_PasteTo"), "_columnBelongTableDef")
            .SetValue(null, PawnTableDefOf.Work);
        pawns[0].workSettings.SetPriority(type, 1);
        pawns[0].workSettings.SetPriority(other, 1);
        pawns[1].workSettings.SetPriority(other, 3);
        column.CopyFrom(pawns[0]);
        pawns[0].workSettings.SetPriority(type, 4);
        column.PasteTo(pawns[1]);
        context.Check($"a pasted row brings the work that isn't linked: {Levels([pawns[1]], other)}", Levels([pawns[1]], other) == "1");
        context.Check($"and leaves the linked one at the colony's level: {Levels(pawns, type)}", Levels(pawns, type) == "4 4 4");
        return Task.CompletedTask;
    });

    private static Task LinkedWorkSaved(
        ScenarioContext context
    ) => WithLinkedWork(context, (pawns, type) =>
    {
        LinkedWork.Toggle(type);
        var links = GameComponent_LinkedWork.Instance;
        links.Members[type].Remove(pawns[2]);
        var members = links.Members[type].Count;
        var path = Path.Combine(Path.GetTempPath(), "ordo_linkedwork_save_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            links.ExposeData();
            Scribe.saver.FinalizeSaving();
            var saved = File.ReadAllText(path);
            context.Check("the save names the linked work type", saved.Contains($"<li>{type.defName}</li>"));

            // The pawns aren't in this file, so their references are registered by hand, as the game's own load does
            var loaded = new GameComponent_LinkedWork(Current.Game);
            Scribe.loader.InitLoading(path);
            foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
            {
                Scribe.loader.crossRefs.loadedObjectDirectory.RegisterLoaded(pawn);
            }

            loaded.ExposeData();
            Scribe.loader.crossRefs.RegisterForCrossRefResolve(loaded);
            Scribe.loader.initer.RegisterForPostLoadInit(loaded);
            Scribe.loader.FinalizeLoading();
            context.Check($"loading links it again: [{string.Join(" ", loaded.Members.Keys.Select(work => work.defName))}]", loaded.Members.Keys.SequenceEqual([type]));
            var got = loaded.Members.TryGetValue(type, out var set) ? set : [];
            context.Check($"with the same {members} colonists ({got.Count}), so one who had just joined is still new", got.Count == members && !got.Contains(pawns[2]));
        }
        finally
        {
            Scribe.ForceStop();
            File.Delete(path);
        }

        return Task.CompletedTask;
    });

    private static Task LinkedWorkOff(
        ScenarioContext context
    ) => WithLinkedWork(context, (pawns, type) =>
    {
        foreach (var pawn in pawns)
        {
            pawn.workSettings.SetPriority(type, 3);
        }

        LinkedWork.Toggle(type);
        return WithSetting("LinkedWorkTypes", "false", () =>
        {
            EditInTab(pawns[0], type, () => pawns[0].workSettings.SetPriority(type, 1));
            context.Check($"with the setting off, an edit doesn't spread: {Levels(pawns, type)}", Levels(pawns, type) == "1 3 3");
            context.Check("the link is kept for when it's on again", GameComponent_LinkedWork.Instance.Members.ContainsKey(type));
            return Task.CompletedTask;
        });
    });

    // Draws a work column's header or cell once more inside the open tab, with a made-up mouse event over it
    private sealed class WorkTabProbe : Window
    {
        private readonly Action draw;
        public bool Done;

        public WorkTabProbe(Action draw)
        {
            this.draw = draw;
            absorbInputAroundWindow = false;
            layer = WindowLayer.Super;
        }

        public override UnityEngine.Vector2 InitialSize => new(300f, 200f);

        public override void DoWindowContents(Rect inRect)
        {
            if (Done || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Done = true;
            var real = Event.current;
            var hot = UnityEngine.GUIUtility.hotControl;
            UnityEngine.GUIUtility.hotControl = 0x0D0;
            try
            {
                draw();
            }
            finally
            {
                Event.current = real;
                UnityEngine.GUIUtility.hotControl = hot;
            }
        }
    }

    private static async Task DrawInProbe(
        ScenarioContext context,
        string what,
        Action draw
    )
    {
        var window = new WorkTabProbe(draw);
        Find.WindowStack.Add(window);
        try
        {
            for (var frames = 0; frames < 120 && !window.Done; frames++)
            {
                await Task.Delay(16);
            }
        }
        finally
        {
            window.Close(false);
        }

        context.Check($"the probe window drew ({what})", window.Done);
    }

    private static Task LinkedWorkTabClicks(
        ScenarioContext context
    ) => WithLinkedWork(context, async (pawns, type) =>
    {
        foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.ToList())
        {
            pawn.workSettings.SetPriority(type, 3);
        }

        Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Work"), playSound: false);
        try
        {
            await Task.Delay(500);
            var table = ((MainTabWindow_PawnTable)Find.MainTabsRoot.OpenTab.TabWindow).table;
            var worker = table.columns.First(def => def.workType == type && def.Worker is PawnColumnWorker_WorkPriority).Worker;
            var header = new Rect(20f, 10f, 40f, 50f);
            var cell = new Rect(20f, 80f, 40f, 30f);
            Event Click(Rect at, bool alt) => new()
            {
                type = EventType.MouseDown,
                rawType = EventType.MouseDown,
                button = 0,
                mousePosition = at.center,
                alt = alt
            };

            await DrawInProbe(context, "alt-click on the header", () =>
            {
                Event.current = Click(worker.GetInteractableHeaderRect(header, table), alt: true);
                worker.DoHeader(header, table);
            });
            context.Check("an alt-click on the header links the work type", LinkedWork.IsLinked(type));
            context.Check($"and doesn't sort by it: {table.SortingBy?.defName}", table.SortingBy != worker.def);

            await DrawInProbe(context, "click on a cell", () =>
            {
                Event.current = Click(cell, alt: false);
                worker.DoCell(cell, pawns[0], table);
            });
            context.Check($"a click on one colonist's cell changes everyone: {Levels(pawns, type)}", Levels(pawns, type) == "2 2 2");

            // One type linked and mixed, one linked and level, for the screenshot
            var mixed = table.columns.Where(def => def.workType != null && def.workType != type && def.Worker is PawnColumnWorker_WorkPriority)
                .Select(def => def.workType).First(work => pawns.All(pawn => !pawn.WorkTypeIsDisabled(work)));
            pawns[0].workSettings.SetPriority(mixed, 1);
            pawns[1].workSettings.SetPriority(mixed, 2);
            LinkedWork.Toggle(mixed);
            await Task.Delay(600);
            ScreenshotTaker.TakeNonSteamShot("linked_work_tab");
            await Task.Delay(500);

            await DrawInProbe(context, "alt-click on the header again", () =>
            {
                Event.current = Click(worker.GetInteractableHeaderRect(header, table), alt: true);
                worker.DoHeader(header, table);
            });
            context.Check("another alt-click unlinks it", !LinkedWork.IsLinked(type));
        }
        finally
        {
            Find.MainTabsRoot.EscapeCurrentTab(false);
        }
    });
}
