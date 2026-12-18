using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// BiosculpterStripApparel: a pawn going into a biosculpter pod leaves their unlocked apparel next to it. A colonist in pants
// and a locked shirt is put into a powered pod, filled with nutrition, through CompBiosculpterPod.TryAcceptPawn, which every
// way in (ordered, auto age reversal, carried) ends in. A cycle with no extra ingredients, so the ingredient check passes.
public static partial class TweaksScenarios
{
    private const string IdeologyId = "Ludeon.RimWorld.Ideology";

    private const string BiosculpterKey = "BiosculpterStripApparel";

    // On, the pants are dropped unforbidden and the locked shirt stays on, and an unpowered pod that refuses the pawn
    // leaves them dressed; off, the pawn goes in fully dressed
    private static Task BiosculpterStripApparelScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(BiosculpterKey, on ? "true" : "false", () =>
        {
            var podDef = DefDatabase<ThingDef>.GetNamedSilentFail("BiosculpterPod");
            var pantsDef = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_Pants");
            var shirtDef = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_BasicShirt");
            if (podDef == null || pantsDef == null || shirtDef == null)
            {
                context.Fail($"BiosculpterPod ({podDef != null}), Apparel_Pants ({pantsDef != null}) or Apparel_BasicShirt ({shirtDef != null}) is missing");
                return Task.CompletedTask;
            }

            var pod = context.Build(podDef, 0, 0);
            var comp = pod.TryGetComp<CompBiosculpterPod>();
            AccessTools.Field(typeof(CompBiosculpterPod), "liquifiedNutrition").SetValue(comp, 100f);

            var pawn = context.Colonist(0, -5);
            pawn.drafter.Drafted = false;
            var pants = (Apparel)ThingMaker.MakeThing(pantsDef, GenStuff.DefaultStuffFor(pantsDef));
            var shirt = (Apparel)ThingMaker.MakeThing(shirtDef, GenStuff.DefaultStuffFor(shirtDef));
            pawn.apparel.Wear(pants);
            pawn.apparel.Wear(shirt, dropReplacedApparel: false, locked: true);

            var cycle = comp.AvailableCycles.FirstOrDefault(c => comp.PawnCarryingExtraCycleIngredients(pawn, c, remove: false));
            try
            {
                context.Check($"the pawn wears pants and a locked shirt ({pawn.apparel.WornApparel.Count}, {pawn.apparel.IsLocked(shirt)})",
                    pawn.apparel.Contains(pants) && pawn.apparel.Contains(shirt) && pawn.apparel.IsLocked(shirt));
                context.Check("a cycle needs no extra ingredients", cycle != null);
                if (cycle == null)
                    return Task.CompletedTask;

                // Refused: an unpowered pod keeps the pawn out, and their clothes on
                Stage.Power(pod, false);
                context.Check("an unpowered pod refuses the pawn", !comp.TryAcceptPawn(pawn, cycle));
                context.Check($"refused, the pawn keeps both ({pawn.apparel.WornApparel.Count} worn)",
                    pawn.apparel.Contains(pants) && pawn.apparel.Contains(shirt));

                Stage.Power(pod, true);
                context.Check($"a powered, filled pod is selecting a cycle ({comp.State})", comp.State == BiosculpterPodState.SelectingCycle);
                context.Check("the pod takes the pawn", comp.TryAcceptPawn(pawn, cycle) && comp.Occupant == pawn);
                context.Check($"the locked shirt stays on ({pawn.apparel.Contains(shirt)})", pawn.apparel.Contains(shirt));
                if (on)
                {
                    context.Check($"the pants are off ({pawn.apparel.Contains(pants)})", !pawn.apparel.Contains(pants));
                    context.Check($"the pants lie on the map next to the pod ({pants.Spawned}, {(pants.Spawned ? pants.Position.DistanceTo(pod.Position) : -1f):F1})",
                        pants.Spawned && pants.Map == pod.Map && pants.Position.DistanceTo(pod.Position) < 6f);
                    context.Check($"the pants aren't forbidden ({pants.IsForbidden(Faction.OfPlayer)})", !pants.IsForbidden(Faction.OfPlayer));
                }
                else
                {
                    context.Check($"with the setting off, the pants stay on ({pawn.apparel.Contains(pants)})", pawn.apparel.Contains(pants));
                }
            }
            finally
            {
                if (comp.Occupant != null)
                    comp.EjectContents(interrupted: true, playSounds: false, pod.Map);
            }

            return Task.CompletedTask;
        });

    private const string NudityMattersMoreId = "dord.nuditymattersmore";

    // Nudity Matters More's "bioNudity" refuses the enter job for a dressed pawn. With the setting on, the job is taken (the
    // pawn undresses at the pod); off, NMM refuses it as before. NMM's flag is turned on for the test and put back after.
    private static Task BiosculpterNudityMattersMoreScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(BiosculpterKey, on ? "true" : "false", () =>
        {
            var settings = AccessTools.Field(AccessTools.TypeByName("NudityMattersMore.NudityMattersMore"), "settings")?.GetValue(null);
            var flag = AccessTools.Field(AccessTools.TypeByName("NudityMattersMore.NMMSettings"), "bioNudity");
            var podDef = DefDatabase<ThingDef>.GetNamedSilentFail("BiosculpterPod");
            var pantsDef = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_Pants");
            if (settings == null || flag == null || podDef == null || pantsDef == null)
            {
                context.Fail($"NMM's settings ({settings != null}), bioNudity ({flag != null}), BiosculpterPod ({podDef != null}) or Apparel_Pants ({pantsDef != null}) is missing");
                return Task.CompletedTask;
            }

            var was = (bool)flag.GetValue(settings);
            var pod = context.Build(podDef, 0, 0, powered: true);
            var comp = pod.TryGetComp<CompBiosculpterPod>();
            AccessTools.Field(typeof(CompBiosculpterPod), "liquifiedNutrition").SetValue(comp, 100f);
            var pawn = context.Colonist(0, -5);
            pawn.drafter.Drafted = false;
            pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(pantsDef, GenStuff.DefaultStuffFor(pantsDef)));
            var cycle = comp.AvailableCycles.FirstOrDefault(c => comp.PawnCarryingExtraCycleIngredients(pawn, c, remove: false));

            try
            {
                flag.SetValue(settings, true);
                context.Check("a cycle needs no extra ingredients", cycle != null);
                if (cycle == null)
                    return Task.CompletedTask;

                var job = JobMaker.MakeJob(JobDefOf.EnterBiosculpterPod, pod);
                job.biosculpterCycleKey = cycle.Props.key;
                var taken = job.MakeDriver(pawn).TryMakePreToilReservations(false);
                pawn.Map.reservationManager.ReleaseAllClaimedBy(pawn);

                context.Check(on
                    ? $"with NMM's bioNudity on, a dressed pawn can still take the enter job ({taken})"
                    : $"with the setting off, NMM refuses the dressed pawn ({taken})", taken == on);
                context.Check($"NMM's bioNudity is back on afterwards ({flag.GetValue(settings)})", (bool)flag.GetValue(settings));
            }
            finally
            {
                flag.SetValue(settings, was);
            }

            return Task.CompletedTask;
        });
}
