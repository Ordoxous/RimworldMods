using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// RealFactionGuestNymphs: pawns generated as RJW's nymph events make them (its Nymph kind, no faction) stay nymphs with
// Real Faction Guest loaded. With the setting off, Real Faction Guest swaps most of them for a modded faction's pawn kind,
// which is how the bug showed, and the same with the "Mod compatibility" category toggle off (its own setting left on).
// The pawns are generated, never spawned, and discarded.
public static partial class TweaksScenarios
{
    private const string RealFactionGuestNymphMods = "Mlie.RealFactionGuest,rim.job.world";

    // Real Faction Guest keeps a request with a chance of 3 / (modded humanlike factions + 3). With the author's mod list
    // 6 of 11 nymphs were swapped, so with the setting off 20 pawns all staying nymphs is next to impossible.
    private const int NymphCount = 20;

    private static Task RealFactionGuestNymphs(
        ScenarioContext context,
        bool on,
        string key = "RealFactionGuestKeepsNymphs"
    ) =>
        WithSetting(key, on ? "true" : "false", () =>
        {
            var kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Nymph");
            var trait = DefDatabase<TraitDef>.GetNamedSilentFail("Nymphomaniac");
            if (kind == null || trait == null)
            {
                context.Fail($"RJW's Nymph pawn kind ({kind != null}) or Nymphomaniac trait ({trait != null}) is missing");
                return Task.CompletedTask;
            }

            var ordinary = DefDatabase<PawnKindDef>.GetNamed("Drifter");
            var pawns = new List<Pawn>();
            try
            {
                for (var i = 0; i < NymphCount; i++)
                {
                    // Real Faction Guest has to be swapping at all, or nymphs staying nymphs says nothing. It only does with a modded
                    // faction to swap to
                    pawns.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(ordinary, faction: null, tile: context.Map.Tile, forceGenerateNewPawn: true)));
                }

                var swapped = pawns.Count(p => p.kindDef != ordinary);
                context.Check($"Real Faction Guest swaps some ordinary pawns ({swapped} of {NymphCount})", swapped > 0);
                var made = pawns.Count;
                for (var i = 0; i < NymphCount; i++)
                {
                    // As RJW's NymphService.GenerateNymph
                    pawns.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                        kind: kind,
                        faction: null,
                        tile: context.Map.Tile,
                        forceGenerateNewPawn: true,
                        canGeneratePawnRelations: true,
                        colonistRelationChanceFactor: 0f,
                        inhabitant: true,
                        relationWithExtraPawnChanceFactor: 0f
                    )));
                }

                var nymphs = pawns.Count(p => p.kindDef == kind && p.story?.traits?.HasTrait(trait) == true);
                var others = string.Join(", ", pawns.Skip(made).Where(p => p.kindDef != kind).Select(p => p.kindDef.defName).Distinct());
                if (on)
                    context.Check($"all {NymphCount} generated pawns are nymphs ({nymphs}; other kinds: {others})", nymphs == NymphCount);
                else
                    context.Check($"with the setting off, Real Faction Guest swaps some ({NymphCount - nymphs} of {NymphCount}, to {others})", nymphs < NymphCount);
            }
            finally
            {
                foreach (var pawn in pawns)
                {
                    if (Find.WorldPawns.Contains(pawn))
                        Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
                    else if (!pawn.Discarded)
                        pawn.Discard(silentlyRemoveReferences: true);
                }
            }

            return Task.CompletedTask;
        });
}
