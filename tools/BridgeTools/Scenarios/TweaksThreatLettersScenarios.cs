using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// ThreatLetters: attackers that other mods spawn outside the raid incident arrive with a threat letter, which pauses the game
// when automatic pausing is set to major threats, in place of the mod's own message. With the setting off, the mod's own
// announcement and no pause. Each runs the mod's own method, by reflection, so BridgeTools still loads without the mods.
public static partial class TweaksScenarios
{
    // What one announcement did, with the game running at normal speed and set to pause for major threats
    private sealed record Announced(List<Letter> Threats, List<string> Messages, bool Paused);

    // Always the same one, so a run can be repeated
    private static Faction EnemyFaction() =>
        Find.FactionManager.AllFactionsVisible
            .Where(faction => faction.HostileTo(Faction.OfPlayer) && !faction.defeated && faction.def.humanlikeFaction
                && faction.def.pawnGroupMakers?.Any(maker => maker.kindDef == PawnGroupKindDefOf.Combat) == true)
            .MinBy(faction => faction.loadID);

    // The empty test map is only worth an incursion's least points (150), too few for some of a faction's raid groups, and
    // then Faction Territories sends nobody
    private static void Postfix_IncursionPoints(ref float __result) => __result = 1000f;

    private static Announced Announce(
        ScenarioContext context,
        Action act
    )
    {
        context.Keep(() => Prefs.AutomaticPauseMode);
        context.Keep(() => Find.TickManager.CurTimeSpeed);
        Prefs.AutomaticPauseMode = AutomaticPauseMode.MajorThreat;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
        // Not TickManager.Paused, which an open window in the test game keeps true: pausing sets the speed
        context.Check("the game is running before the attackers arrive", Find.TickManager.CurTimeSpeed == TimeSpeed.Normal);

        var letters = Find.LetterStack.LettersListForReading.ToList();
        // The game doesn't show a message again while the same one is still up
        Messages.Clear();
        act();
        var added = Find.LetterStack.LettersListForReading.Except(letters).ToList();
        var result = new Announced(
            added.Where(letter => letter.def == LetterDefOf.ThreatBig).ToList(),
            Messages.liveMessages.Select(message => message.text).ToList(),
            Find.TickManager.CurTimeSpeed == TimeSpeed.Paused
        );
        foreach (var letter in added)
        {
            Find.LetterStack.RemoveLetter(letter);
        }

        return result;
    }

    private static void CheckAnnounced(
        ScenarioContext context,
        Announced announced,
        bool on,
        string label,
        string message
    )
    {
        var letters = string.Join(" | ", announced.Threats.Select(letter => letter.Label.ToString()));
        var messages = string.Join(" | ", announced.Messages);
        var shown = message != null && announced.Messages.Any(text => text.Contains(message));
        if (on)
        {
            context.Check($"one threat letter, labelled \"{label}...\": [{letters}]",
                announced.Threats.Count == 1 && announced.Threats[0].Label.ToString().StartsWith(label, StringComparison.OrdinalIgnoreCase));
            context.Check("the game paused", announced.Paused);
            context.Check($"the mod's own message isn't shown as well: [{messages}]", !shown);
        }
        else
        {
            context.Check($"no threat letter with the setting off: [{letters}]", announced.Threats.Count == 0);
            context.Check("the game didn't pause with the setting off", !announced.Paused);
            context.Check($"the mod's own message is shown with the setting off: [{messages}]", shown || message == null);
        }
    }

    private static Task ThreatLetterIncursionScenario(
        ScenarioContext context,
        bool on
    ) => WithSetting("ThreatLetters", on ? "true" : "false", () =>
    {
        var spawn = AccessTools.Method("FactionTerritories.GameComponent_FactionTerritories:TrySpawnMapIncursion");
        var enemy = EnemyFaction();
        context.Check($"found TrySpawnMapIncursion and an enemy faction ({enemy?.Name ?? "none"})", spawn != null && enemy != null);
        if (spawn == null || enemy == null)
        {
            return Task.CompletedTask;
        }

        var harmony = new Harmony("Ordo.BridgeTools.ThreatLetters");
        harmony.Patch(AccessTools.Method("FactionTerritories.GameComponent_FactionTerritories:GetIncursionPoints"),
            postfix: new HarmonyMethod(typeof(TweaksScenarios), nameof(Postfix_IncursionPoints)));
        try
        {
            var before = context.Map.mapPawns.AllPawnsSpawned.ToHashSet();
            var spawned = false;
            var hostile = Announce(context, () => spawned = (bool)spawn.Invoke(null, [context.Map, enemy, true]));
            var attackers = context.Map.mapPawns.AllPawnsSpawned.Where(pawn => !before.Contains(pawn)).ToHashSet();
            context.Check($"the incursion came ({attackers.Count} attackers)", spawned && attackers.Count > 0);
            CheckAnnounced(context, hostile, on, "Territory incursion: " + enemy.Name, "territory incursion");
            if (on && hostile.Threats.Count == 1)
            {
                var targets = hostile.Threats[0].lookTargets.targets.Select(target => target.Thing).ToHashSet();
                context.Check($"the letter points at the attackers ({targets.Count} of {attackers.Count})", targets.SetEquals(attackers));
                context.Check("and names their faction", hostile.Threats[0].relatedFaction == enemy);
            }

            // Support for the player is no threat: its message stays, and nothing pauses
            var friendly = Announce(context, () => spawned = (bool)spawn.Invoke(null, [context.Map, enemy, false]));
            context.Check("the friendly forces came", spawned);
            CheckAnnounced(context, friendly, on: false, null, "arrived to support");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
        }

        return Task.CompletedTask;
    });

