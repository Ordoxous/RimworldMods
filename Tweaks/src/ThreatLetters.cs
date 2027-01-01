using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// The game pauses for a threat when its letter arrives (<c>LetterStack.ReceiveLetter</c>, by the letter def's
/// <c>pauseMode</c>). Attackers that some mods spawn outside the raid incident come with a line of text at the top of the
/// screen or nothing at all, so the game runs on. They get a red letter here, which pauses like a raid's, jumps to them
/// and stays in the history:
/// - Faction Territories' hostile territory incursions. Friendly forces arriving keep their message.
/// - Worksites Expanded's hellpods, launched from an orbital platform at the player's gravship.
/// - VFE Deserters' Imperial response (troops by shuttle, or a missile rain), which only had its countdown alert.
/// </summary>
[StaticConstructorOnStartup]
public static class ThreatLetters
{
    private const string IncursionName = "FactionTerritories.GameComponent_FactionTerritories:TrySpawnMapIncursion";
    private const string HellpodsName = "MiningOutpost.Orbital.LordJob_OrbitalHellpodRun:Announce";
    private const string ResponseName = "VFED.QuestPart_ImperialResponse:Complete";

    private static readonly bool Territories = ModsConfig.IsActive("jaeger972.factionterritories");
    private static readonly bool Worksites = ModsConfig.IsActive("godsfathermixtape.worksitesexpanded");
    private static readonly bool Deserters = ModsConfig.IsActive("OskarPotocki.VFE.Deserters");

    public static readonly bool Active = Territories || Worksites || Deserters;

    static ThreatLetters()
    {
        var harmony = new Harmony(typeof(ThreatLetters).Namespace);
        if (Territories)
        {
            harmony.TryPatch(AccessTools.Method(IncursionName, [typeof(Map), typeof(Faction), typeof(bool)]), IncursionName,
                "territory incursions don't pause the game",
                transpiler: new HarmonyMethod(typeof(ThreatLetters), nameof(Transpiler_Incursion)));
        }

        if (Worksites)
        {
            harmony.TryPatch(AccessTools.Method(HellpodsName, [typeof(Faction), typeof(int), typeof(IntVec3), typeof(Map)]), HellpodsName,
                "hellpods launched at a gravship don't pause the game",
                transpiler: new HarmonyMethod(typeof(ThreatLetters), nameof(Transpiler_Hellpods)));
        }

        if (Deserters)
        {
            harmony.TryPatch(AccessTools.Method(ResponseName, [typeof(SignalArgs)]), ResponseName,
                "an Imperial response's arrival doesn't pause the game",
                prefix: new HarmonyMethod(typeof(ThreatLetters), nameof(Prefix_Response)),
                postfix: new HarmonyMethod(typeof(ThreatLetters), nameof(Postfix_Response)));
        }
    }

    // TrySpawnMapIncursion(map, faction, hostileToPlayer) is static: its messages go through IncursionMessage, with the two
    public static IEnumerable<CodeInstruction> Transpiler_Incursion(IEnumerable<CodeInstruction> instructions) =>
        ReplaceMessages(instructions, IncursionName, [typeof(string), typeof(MessageTypeDef), typeof(bool)], nameof(IncursionMessage),
            OpCodes.Ldarg_0, OpCodes.Ldarg_1);

    // Announce(faction, count, cell, map) is static too
    public static IEnumerable<CodeInstruction> Transpiler_Hellpods(IEnumerable<CodeInstruction> instructions) =>
        ReplaceMessages(instructions, HellpodsName, [typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool)], nameof(HellpodMessage),
            OpCodes.Ldarg_0);

    // Calls to Messages.Message with these parameters call replacement instead, which also gets the arguments loaded by extra
    private static IEnumerable<CodeInstruction> ReplaceMessages(
        IEnumerable<CodeInstruction> instructions,
        string target,
        System.Type[] parameters,
        string replacement,
        params OpCode[] extra
    )
    {
        var message = AccessTools.Method(typeof(Messages), nameof(Messages.Message), parameters);
        var codes = new List<CodeInstruction>();
        var replaced = 0;
        foreach (var code in instructions)
        {
            if (message == null || !code.Calls(message))
            {
                codes.Add(code);
                continue;
            }

            // The first of the new instructions takes over the call's labels and blocks
            var load = new CodeInstruction(extra[0]).MoveLabelsFrom(code).MoveBlocksFrom(code);
            codes.Add(load);
            codes.AddRange(extra.Skip(1).Select(opcode => new CodeInstruction(opcode)));
            codes.Add(CodeInstruction.Call(typeof(ThreatLetters), replacement));
            replaced++;
        }

        if (replaced == 0)
            Log.Warning($"[Tweaks] {target} doesn't show its message as expected, so it doesn't pause the game.");

        return codes;
    }

    public static void IncursionMessage(string text, MessageTypeDef type, bool historical, Map map, Faction faction)
    {
        if (type != MessageTypeDefOf.ThreatBig || !TweaksSettings.ThreatLetters)
        {
            Messages.Message(text, type, historical);
            return;
        }

        // The attackers' lord was made just before the message
        var attackers = map.lordManager.lords.LastOrDefault(lord => lord.faction == faction)?.ownedPawns;
        Send("Ordo_Tweaks_IncursionLetter", faction?.Name, text, attackers is { Count: > 0 } ? new LookTargets(attackers) : new LookTargets(map.Parent), faction);
    }

    public static void HellpodMessage(string text, LookTargets targets, MessageTypeDef type, bool historical, Faction faction)
    {
        if (TweaksSettings.ThreatLetters)
            Send("Ordo_Tweaks_HellpodLetter", faction?.Name, text, targets, faction);
        else
            Messages.Message(text, targets, type, historical);
    }

    // Complete returns early when the quest, its map or the desertion is over, so look at what it brought: a lord for the
    // troops, or a game condition. -1 without a map
    public static void Prefix_Response(MapParent ___mapParent, out (int lords, int conditions) __state)
    {
        var map = ___mapParent?.Map;
        __state = map == null ? (-1, -1) : (map.lordManager.lords.Count, map.gameConditionManager.ActiveConditions.Count);
    }

    public static void Postfix_Response(MapParent ___mapParent, Def ___responseDef, Quest ___quest, (int lords, int conditions) __state)
    {
        var map = ___mapParent?.Map;
        if (map == null || __state.lords < 0 || !TweaksSettings.ThreatLetters)
            return;

        var lords = map.lordManager.lords;
        var troops = lords.Count > __state.lords ? lords[lords.Count - 1].ownedPawns : null;
        if (troops == null && map.gameConditionManager.ActiveConditions.Count <= __state.conditions)
            return;

        // The troops are still inside their shuttles, which the letter then jumps to
        Send("Ordo_Tweaks_ResponseLetter", ___responseDef.label, "Ordo_Tweaks_ResponseLetterText".Translate(___responseDef.label),
            troops is { Count: > 0 } ? new LookTargets(troops) : new LookTargets(___mapParent), Faction.OfEmpire, ___quest);
    }

    private static void Send(string labelKey, string name, string text, LookTargets targets, Faction faction, Quest quest = null) =>
        Find.LetterStack.ReceiveLetter(labelKey.Translate(name ?? ""), text, LetterDefOf.ThreatBig, targets, faction, quest);
}
