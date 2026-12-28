using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using WorkTab;

namespace Ordo.Tweaks;

/// <summary>
/// Links a work type's priority across the colony in Fluffy's Work Tab: alt-click its header, and from then on changing it for
/// one colonist changes it for all of them, on every map and in caravans.
/// - Only edits made in the tab's cells and headers spread (<see cref="BeforeEdit"/>, <see cref="AfterEdit"/>), found by
///   comparing the priorities before and after a cell draws. Priorities are also set when a pawn loses a work type, a new
///   pawn is initialized or Better Pawn Control loads a policy, and none of those should rewrite the colony.
/// - An edit copies the edited pawn's whole work type: every task in it, at every hour. An off (0) is copied too.
/// - Linking changes no priority itself, so a click by mistake loses nothing. The header shows whether the colonists still differ.
/// - A colonist who joins, or gets the work type back, takes the level the rest have (<see cref="AdoptNewcomers"/>).
/// - Pasting a row in the tab leaves the pawn's linked work types at the colony's level.
/// Work Tab is optional: its types are only used in methods that run when it's active.
/// </summary>
[StaticConstructorOnStartup]
public static class LinkedWork
{
    private const string Lost = "work types can't be linked across colonists in the work tab";
    private const float MixedMaxAgeSeconds = 0.25f;

    public static readonly bool Active = ModsConfig.IsActive("Fluffy.WorkTab");

    private static readonly Color LinkedColor = new(0.35f, 0.75f, 1f);
    private static readonly Color MixedColor = new(1f, 0.65f, 0.2f);

    // Whether each linked type's colonists differ, for its header; kept briefly, as the header draws every frame
    private static readonly Dictionary<WorkTypeDef, (bool Mixed, float Time)> MixedCache = new();

