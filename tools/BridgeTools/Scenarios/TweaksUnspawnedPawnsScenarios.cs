using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// CacheUnspawnedPawns: MapPawns.AllPawnsUnspawned answers from Tweaks' cache, and the answer matches the original's search
// at once after each change: a colonist put in a cryptosleep casket is in it, killed there it's left out, ejected it's left
// out (spawned), all without a tick passing. Repeated asks are cheaper than with the cache cleared each time. With the
// setting off the answers still match.
public static partial class TweaksScenarios
{
    private static Task UnspawnedPawnsCacheScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting("CacheUnspawnedPawns", on ? "true" : "false", () =>
        {
            var getter = AccessTools.PropertyGetter(typeof(MapPawns), nameof(MapPawns.AllPawnsUnspawned));
            context.Check("Tweaks has a prefix on MapPawns.AllPawnsUnspawned",
                Harmony.GetPatchInfo(getter)?.Prefixes.Any(patch => patch.owner == ModId) == true);
            var clear = AccessTools.Method(AccessTools.TypeByName("Ordo.Tweaks.UnspawnedPawnsCache"), "Clear");
            context.Check("found UnspawnedPawnsCache.Clear", clear != null);

            var map = context.Map;
            void Matches(string when)
            {
                var expected = new List<Pawn>();
                ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForGroup(ThingRequestGroup.Pawn), expected, true, null, false);
                expected.RemoveAll(pawn => pawn.Dead);
                // Asked twice, so the second answer can come from the cache
                map.mapPawns.AllPawnsUnspawned.ToList();
                var actual = map.mapPawns.AllPawnsUnspawned.ToList();
                context.Check($"{when}: AllPawnsUnspawned has the same {expected.Count} pawns as the search ({actual.Count})",
                    actual.Count == expected.Count && !expected.Except(actual).Any());
            }

            var casket = (Building_CryptosleepCasket)context.Build(ThingDef.Named("CryptosleepCasket"), 0, 0);
            var colonist = context.Colonist(3, 0);
            Matches("before");
            context.Check("the colonist isn't in the unspawned list while spawned", !map.mapPawns.AllPawnsUnspawned.Contains(colonist));

            colonist.DeSpawn();
            context.Check("the colonist goes into the casket", casket.TryAcceptThing(colonist));
            Matches("in the casket");
            context.Check("the colonist in the casket is in the unspawned list", map.mapPawns.AllPawnsUnspawned.Contains(colonist));
            context.Check("and in AllPawns", map.mapPawns.AllPawns.Contains(colonist));

            if (on)
            {
                const int asks = 200;
                var watch = Stopwatch.StartNew();
                for (var i = 0; i < asks; i++)
                {
                    _ = map.mapPawns.AllPawnsUnspawned;
                }

                var cached = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                for (var i = 0; i < asks; i++)
                {
                    clear?.Invoke(null, null);
                    _ = map.mapPawns.AllPawnsUnspawned;
                }

                var searched = watch.Elapsed.TotalMilliseconds;
                Log.Message($"[BridgeTools] AllPawnsUnspawned x{asks}: cached {cached:F2} ms, searched {searched:F2} ms");
                context.Check($"cached asks are cheaper than searches ({cached:F2} ms against {searched:F2} ms for {asks})", cached < searched);
            }

            colonist.Kill(null);
            Matches("killed in the casket");
            context.Check("the dead colonist isn't in the unspawned list", !map.mapPawns.AllPawnsUnspawned.Contains(colonist));

            casket.EjectContents();
            Matches("corpse ejected");
            var second = context.Colonist(4, 0);
            second.DeSpawn();
            context.Check("another colonist goes into the casket", casket.TryAcceptThing(second));
            Matches("second in the casket");
            casket.EjectContents();
            Matches("ejected");
            context.Check("the ejected colonist isn't in the unspawned list", !map.mapPawns.AllPawnsUnspawned.Contains(second));
            return Task.CompletedTask;
        });
}
