using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>A stockpile, a shelf, or shelves linked to share their settings.</summary>
public sealed class Storage
{
    public readonly ISlotGroup Group;
    public readonly Map Map;
    public readonly List<ISlotGroupParent> Parents;

    private Storage(
        ISlotGroup group,
        Map map,
        List<ISlotGroupParent> parents
    )
    {
        Group = group;
        Map = map;
        Parents = parents;
    }

    public StorageSettings Settings => Group.Settings;

    public string Label
    {
        get
        {
            var label = Group is StorageGroup group ? group.RenamableLabel
                : Parents[0] is IRenameable renameable ? renameable.RenamableLabel
                : Parents[0].SlotYielderLabel();
            return label.CapitalizeFirst();
        }
    }

    public static IEnumerable<Storage> On(
        IEnumerable<Map> maps
    )
    {
        foreach (var map in maps)
        {
            var linked = new HashSet<StorageGroup>();
            foreach (var slots in map.haulDestinationManager.AllGroupsListForReading.ToList())
            {
                var parent = slots.parent;
                if (!parent.StorageTabVisible || slots.Settings == null || parent is Thing { Faction: { } faction } && faction != Faction.OfPlayer)
                    continue;
                if (slots.StorageGroup is not { } group)
                    yield return new Storage(slots, map, new List<ISlotGroupParent> { parent });
                else if (linked.Add(group))
                    yield return new Storage(group, map, group.members.OfType<ISlotGroupParent>().ToList());
            }
        }
    }

    // In stacks
    public (int Used, int Room) Fill()
    {
        var used = 0;
        var room = 0;
        foreach (var cell in Group.CellsList)
        {
            used += cell.GetItemCount(Map);
            room += cell.GetMaxItemsAllowedInCell(Map);
        }

        return (used, room);
    }

    public void JumpTo()
    {
        CameraJumper.TryJump(Parents[0].Position, Map);
        Find.Selector.ClearSelection();
        foreach (var parent in Parents)
            Find.Selector.Select(parent, false, false);
        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
        InspectPaneUtility.OpenTab(typeof(ITab_Storage));
    }

    /// <summary>
    /// What colonists would haul, but no storage on these maps accepts, graves and bookcases included. Forbidden things, and
    /// chunks not marked for hauling, aren't waiting for storage.
    /// </summary>
    public static List<Thing> WithoutStorage(
        List<Map> maps
    )
    {
        // Linked shelves answer alike
        var seen = new HashSet<StorageSettings>();
        var destinations = maps.SelectMany(map => map.haulDestinationManager.AllHaulDestinationsListForReading)
            .Where(destination => destination.HaulDestinationEnabled && (destination is not ISlotGroupParent || seen.Add(destination.GetStoreSettings())))
            .ToList();
        return maps.SelectMany(map => map.listerHaulables.ThingsPotentiallyNeedingHauling())
            .Where(thing => thing.Spawned && !thing.Position.Fogged(thing.Map) && !destinations.Any(destination => destination.Accepts(thing)))
            .ToList();
    }
}
