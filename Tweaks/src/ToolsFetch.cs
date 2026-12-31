using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PeteTimesSix.SimpleSidearms;
using PeteTimesSix.SimpleSidearms.Utilities;
using RimWorld;
using SimpleSidearms.rimworld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

// Colonists fetch a tool from storage for the work they mainly do, and put it back in storage when it's no longer theirs.
// Simple Sidearms carries it: its EquipSecondary job picks it up and remembers it, and its weight and slot limits apply.
//
// The assignment is recomputed every 2500 ticks (MapComponent_ToolAssignments); JobGiver_FetchTool, just before normal work
// in the colonist think tree, acts on it. Without Simple Sidearms the setting is false, so nothing reaches its types.
public static class ToolsFetch
{
    public const int RefreshInterval = 2500;

    // How long work stays "main" after it leaves the pawn's main band, before its tool goes back
    public const int MainWorkGraceTicks = GenDate.TicksPerDay;

    // A pawn swaps the tool they have only for one that beats it by this much
    public const float BetterBy = 1.1f;

    // Every tool Simple Sidearms remembers adding comes through here: Tweaks' own fetch, an order from the player, a trade, or
    // Auto Arm swapping a sidearm for a better copy. Simple Sidearms' re-fetch of a lost sidearm doesn't (it doesn't memorise).
    public static void Postfix_InformOfAddedSidearm(ThingComp __instance, Thing weapon)
    {
        if (weapon is not ThingWithComps tool || __instance.parent is not Pawn pawn)
        {
            return;
        }

        if (GameComponent_FetchedTools.TakePending(pawn, tool))
        {
            GameComponent_FetchedTools.Remember(tool);
        }
        else if (pawn.IsQuestLodger() && ToolsCategory.IsTool(tool.def))
        {
            // A quest lodger's inventory is locked in the gear tab, and they leave with it when the quest ends: a tool they
            // pick up (Auto Arm gave them sidearms, see AutoArmQuestLodgers) counts as fetched, so it's handed back
            GameComponent_FetchedTools.Remember(tool);
        }
        else if (GameComponent_FetchedTools.IsFetched(tool))
        {
            // Fetched for someone else, or once by this pawn and since lost, and now picked up another way: the player's
            GameComponent_FetchedTools.Forget(tool);
        }
        else if (GameComponent_FetchedTools.ReplacesFetched(pawn, tool, out var replaced))
        {
            // Auto Arm upgraded a fetched tool to a better copy: the copy is fetched in its place
            GameComponent_FetchedTools.Forget(replaced);
            GameComponent_FetchedTools.Remember(tool);
        }

        if (GameComponent_FetchedTools.IsFetched(tool))
        {
            GameComponent_FetchedTools.NoteCarried(pawn, tool);
            AutoArmForced.Add(pawn, tool);
        }
    }

    // Who fetches: free adult colonists Simple Sidearms carries for, not drafted, downed or in a mental state, on a home map
    // or a MultiFloors level of one
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool CanFetch(Pawn pawn) =>
        pawn.Spawned
        && pawn.IsFreeColonist
        && pawn.DevelopmentalStage.Adult()
        && !pawn.Drafted
        && !pawn.Downed
        && !pawn.InMentalState
        && ToolsLevels.IsHome(pawn.Map)
        && pawn.IsValidSidearmsCarrierRightNow();

    // The assignments for the pawn's map: with MultiFloors, those of its whole stack of levels
    public static MapComponent_ToolAssignments AssignmentsFor(Map map) =>
        map == null ? null : ToolsLevels.Assigner(map).GetComponent<MapComponent_ToolAssignments>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static List<ThingWithComps> CarriedTools(Pawn pawn) =>
        pawn.GetCarriedWeapons(includeEquipped: true, includeTools: true).Where(weapon => ToolsCategory.IsTool(weapon.def)).ToList();

    // Simple Sidearms' weight, slot and other limits, and a tool the pawn could use beside their shield or off-hand weapon
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool CanPickUp(Pawn pawn, ThingWithComps tool) =>
        StatCalculator.CanPickupSidearmInstance(tool, pawn, out _) && ToolsForWork.Switching.UsableBeside(pawn, tool);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static Job FetchJob(ThingWithComps tool) => JobMaker.MakeJob(SidearmsDefOf.EquipSecondary, tool);