    private static Task ThreatLetterHellpodsScenario(
        ScenarioContext context,
        bool on
    ) => WithSetting("ThreatLetters", on ? "true" : "false", () =>
    {
        var announce = AccessTools.Method("MiningOutpost.Orbital.LordJob_OrbitalHellpodRun:Announce");
        var enemy = EnemyFaction();
        context.Check($"found Announce and an enemy faction ({enemy?.Name ?? "none"})", announce != null && enemy != null);
        if (announce == null || enemy == null)
        {
            return Task.CompletedTask;
        }

        var cell = context.Map.Center;
        foreach (var count in new[] { 1, 3 })
        {
            var launch = Announce(context, () => announce.Invoke(null, [enemy, count, cell, context.Map]));
            CheckAnnounced(context, launch, on, "Hellpod assault: " + enemy.Name, "at your gravship");
            if (on && launch.Threats.Count == 1)
            {
                context.Check("the letter points at where they land", launch.Threats[0].lookTargets.PrimaryTarget.Cell == cell);
            }
        }

        return Task.CompletedTask;
    });

    // The quest part as an accepted deserter quest has it, completed as its countdown does, for each kind of response: one
    // with troops and the missile rain. Then once after the desertion ended, when nothing comes
    private static Task ThreatLetterResponseScenario(
        ScenarioContext context,
        bool on
    ) => WithSetting("ThreatLetters", on ? "true" : "false", () =>
    {
        var partType = AccessTools.TypeByName("VFED.QuestPart_ImperialResponse");
        var defType = AccessTools.TypeByName("VFED.ImperialResponseDef");
        var component = AccessTools.TypeByName("VFED.WorldComponent_Deserters");
        var complete = partType == null ? null : AccessTools.Method(partType, "Complete", [typeof(SignalArgs)]);
        var instance = component == null ? null : AccessTools.Field(component, "Instance").GetValue(null);
        context.Check("found the quest part, its defs, the deserters' world component and the Empire",
            complete != null && defType != null && instance != null && Faction.OfEmpire != null);
        if (complete == null || defType == null || instance == null || Faction.OfEmpire == null)
        {
            return Task.CompletedTask;
        }

        var deserters = Traverse.Create(instance);
        var fields = new[] { "Active", "Visibility", "VisibilityLevel" };
        var saved = fields.ToDictionary(name => name, name => deserters.Field(name).GetValue());
        var map = context.Map;
        var conditions = map.gameConditionManager.ActiveConditions.ToList();
        var things = map.listerThings.AllThings.ToHashSet();

        Announced Respond(string response)
        {
            var quest = Quest.MakeRaw();
            quest.SetInitiallyAccepted();
            var part = (QuestPartActivable)Activator.CreateInstance(partType);
            quest.AddPart(part);
            part.state = QuestPartState.Enabled;
            Traverse.Create(part).Field("mapParent").SetValue(map.Parent);
            Traverse.Create(part).Field("responseDef").SetValue(GenDefDatabase.GetDef(defType, response));
            return Announce(context, () => complete.Invoke(part, [default(SignalArgs)]));
        }

        try
        {
            deserters.Field("Active").SetValue(true);
            deserters.Field("Visibility").SetValue(0);
            var levels = GenDefDatabase.GetAllDefsInDatabaseForDef(AccessTools.TypeByName("VFED.VisibilityLevelDef"));
            deserters.Field("VisibilityLevel").SetValue(levels.MinBy(level => Traverse.Create(level).Field("visibilityRange").GetValue<IntRange>().max));

            foreach (var response in new[] { "VFED_Patrol", "VFED_MissileRain" })
            {
                var announced = Respond(response);
                CheckAnnounced(context, announced, on, "Imperial response: " + GenDefDatabase.GetDef(defType, response).label, null);
                if (on && response == "VFED_Patrol" && announced.Threats.Count == 1)
                {
                    var troops = announced.Threats[0].lookTargets.targets.Select(target => target.Thing).OfType<Pawn>().ToList();
                    context.Check($"the letter points at the troops ({troops.Count})", troops.Count > 0 && troops.All(pawn => pawn.Faction == Faction.OfEmpire));
                    context.Check("inside shuttles on the map, which the camera can jump to",
                        troops.All(pawn => pawn.SpawnedParentOrMe is { } holder && holder.Map == map));
                }
            }

            deserters.Field("Active").SetValue(false);
            var none = Respond("VFED_Patrol");
            context.Check("nothing comes once the desertion is over, so no letter and no pause", none.Threats.Count == 0 && !none.Paused);
        }
        finally
        {
            foreach (var name in fields)
            {
                deserters.Field(name).SetValue(saved[name]);
            }

            foreach (var condition in map.gameConditionManager.ActiveConditions.Except(conditions).ToList())
            {
                map.gameConditionManager.ActiveConditions.Remove(condition);
            }

            // The shuttles, with the troops in them
            foreach (var thing in map.listerThings.AllThings.Where(thing => !things.Contains(thing)).ToList())
            {
                if (!thing.Destroyed)
                {
                    thing.Destroy();
                }
            }
        }

        return Task.CompletedTask;
    });
}
