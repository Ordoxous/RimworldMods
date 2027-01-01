using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Grammar;

namespace Ordo.BridgeTools.Scenarios;

// SpeakUpOffMap: the text of a social log entry that gets a reply, for two colonists on the map and then in a caravan, as the
// Social tab makes it. SpeakUp's "same region restriction" is on by default, and is what throws.
public static partial class TweaksScenarios
{
    private static Task SpeakUpOffMapScenario(ScenarioContext context, bool on)
    {
        var scheduled = (IList)AccessTools.Field("SpeakUp.DialogManager:Scheduled").GetValue(null);
        var talks = (IList)AccessTools.Field("SpeakUp.DialogManager:CurrentTalks").GetValue(null);
        var scheduledCount = AccessTools.Field("SpeakUp.DialogManager:ScheduledCount");
        context.Check("the same region restriction is on", (bool)AccessTools.Field("SpeakUp.SpeakUpSettings:sameRegionRestriction").GetValue(null));
        var speaker = context.Colonist(0, 0);
        var listener = context.Colonist(1, 0);
        var chat = new InteractionDef
        {
            defName = "OrdoTestChat",
            label = "test chat",
            logRulesInitiator = new RulePack { rulesStrings = new List<string> { "r_logentry(tag=continue)->Ordo test line." } }
        };
        Caravan caravan = null;

        void Clear()
        {
            scheduled.Clear();
            talks.Clear();
            scheduledCount.SetValue(null, 0);
        }

        // As the tab does for an entry it hasn't shown before
        string Line()
        {
            try
            {
                return new PlayLogEntry_Interaction(chat, speaker, listener, null).ToGameStringFromPOV(speaker);
            }
            catch (Exception e)
            {
                return e.GetType().Name;
            }
        }

        return WithSetting("SpeakUpOffMap", on ? "true" : "false", () =>
        {
            try
            {
                Clear();
                var line = Line();
                context.Check($"on the map the line is there and gets a reply: {line}, {scheduled.Count}", line == "Ordo test line." && scheduled.Count == 1);

                Clear();
                speaker.DeSpawn();
                listener.DeSpawn();
                caravan = CaravanMaker.MakeCaravan(new[] { speaker, listener }, Faction.OfPlayer, context.Map.Tile, addToWorldPawnsIfNotAlready: true);
                line = Line();
                context.Check($"in a caravan {(on ? "the line is there without one" : "it throws")}: {line}, {scheduled.Count}",
                    line == (on ? "Ordo test line." : nameof(NullReferenceException)) && scheduled.Count == 0);
            }
            finally
            {
                Clear();
                AccessTools.Field("SpeakUp.DialogManager:Initiator").SetValue(null, null);
                AccessTools.Field("SpeakUp.DialogManager:Recipient").SetValue(null, null);
                if (caravan is { Destroyed: false })
                {
                    caravan.RemovePawn(speaker);
                    caravan.RemovePawn(listener);
                    caravan.Destroy();
                }
            }

            return Task.CompletedTask;
        });
    }
}