    // The tool the pawn is walking to fetch, or taking the stairs for; null once the job has ended either way
    internal static ThingWithComps OnTheWayTo(Pawn pawn)
    {
        if (!GameComponent_FetchedTools.TryGetPending(pawn, out var id))
        {
            return null;
        }

        var tool = Target(pawn.CurJob);
        if (tool == null && ToolsLevels.Active)
        {
            tool = Target(ToolsLevels.JobOnArrival(pawn));
        }

        return tool;

        ThingWithComps Target(Job job) => job?.targetA.Thing is ThingWithComps { Spawned: true } target && target.thingIDNumber == id ? target : null;
    }

    // Storage on the pawn's level that takes the tool. Without any, the pawn keeps it rather than leave it on the floor (or,
    // with MultiFloors, takes it to another level's storage).
    internal static bool TryFindStoreCell(Pawn pawn, ThingWithComps tool, out IntVec3 cell) =>
        StoreUtility.TryFindBestBetterStoreCellFor(tool, pawn, pawn.Map, StoragePriority.Unstored, pawn.Faction, out cell);

    // Dropped and carried to the storage cell. Intentional, so Simple Sidearms forgets it and doesn't fetch it again. A tool in
    // hand is first swapped for another weapon the pawn carries: dropped from the hand, it left them empty-handed, and Auto Arm
    // then equips a weapon off the floor past Simple Sidearms' limits (see Switching.SwitchAwayFrom).
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static Job HandBack(Pawn pawn, ThingWithComps tool, IntVec3 cell)
    {
        if (pawn.equipment.Primary == tool)
        {
            ToolsForWork.Switching.SwitchAwayFrom(pawn, tool);
        }

        AutoArmForced.Remove(pawn, tool);
        GameComponent_FetchedTools.Forget(tool);
        if (pawn.IsQuestLodger())
        {
            // Simple Sidearms' DropSidearm ignores an intentional drop by a quest lodger, so the tool stayed in their
            // inventory. Dropped here instead, and forgotten as Simple Sidearms would, so it isn't fetched again.
            if (pawn.equipment.Primary == tool)
            {
                pawn.equipment.TryDropEquipment(tool, out _, pawn.Position, forbid: false);
            }
            else
            {
                pawn.inventory.innerContainer.TryDrop(tool, pawn.Position, pawn.Map, ThingPlaceMode.Near, out _);
            }

            CompSidearmMemory.GetMemoryCompForPawn(pawn)?.InformOfDroppedSidearm(tool, true);
        }
        else
        {
            WeaponAssingment.DropSidearm(pawn, tool, intentionalDrop: true, unmemorise: true);
        }
        if (!tool.Spawned || !pawn.CanReserve(tool))
        {
            // Left where it fell, unforbidden, for haulers
            return null;
        }

        return HaulAIUtility.HaulToCellStorageJob(pawn, tool, cell, fitInStoreCell: false);
    }
}

// The tools this feature fetched, by thing ID: tools the player gave are never handed back. Also the fetches under way and
// the fetched tools each pawn was last seen with, for telling how a tool came to be added.
public class GameComponent_FetchedTools : GameComponent
{
    private HashSet<int> _fetched = new();

    // Pawn ID → the tool they were sent for
    private Dictionary<int, int> _pending = new();

    // Pawn ID → the fetched tools they carried when last seen; not saved, refilled at each assignment
    private readonly Dictionary<int, List<Thing>> _carried = new();

    public GameComponent_FetchedTools(Game game)
    {
    }

    private static GameComponent_FetchedTools Instance => Current.Game?.GetComponent<GameComponent_FetchedTools>();

    public static bool IsFetched(Thing tool) => Instance?._fetched.Contains(tool.thingIDNumber) == true;

    public static void Remember(Thing tool) => Instance?._fetched.Add(tool.thingIDNumber);

    public static void Forget(Thing tool) => Instance?._fetched.Remove(tool.thingIDNumber);

    public static void SetPending(Pawn pawn, Thing tool)
    {
        if (Instance != null)
        {
            Instance._pending[pawn.thingIDNumber] = tool.thingIDNumber;
        }
    }

    // The tool the pawn was last sent for. A fetch that failed leaves it here, so it doesn't mean they're still on the way.
    public static bool TryGetPending(Pawn pawn, out int id)
    {
        id = 0;
        return Instance?._pending.TryGetValue(pawn.thingIDNumber, out id) == true;
    }

