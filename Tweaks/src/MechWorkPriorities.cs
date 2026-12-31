using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Colony mechs keep their work priorities through death and resurrection. Vanilla drops a pawn's work settings when it
/// dies (<see cref="PawnComponentsUtility.RemoveComponentsOnKilled"/> nulls <c>workSettings</c>), and
/// <see cref="ResurrectionUtility.TryResurrect"/> gives a player pawn fresh ones (<c>EnableAndInitialize</c>: every
/// enabled work type at the default priority). Both ways back go through it: the mech gestator's resurrection bill and the
/// mechanitor's resurrect ability.
///
/// A prefix on the removal copies the mech's priorities, and a postfix on the resurrection puts them back over the
/// defaults. Work Tab doesn't hold mech priorities (it only steps in for humanlike pawns), so the vanilla table is all
/// there is. The copies are saved, so a mech that stays dead across a save keeps them; one whose pawn is discarded is
/// dropped at the next save.
/// </summary>
[StaticConstructorOnStartup]
public static class MechWorkPriorities
{
    static MechWorkPriorities()
    {
        var harmony = new Harmony(typeof(MechWorkPriorities).Namespace);
        const string lost = "resurrected mechs lose their work priorities";
        harmony.TryPatch(
            AccessTools.Method(typeof(PawnComponentsUtility), nameof(PawnComponentsUtility.RemoveComponentsOnKilled)),
            "PawnComponentsUtility.RemoveComponentsOnKilled", lost,
            prefix: new HarmonyMethod(Prefix_RemoveComponentsOnKilled)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect)),
            "ResurrectionUtility.TryResurrect", lost,
            postfix: new HarmonyMethod(Postfix_TryResurrect)
        );
    }

    public static void Prefix_RemoveComponentsOnKilled(Pawn pawn)
    {
        if (!TweaksSettings.MechsKeepWorkPriorities || !pawn.RaceProps.IsMechanoid || pawn.Faction != Faction.OfPlayer)
            return;
        if (pawn.workSettings is not { Initialized: true } work)
            return;

        var saved = new Dictionary<WorkTypeDef, int>();
        foreach (var type in DefDatabase<WorkTypeDef>.AllDefsListForReading)
        {
            if (!pawn.WorkTypeIsDisabled(type))
                saved[type] = work.GetPriority(type);
        }
        GameComponent_MechWorkPriorities.Instance?.Set(pawn, saved);
    }

    public static void Postfix_TryResurrect(Pawn pawn, bool __result)
    {
        if (!__result || GameComponent_MechWorkPriorities.Instance?.Take(pawn) is not { } saved)
            return;
        // Not the player's any more (or the setting is off): the copy is dropped all the same
        if (!TweaksSettings.MechsKeepWorkPriorities || pawn.workSettings is not { Initialized: true } work)
            return;

        foreach (var (type, priority) in saved)
        {
            // A work type disabled since (the mech's def changed, a mod was removed) is left at vanilla's 0
            if (type != null && !pawn.WorkTypeIsDisabled(type))
                work.SetPriority(type, priority);
        }
    }
}

/// <summary>The work priorities of colony mechs that died, until they're resurrected.</summary>
public class GameComponent_MechWorkPriorities : GameComponent
{
    private Dictionary<Pawn, SavedWorkPriorities> _saved = new();
    private List<Pawn> _keys;
    private List<SavedWorkPriorities> _values;

    public GameComponent_MechWorkPriorities(Game game)
    {
    }

    public static GameComponent_MechWorkPriorities Instance => Current.Game?.GetComponent<GameComponent_MechWorkPriorities>();

    public void Set(Pawn mech, Dictionary<WorkTypeDef, int> priorities) =>
        _saved[mech] = new SavedWorkPriorities { priorities = priorities };

    public Dictionary<WorkTypeDef, int> Take(Pawn mech) =>
        _saved.Remove(mech, out var saved) ? saved.priorities : null;

    public override void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            // A discarded pawn can't come back, and a live one was brought back some other way
            foreach (var pawn in _saved.Keys.Where(p => p == null || p.Discarded || !p.Dead).ToList())
                _saved.Remove(pawn);
        }
        // Every key is dead, and so destroyed: without saveDestroyedKeys the game writes each as null and the copy is lost.
        // Saves from before that was passed hold such null keys, which needn't be logged as errors
        Scribe_Collections.Look(
            ref _saved, "saved", LookMode.Reference, LookMode.Deep, ref _keys, ref _values,
            logNullErrors: false, saveDestroyedKeys: true
        );
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            _saved ??= new Dictionary<Pawn, SavedWorkPriorities>();
            _saved.RemoveAll(kv => kv.Key == null || kv.Value?.priorities == null);
        }
    }
}

public class SavedWorkPriorities : IExposable
{
    public Dictionary<WorkTypeDef, int> priorities = new();

    public void ExposeData()
    {
        Scribe_Collections.Look(ref priorities, "priorities", LookMode.Def, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            priorities ??= new Dictionary<WorkTypeDef, int>();
            // A work type from a removed mod loads as a null key
            priorities.RemoveAll(kv => kv.Key == null);
        }
    }
}
