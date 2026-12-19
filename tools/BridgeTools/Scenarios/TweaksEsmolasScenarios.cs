using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// EsmolasTickingContainers: with Performance Esmolas' static container optimization on, an outfit stand or bookcase whose def
// ticks is still registered to tick, and one whose def doesn't stays out, as the optimization means. Core's bookcase stands
// in for Outfit Stands Plus' mending outfit stand: its def is made to tick rarely while one is spawned, and a comp counts the
// rare ticks its ThingWithComps passes on. A holder goes in the normal tick list, and Thing.DoTick gives it TickRare on its
// hash tick, once every 250. The mod's types are reached by reflection, so BridgeTools still loads without it.
public static partial class TweaksScenarios
{
    private const string EsmolasId = "Arkymn.PerformanceEsmolas";

    private const string EsmolasKey = "EsmolasTickingContainers";

    private sealed class CompCountRareTicks : ThingComp
    {
        public int Rare;

        public override void CompTickRare() => Rare++;
    }

    private static Task EsmolasTickingContainersScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(EsmolasKey, on ? "true" : "false", async () =>
        {
            var settings = AccessTools.Field(AccessTools.TypeByName("PerformanceEsmolas.PerformanceEsmolasMod"), "settings")?.GetValue(null);
            var optimizing = settings == null ? null : Traverse.Create(settings).Field("enableStaticContainerOptimization").GetValue<bool>() as bool?;
            context.Check($"Performance Esmolas' static container optimization is on ({optimizing?.ToString() ?? "not found"})", optimizing == true);

            var register = AccessTools.Method(typeof(TickManager), nameof(TickManager.RegisterAllTickabilityFor));
            var patched = Harmony.GetPatchInfo(register)?.Postfixes.Any(patch => patch.owner == ModId) == true;
            context.Check("Tweaks has a postfix on TickManager.RegisterAllTickabilityFor", patched);

            var def = ThingDef.Named("Bookcase");
            context.Check($"Core's bookcase doesn't tick of itself ({def.tickerType})", def.tickerType == TickerType.Never);

            // A bookcase that doesn't tick stays out of the tick lists, setting on or off
            var still = context.Build(def, 0, 0);
            await context.Step(1);
            context.Check("a bookcase that doesn't tick isn't registered to tick", !InNormalTickList(still));

            var was = def.tickerType;
            def.tickerType = TickerType.Rare;
            Building bookcase = null;
            try
            {
                bookcase = context.Build(def, 2, 0);
                var counter = new CompCountRareTicks { parent = bookcase };
                var compsField = AccessTools.Field(typeof(ThingWithComps), "comps");
                var comps = (List<ThingComp>)compsField.GetValue(bookcase) ?? new List<ThingComp>();
                compsField.SetValue(bookcase, comps);
                comps.Add(counter);

                const int cycles = 10;
                await context.Step(GenTicks.TickRareInterval * cycles);
                context.Check(on
                        ? $"a bookcase that ticks rarely is registered and ticked {counter.Rare} times in {cycles} rare cycles"
                        : $"with the setting off, a bookcase that ticks rarely isn't registered and never ticks ({counter.Rare})",
                    on ? InNormalTickList(bookcase) && counter.Rare >= cycles - 1 && counter.Rare <= cycles + 1 : !InNormalTickList(bookcase) && counter.Rare == 0);

                // Despawned while its def still ticks, it's taken off the tick list
                bookcase.Destroy();
                await context.Step(1);
                context.Check("a destroyed bookcase is taken off the tick list", !InNormalTickList(bookcase));
            }
            finally
            {
                if (bookcase is { Destroyed: false })
                {
                    bookcase.Destroy();
                }

                def.tickerType = was;
            }
        });

    // In the normal tick list, or waiting to join it
    private static bool InNormalTickList(
        Verse.Thing thing
    )
    {
        var list = AccessTools.Field(typeof(TickManager), "tickListNormal").GetValue(Find.TickManager);
        var buckets = (List<List<Verse.Thing>>)AccessTools.Field(typeof(TickList), "thingLists").GetValue(list);
        var waiting = (List<Verse.Thing>)AccessTools.Field(typeof(TickList), "thingsToRegister").GetValue(list);
        return buckets.Any(bucket => bucket.Contains(thing)) || waiting.Contains(thing);
    }
}