    // Whether this is the tool the pawn was sent for; the fetch is then done
    public static bool TakePending(Pawn pawn, Thing tool)
    {
        var instance = Instance;
        if (instance == null || !instance._pending.TryGetValue(pawn.thingIDNumber, out var id) || id != tool.thingIDNumber)
        {
            return false;
        }

        instance._pending.Remove(pawn.thingIDNumber);
        return true;
    }

    public static void SetCarried(Pawn pawn, List<ThingWithComps> fetched)
    {
        if (Instance != null)
        {
            Instance._carried[pawn.thingIDNumber] = fetched.Cast<Thing>().ToList();
        }
    }

    public static void NoteCarried(Pawn pawn, Thing tool)
    {
        if (Instance == null)
        {
            return;
        }

        if (!Instance._carried.TryGetValue(pawn.thingIDNumber, out var list))
        {
            Instance._carried[pawn.thingIDNumber] = list = new List<Thing>();
        }

        if (!list.Contains(tool))
        {
            list.Add(tool);
        }
    }

    // A fetched tool of the same kind that the pawn carried and no longer does: what Auto Arm's sidearm upgrade swapped out
    public static bool ReplacesFetched(Pawn pawn, Thing tool, out Thing replaced)
    {
        replaced = null;
        if (Instance == null || !Instance._carried.TryGetValue(pawn.thingIDNumber, out var list))
        {
            return false;
        }

        replaced = list.FirstOrDefault(old => old != tool && old.def == tool.def && IsFetched(old) && old.ParentHolder != pawn.inventory && old.ParentHolder != pawn.equipment);
        if (replaced == null)
        {
            return false;
        }

        list.Remove(replaced);
        return true;
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref _fetched, "fetchedTools", LookMode.Value);
        Scribe_Collections.Look(ref _pending, "pendingFetches", LookMode.Value, LookMode.Value);
        _fetched ??= new HashSet<int>();
        _pending ??= new Dictionary<int, int>();
    }
}

public class MapComponent_ToolAssignments : MapComponent
{
    // Tools in storage each pawn should fetch, and the fetched tools they carry and should put back
    private readonly Dictionary<Pawn, List<ThingWithComps>> _toFetch = new();
    private readonly Dictionary<Pawn, List<ThingWithComps>> _toHandBack = new();

    // When each work type was last in the pawn's main band
    private readonly Dictionary<Pawn, Dictionary<WorkTypeDef, int>> _lastMain = new();

    // Tools a pawn has set off up or down the stairs to hand back, since the last refresh: once there, the hand-back is
    // on that level, and a pawn that arrives without storage for it doesn't set off again
    private readonly HashSet<(Pawn, ThingWithComps)> _trips = new();

    public MapComponent_ToolAssignments(Map map) : base(map)
    {
    }

    public IReadOnlyList<ThingWithComps> ToFetch(Pawn pawn) => _toFetch.TryGetValue(pawn, out var tools) ? tools : (IReadOnlyList<ThingWithComps>)new List<ThingWithComps>();

    public IReadOnlyList<ThingWithComps> ToHandBack(Pawn pawn) => _toHandBack.TryGetValue(pawn, out var tools) ? tools : (IReadOnlyList<ThingWithComps>)new List<ThingWithComps>();

    public bool HasWork(Pawn pawn) => (_toFetch.TryGetValue(pawn, out var fetch) && fetch.Count > 0) || (_toHandBack.TryGetValue(pawn, out var back) && back.Count > 0);

    // Each map refreshes on its own tick within the interval, so several maps don't all refresh on the same one. With
    // MultiFloors, only one level of a stack assigns, for all of them.
    public override void MapComponentTick()
    {
        if ((Find.TickManager.TicksGame + map.uniqueID * 613) % ToolsFetch.RefreshInterval == 0 && ToolsLevels.Assigner(map) == map)
        {
            Refresh();
        }
    }

    // A pawn's first trip with this tool since the last refresh
    internal bool StartTrip(Pawn pawn, ThingWithComps tool) => _trips.Add((pawn, tool));

    public void Refresh()
    {
        _toFetch.Clear();
        _toHandBack.Clear();
        _trips.Clear();
        if (!TweaksSettings.ToolsFetch)
        {
            return;
        }

        Assign();
    }

    // Work with no skill (cleaning, hauling...) is ranked after skilled work for the pawn's tool slots
    private static bool HasSkill(WorkTypeDef workType) => workType.relevantSkills.Count > 0;