    static LinkedWork()
    {
        if (Active)
        {
            Patch(new Harmony(typeof(LinkedWork).Namespace));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(
        Harmony harmony
    )
    {
        var before = new HarmonyMethod(typeof(LinkedWork), nameof(Prefix_DoCell));
        var after = new HarmonyMethod(typeof(LinkedWork), nameof(Postfix_DoCell));
        var cells = harmony.TryPatch(
            AccessTools.DeclaredMethod(typeof(PawnColumnWorker_WorkType), nameof(PawnColumnWorker.DoCell)),
            "Work Tab's PawnColumnWorker_WorkType.DoCell",
            Lost,
            prefix: before,
            postfix: after
        );
        if (!cells)
        {
            return;
        }

        harmony.TryPatch(
            AccessTools.DeclaredMethod(typeof(PawnColumnWorker_WorkGiver), nameof(PawnColumnWorker.DoCell)),
            "Work Tab's PawnColumnWorker_WorkGiver.DoCell",
            "changing a single task of a linked work type isn't copied to the other colonists",
            prefix: before,
            postfix: after
        );

        // Both column types' headers go through this one
        harmony.TryPatch(
            AccessTools.DeclaredMethod(typeof(AbstractPawnColumnWorker), nameof(PawnColumnWorker.DoHeader)),
            "Work Tab's AbstractPawnColumnWorker.DoHeader",
            Lost,
            prefix: new HarmonyMethod(typeof(LinkedWork), nameof(Prefix_DoHeader)),
            postfix: new HarmonyMethod(typeof(LinkedWork), nameof(Postfix_DoHeader))
        );
        harmony.TryPatch(
            AccessTools.DeclaredMethod(typeof(PawnColumnWorker_CopyPasteWorkPriorities), nameof(PawnColumnWorker_CopyPasteWorkPriorities.PasteTo)),
            "PawnColumnWorker_CopyPasteWorkPriorities.PasteTo",
            "pasting work priorities changes a colonist's linked work types",
            postfix: new HarmonyMethod(typeof(LinkedWork), nameof(Postfix_PasteTo))
        );
    }

    private static GameComponent_LinkedWork Links => GameComponent_LinkedWork.Instance;

    public static bool IsLinked(
        WorkTypeDef type
    ) => type != null && Active && TweaksSettings.LinkedWorkTypes && Links?.Members.ContainsKey(type) == true;

    /// <summary>Links or unlinks a work type. No priority changes until the next edit.</summary>
    public static void Toggle(
        WorkTypeDef type
    )
    {
        MixedCache.Remove(type);
        if (!Links.Members.Remove(type))
        {
            Links.Members[type] = Colonists(type).ToHashSet();
        }
    }

    // Every colonist and slave who can do the work, wherever they are
    private static IEnumerable<Pawn> Colonists(
        WorkTypeDef type
    ) => PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.Where(pawn => CanDo(pawn, type));

    private static bool CanDo(
        Pawn pawn,
        WorkTypeDef type
    ) => pawn.workSettings is { EverWork: true } && !pawn.WorkTypeIsDisabled(type);

    // --- Edits in the tab ---

    public static void Prefix_DoCell(
        PawnColumnWorker __instance,
        Pawn pawn,
        out int? __state
    )
    {
        __state = Event.current.type == EventType.Layout ? null : BeforeEdit(pawn, TypeOf(__instance));
    }

    public static void Postfix_DoCell(
        PawnColumnWorker __instance,
        Pawn pawn,
        int? __state
    )
    {
        AfterEdit(pawn, TypeOf(__instance), __state);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WorkTypeDef TypeOf(
        PawnColumnWorker worker
    ) => worker is PawnColumnWorker_WorkGiver task ? task.WorkGiver.workType : worker.def.workType;

    /// <summary>The pawn's priorities for a linked work type before something that may edit them; null when not linked.</summary>
    public static int? BeforeEdit(
        Pawn pawn,
        WorkTypeDef type
    ) => IsLinked(type) && CanDo(pawn, type) ? Fingerprint(pawn, type) : null;

    /// <summary>Copies the pawn's priorities to every colonist if they changed since <see cref="BeforeEdit"/>.</summary>
    public static void AfterEdit(
        Pawn pawn,
        WorkTypeDef type,
        int? before
    )
    {
        if (before is { } old && Fingerprint(pawn, type) != old)
        {
            CopyToAll(pawn, type);
        }
    }

    private static void CopyToAll(
        Pawn from,
        WorkTypeDef type
    )
    {
        foreach (var pawn in Colonists(type).ToList())
        {
            Copy(from, pawn, type);
        }

        MixedCache.Remove(type);
    }

    // Everything Work Tab holds for the work type: each task at each hour
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Fingerprint(
        Pawn pawn,
        WorkTypeDef type
    )
    {
        var tracker = PriorityManager.Get[pawn];
        var hash = 17;
        foreach (var task in type.workGiversByPriority)
        {
            foreach (var priority in tracker[task].Priorities)
            {
                hash = unchecked(hash * 31 + priority);
            }
        }

        return hash;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Copy(
        Pawn from,
        Pawn to,
        WorkTypeDef type
    )
    {
        var source = PriorityManager.Get[from];
        var target = PriorityManager.Get[to];
        // Pawns on the same Work Tab favourite share one tracker
        if (source == target)
        {
            return;
        }

        foreach (var task in type.workGiversByPriority)
        {
            var hours = source[task].Priorities;
            if (hours.SequenceEqual(target[task].Priorities))
            {
                continue;
            }

            for (var hour = 0; hour < hours.Length; hour++)
            {
                target.SetPriority(task, hours[hour], hour, recache: hour == hours.Length - 1);
            }
        }
    }

    // --- Headers ---

    public static void Prefix_DoHeader(
        PawnColumnWorker __instance,
        Rect rect,
        PawnTable table,
        out Dictionary<Pawn, int> __state
    )
    {
        __state = null;
        var type = TypeOf(__instance);
        if (type == null || !TweaksSettings.LinkedWorkTypes || Links == null)
        {
            return;
        }

        var current = Event.current;
        if (current.type == EventType.MouseDown && current.button == 0 && current.alt && IsTypeColumn(__instance)
            && Mouse.IsOver(__instance.GetInteractableHeaderRect(rect, table)))
        {
            Toggle(type);
            (IsLinked(type) ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
            current.Use();
            return;
        }

        // A header changes priorities only on a click or a scroll
        if (IsLinked(type) && current.type is not (EventType.Layout or EventType.Repaint))
        {
            __state = table.PawnsListForReading.Where(pawn => CanDo(pawn, type)).ToDictionary(pawn => pawn, pawn => Fingerprint(pawn, type));
        }
    }

    public static void Postfix_DoHeader(
        PawnColumnWorker __instance,
        Rect rect,
        PawnTable table,
        Dictionary<Pawn, int> __state
    )
    {
        var type = TypeOf(__instance);
        if (type == null || !TweaksSettings.LinkedWorkTypes || Links == null)
        {
            return;
        }

        if (__state != null)
        {
            // Shift-click and shift-scroll move every colonist listed. The first one moved stands for all, also on other maps
            foreach (var (pawn, before) in __state)
            {
                if (Fingerprint(pawn, type) != before)
                {
                    CopyToAll(pawn, type);
                    break;
                }
            }
        }

        if (Event.current.type == EventType.Repaint && IsTypeColumn(__instance))
        {
            DrawHeader(__instance.GetInteractableHeaderRect(rect, table), rect, type);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsTypeColumn(
        PawnColumnWorker worker
    ) => worker is PawnColumnWorker_WorkType;

    // A linked type's label is underlined and its line down to the cells coloured: blue when all have one level, orange when not
    private static void DrawHeader(
        Rect label,
        Rect header,
        WorkTypeDef type
    )
    {
        var linked = IsLinked(type);
        var mixed = linked && IsMixed(type);
        if (linked)
        {
            var color = mixed ? MixedColor : LinkedColor;
            Widgets.DrawBoxSolid(new Rect(label.x, label.yMax - 3f, label.width, 2f), color);
            Widgets.DrawBoxSolid(new Rect(label.center.x - 1f, label.yMax - 3f, 3f, header.yMax - label.yMax + 3f), color);
        }

        if (Mouse.IsOver(label))
        {
            var tip = !linked ? "Ordo_Tweaks_LinkWorkTip" : mixed ? "Ordo_Tweaks_LinkedWorkMixedTip" : "Ordo_Tweaks_LinkedWorkTip";
            TooltipHandler.TipRegion(label, new TipSignal(tip.Translate(), type.GetHashCode() ^ 0x4C1A7E));
        }
    }

    /// <summary>Whether colonists still have different priorities for the work type.</summary>
    public static bool IsMixed(
        WorkTypeDef type
    )
    {
        if (MixedCache.TryGetValue(type, out var cached) && Time.realtimeSinceStartup - cached.Time < MixedMaxAgeSeconds)
        {
            return cached.Mixed;
        }

        var mixed = Colonists(type).Select(pawn => Fingerprint(pawn, type)).Distinct().Skip(1).Any();
        MixedCache[type] = (mixed, Time.realtimeSinceStartup);
        return mixed;
    }

    // --- Colonists who join, and pasted rows ---

    public static void Postfix_PasteTo(
        Pawn p
    )
    {
        if (Links == null || !TweaksSettings.LinkedWorkTypes)
        {
            return;
        }

        // As if they had just joined: they take the others' level again
        foreach (var members in Links.Members.Values)
        {
            members.Remove(p);
        }

        AdoptNewcomers();
    }

    /// <summary>
    /// Gives colonists new to a linked work type the level most of the others have. When no level has a majority, as when the
    /// type was linked but not changed since, they keep their own.
    /// </summary>
    public static void AdoptNewcomers()
    {
        if (!Active || !TweaksSettings.LinkedWorkTypes || Links == null)
        {
            return;
        }

        foreach (var (type, members) in Links.Members)
        {
            var colonists = Colonists(type).ToList();
            // One who can't do the work for now counts as new once they can: the game sets a disabled work type to 0
            members.IntersectWith(colonists);
            var newcomers = colonists.Where(pawn => !members.Contains(pawn)).ToList();
            if (newcomers.Count == 0)
            {
                continue;
            }

            var level = members.GroupBy(pawn => Fingerprint(pawn, type)).FirstOrDefault(group => group.Count() * 2 > members.Count)?.First();
            foreach (var pawn in newcomers)
            {
                if (level != null)
                {
                    Copy(level, pawn, type);
                }

                members.Add(pawn);
            }

            MixedCache.Remove(type);
        }
    }
}

/// <summary>The linked work types of this game (see <see cref="LinkedWork"/>), each with the colonists already following it.</summary>
public class GameComponent_LinkedWork : GameComponent
{
    private const int CheckInterval = 250;

    public readonly Dictionary<WorkTypeDef, HashSet<Pawn>> Members = new();

    public GameComponent_LinkedWork(
        Game game
    )
    {
    }

    public static GameComponent_LinkedWork Instance => Current.Game?.GetComponent<GameComponent_LinkedWork>();

    public override void GameComponentTick()
    {
        if (Members.Count > 0 && Find.TickManager.TicksGame % CheckInterval == 0)
        {
            LinkedWork.AdoptNewcomers();
        }
    }

    public override void ExposeData()
    {
        // Def names, so a work type of a removed mod is dropped without an error. The members are saved too, so a colonist who
        // joined just before saving still counts as new after loading
        var names = Members.Keys.Select(type => type.defName).ToList();
        Scribe_Collections.Look(ref names, "linked", LookMode.Value);
        var pawns = Members.Values.Select(set => new PawnSet { pawns = set.Where(pawn => pawn is { Destroyed: false }).ToList() }).ToList();
        Scribe_Collections.Look(ref pawns, "members", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            _names = names;
            _pawns = pawns;
        }
        else if (Scribe.mode == LoadSaveMode.PostLoadInit && _names != null)
        {
            Members.Clear();
            for (var i = 0; i < _names.Count; i++)
            {
                if (DefDatabase<WorkTypeDef>.GetNamedSilentFail(_names[i]) is { } type)
                {
                    Members[type] = _pawns != null && i < _pawns.Count ? _pawns[i].pawns.Where(pawn => pawn != null).ToHashSet() : [];
                }
            }

            _names = null;
            _pawns = null;
        }
    }

    private List<string> _names;
    private List<PawnSet> _pawns;

    private class PawnSet : IExposable
    {
        public List<Pawn> pawns = [];

        public void ExposeData()
        {
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            pawns ??= [];
        }
    }
}
