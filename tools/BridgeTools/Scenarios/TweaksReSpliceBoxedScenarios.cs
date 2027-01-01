using System;
using System.Threading.Tasks;
using ReSpliceCore;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// BoxedBuildings: ReSplice's machines tick while minified, which only Tweaks lets them be. One made in its box stands for one
// loaded in it: neither has been spawned, which is when ReSplice finds its power comp.
public static partial class TweaksScenarios
{
    private static async Task ReSpliceBoxedScenario(ScenarioContext context)
    {
        string Tick(Thing boxed)
        {
            try
            {
                for (var i = 0; i < 10; i++)
                    boxed.DoTick();
                return "fine";
            }
            catch (Exception e)
            {
                return e.GetType().Name;
            }
        }

        foreach (var name in new[] { "RS_GeneCentrifuge", "RS_XenoGermDuplicator" })
        {
            var boxed = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(name)).MakeMinified();
            var result = Tick(boxed);
            context.Check($"{name} ticks in its box: {result}", result == "fine");
            boxed.Destroy();
        }

        var duplicator = TestDuplicator(context, 0, 0);
        var machine = (Building_XenogermDuplicator)duplicator;
        machine.xenogermToDuplicate = TestXenogerm(context, -4, 0, archites: 0);
        Insert(duplicator);
        await context.Step(60);
        var done = machine.ticksDone;
        context.Check($"it works while it stands ({done})", done > 0);
        var box = machine.MakeMinified();
        var boxedResult = Tick(box);
        context.Check($"boxed while working, it stops: {boxedResult}, {done} to {machine.ticksDone}", boxedResult == "fine" && machine.ticksDone == done);
        box.Destroy();
    }
}