    // The main work types: with manual priorities, those at 1 to ToolsMainWorkPriority; without, the enabled ones where the
    // pawn has a passion in a relevant skill, and the enabled ones with no skill. A work type stays main for a day after it
    // leaves that band.
    private List<WorkTypeDef> MainWork(Pawn pawn, List<ThingWithComps> fetchedHeld, int now)
    {
        var main = new List<WorkTypeDef>();

        // Quest lodgers get no tools: the gear tab locks everything in their inventory, so the player couldn't take a tool
        // back, and they leave with it when the quest ends. With no main work, any fetched tool they carry goes back.
        if (pawn.workSettings == null || !pawn.workSettings.EverWork || pawn.IsQuestLodger())
        {
            return main;
        }

        if (!_lastMain.TryGetValue(pawn, out var last))
        {
            // First seen (a new pawn, or after loading): the work its fetched tools are for counts as recent
            _lastMain[pawn] = last = new Dictionary<WorkTypeDef, int>();
            foreach (var workType in DefDatabase<WorkTypeDef>.AllDefsListForReading)
            {
                var stats = ToolStats.ForWorkType(workType);
                if (fetchedHeld.Any(tool => ToolStats.Score(tool.def, stats) > 0f))
                {
                    last[workType] = now;
                }
            }
        }

        var maxPriority = TweaksSettings.ToolsMainWorkPriority;
        foreach (var workType in DefDatabase<WorkTypeDef>.AllDefsListForReading)
        {
            if (pawn.WorkTypeIsDisabled(workType))
            {
                continue;
            }

            var priority = pawn.workSettings.GetPriority(workType);
            var inBand = priority > 0 && (Find.PlaySettings.useWorkPriorities
                ? priority <= maxPriority
                : !HasSkill(workType) || workType.relevantSkills.Any(skill => pawn.skills?.GetSkill(skill).passion > Passion.None));
            if (inBand)
            {
                last[workType] = now;
            }

            if (priority > 0 && last.TryGetValue(workType, out var tick) && now - tick < ToolsFetch.MainWorkGraceTicks)
            {
                main.Add(workType);
            }
        }

        return main;
    }

    private static float Skill(Pawn pawn, WorkTypeDef workType) =>
        pawn.skills == null || !HasSkill(workType) ? 0f : workType.relevantSkills.Average(skill => (float)pawn.skills.GetSkill(skill).Level);

    private void Assign()
    {
        var now = Find.TickManager.TicksGame;
        var cap = TweaksSettings.ToolsPerPawn;
        _lastMain.RemoveAll(entry => entry.Key.Destroyed);

        // With MultiFloors, the colonists and storage of every level of the stack
        var maps = ToolsLevels.Stack(map);
        var pawns = maps.SelectMany(level => level.mapPawns.FreeColonistsSpawned).Where(ToolsFetch.CanFetch).ToList();
        // The tools a colonist carries are theirs first; the rest of the supply is what's in storage
        var held = pawns.ToDictionary(pawn => pawn, ToolsFetch.CarriedTools);
        // One they're on the way to counts as carried below, or they'd be sent for a second one for the same work
        var onTheWay = pawns.ToDictionary(pawn => pawn, ToolsFetch.OnTheWayTo);
        var claimed = onTheWay.Values.Where(tool => tool != null).ToHashSet();
        var supply = maps.SelectMany(level => level.listerThings.ThingsInGroup(ThingRequestGroup.Weapon))
            .OfType<ThingWithComps>()
            .Where(tool => ToolsCategory.IsTool(tool.def) && tool.Spawned && !tool.IsForbidden(Faction.OfPlayer) && tool.IsInValidStorage())
            // One reserved is on its way to someone: a pawn walking to fetch it, who must still find it marked fetched
            .Where(tool => !tool.Map.reservationManager.IsReservedByAnyoneOf(tool, Faction.OfPlayer))
            // Nor is one a pawn is taking the stairs for, which isn't reserved
            .Where(tool => !claimed.Contains(tool))
            .ToList();

        // A stored, unreserved tool is nobody's, whatever happened to it before: a pickup that failed, or one handed back and stored
        foreach (var tool in supply)
        {
            GameComponent_FetchedTools.Forget(tool);
        }

        var fetchedHeld = pawns.ToDictionary(pawn => pawn, pawn => held[pawn].Where(GameComponent_FetchedTools.IsFetched).ToList());
        foreach (var pawn in pawns)
        {
            GameComponent_FetchedTools.SetCarried(pawn, fetchedHeld[pawn]);
            if (onTheWay[pawn] != null)
            {
                held[pawn].Add(onTheWay[pawn]);
            }
        }

        var main = pawns.ToDictionary(pawn => pawn, pawn => MainWork(pawn, fetchedHeld[pawn], now));
        var wanted = pawns.ToDictionary(pawn => pawn, _ => new List<ThingWithComps>());
        var taken = new HashSet<ThingWithComps>();

        // Skilled work first, then each work type's colonists in order of skill, so the best miner gets the best jackhammer and
        // a broom only takes a slot no skilled work wants
        var pairs = pawns
            .SelectMany(pawn => main[pawn].Select(workType => (pawn, workType)))
            .OrderBy(pair => HasSkill(pair.workType) ? 0 : 1)
            .ThenByDescending(pair => Skill(pair.pawn, pair.workType))
            .ThenBy(pair => pair.pawn.thingIDNumber)
            .ToList();
        foreach (var (pawn, workType) in pairs)
        {
            var stats = ToolStats.ForWorkType(workType);
            if (stats.Count == 0)
            {
                continue;
            }

            var mine = held[pawn].Concat(wanted[pawn]).ToList();
            var current = mine.OrderByDescending(tool => ToolStats.Score(tool.def, stats)).FirstOrDefault();
            var have = current == null ? 0f : ToolStats.Score(current.def, stats);

            // At the cap (tools the player gave don't count), only a replacement: a better tool for work whose current tool
            // was fetched and serves no other main work, so it goes back
            var fetchedCount = fetchedHeld[pawn].Count(tool => main[pawn].Any(other => ToolStats.Score(tool.def, ToolStats.ForWorkType(other)) > 0f))
                               + wanted[pawn].Count
                               + (onTheWay[pawn] == null ? 0 : 1);
            if (fetchedCount >= cap)
            {
                var replaceable = have > 0f
                                  && fetchedHeld[pawn].Contains(current)
                                  && !main[pawn].Any(other => other != workType && IsBestFor(current, mine, ToolStats.ForWorkType(other)));
                if (!replaceable)
                {
                    continue;
                }
            }

            var candidates = supply
                .Where(tool => !taken.Contains(tool) && ToolStats.Score(tool.def, stats) > 0f)
                .OrderByDescending(tool => ToolStats.Score(tool.def, stats))
                .ThenBy(tool => tool.GetStatValue(StatDefOf.Mass))
                // The pawn's own level before the others
                .ThenBy(tool => tool.Map == pawn.Map ? 0 : 1)
                .ThenBy(tool => tool.Position.DistanceToSquared(pawn.Position));
            ThingWithComps best = null;
            var reachChecks = 0;
            foreach (var tool in candidates)
            {
                // The pawn may go there (allowed area, forbidden, reachable) and carry it
                if (!AutoArmForced.OutfitAllows(pawn, tool) || !ToolsFetch.CanPickUp(pawn, tool))
                {
                    continue;
                }

                if (tool.Map == pawn.Map)
                {
                    if (!tool.IsForbidden(pawn) && pawn.CanReach(tool, PathEndMode.ClosestTouch, Danger.Some))
                    {
                        best = tool;
                        break;
                    }
                }
                else if (!ToolsLevels.IsForbiddenOnOtherLevel(tool, pawn) && reachChecks++ < ToolsLevels.MaxReachChecks
                         && ToolsLevels.CanReachOnOtherLevel(pawn, tool))
                {
                    best = tool;
                    break;
                }
            }
            if (best != null && (have <= 0f || ToolStats.Score(best.def, stats) > have * ToolsFetch.BetterBy))
            {
                wanted[pawn].Add(best);
                taken.Add(best);
            }
        }

        foreach (var pawn in pawns)
        {
            if (wanted[pawn].Count > 0)
            {
                _toFetch[pawn] = wanted[pawn];
            }

            // A fetched tool stays while it's the pawn's best for one of their main work types. Of tools that are equally good,
            // one stays: each that goes back is out of the comparison for the next.
            var mine = held[pawn].Concat(wanted[pawn]).ToList();
            var back = new List<ThingWithComps>();
            foreach (var tool in fetchedHeld[pawn].OrderBy(tool => tool == pawn.equipment.Primary ? 1 : 0))
            {
                var others = mine.Where(other => other != tool).ToList();
                if (!main[pawn].Any(workType => IsBetterThanAll(tool, others, ToolStats.ForWorkType(workType))))
                {
                    back.Add(tool);
                    mine = others;
                }
            }

            if (back.Count > 0)
            {
                _toHandBack[pawn] = back;
            }
        }
    }

    private static bool IsBestFor(ThingWithComps tool, List<ThingWithComps> mine, HashSet<StatDef> stats)
    {
        var score = ToolStats.Score(tool.def, stats);
        return score > 0f && mine.All(other => ToolStats.Score(other.def, stats) <= score);
    }

    private static bool IsBetterThanAll(ThingWithComps tool, List<ThingWithComps> others, HashSet<StatDef> stats)
    {
        var score = ToolStats.Score(tool.def, stats);
        return score > 0f && others.All(other => ToolStats.Score(other.def, stats) < score);
    }

    // Called by the job giver once a job is given or a tool is dealt with
    internal void Done(Pawn pawn, ThingWithComps tool)
    {
        if (_toFetch.TryGetValue(pawn, out var fetch))
        {
            fetch.Remove(tool);
        }

        if (_toHandBack.TryGetValue(pawn, out var back))
        {
            back.Remove(tool);
        }
    }
}

// Just before the colonist's normal work (MainColonistBehaviorCore's priority sorter), so pawns fetch when they're about to
// work, not instead of eating, sleeping or emergency work. Patched in only with Simple Sidearms (Patches/ToolsFetch.xml).
public class JobGiver_FetchTool : ThinkNode_JobGiver
{
    private static readonly JobGiver_Work Work = new();

    public override float GetPriority(Pawn pawn)
    {
        if (!TweaksSettings.ToolsFetch || ToolsFetch.AssignmentsFor(pawn.Map)?.HasWork(pawn) != true)
        {
            return 0f;
        }

        try
        {
            return Work.GetPriority(pawn) + 0.01f;
        }
        catch (System.NotImplementedException)
        {
            // A modded time assignment JobGiver_Work doesn't know
            return 0f;
        }
    }

    public override Job TryGiveJob(Pawn pawn)
    {
        if (!TweaksSettings.ToolsFetch || !ToolsFetch.CanFetch(pawn))
        {
            return null;
        }

        var assignments = ToolsFetch.AssignmentsFor(pawn.Map);
        if (assignments == null)
        {
            return null;
        }

        var carried = ToolsFetch.CarriedTools(pawn);
        foreach (var tool in assignments.ToHandBack(pawn).ToList())
        {
            if (carried.Contains(tool))
            {
                if (ToolsFetch.TryFindStoreCell(pawn, tool, out var cell))
                {
                    assignments.Done(pawn, tool);
                    if (ToolsFetch.HandBack(pawn, tool, cell) is { } haul)
                    {
                        return haul;
                    }

                    continue;
                }

                // No storage on this level takes it: carried to a level whose storage does, and handed back there (still
                // assigned, so the job giver finds it on arrival)
                if (ToolsLevels.Active && assignments.StartTrip(pawn, tool) && ToolsLevels.TryMakeHandBackTrip(pawn, tool) is { } trip)
                {
                    return trip;
                }
            }

            assignments.Done(pawn, tool);
        }

        foreach (var tool in assignments.ToFetch(pawn).ToList())
        {
            assignments.Done(pawn, tool);
            // They may have got one of the kind since it was assigned, such as Simple Sidearms fetching one they had lost
            if (!tool.Spawned || pawn.IsQuestLodger() || carried.Any(other => other.def == tool.def) || !ToolsFetch.CanPickUp(pawn, tool))
            {
                continue;
            }

            if (tool.Map == pawn.Map)
            {
                if (!tool.IsForbidden(pawn) && pawn.CanReserveAndReach(tool, PathEndMode.ClosestTouch, Danger.Some))
                {
                    GameComponent_FetchedTools.Remember(tool);
                    GameComponent_FetchedTools.SetPending(pawn, tool);
                    return ToolsFetch.FetchJob(tool);
                }

                continue;
            }

            // On another MultiFloors level: up or down the stairs, with the pickup queued for the arrival. The tool isn't
            // reserved on the way, so someone else may take it first, and the pickup then fails as it would here.
            if (ToolsLevels.Active
                && !ToolsLevels.IsForbiddenOnOtherLevel(tool, pawn)
                && !tool.Map.reservationManager.IsReservedByAnyoneOf(tool, Faction.OfPlayer)
                && ToolsLevels.TryMakeFetchTrip(pawn, tool, ToolsFetch.FetchJob(tool)) is { } trip)
            {
                GameComponent_FetchedTools.Remember(tool);
                GameComponent_FetchedTools.SetPending(pawn, tool);
                return trip;
            }
        }

        return null;
    }
}
