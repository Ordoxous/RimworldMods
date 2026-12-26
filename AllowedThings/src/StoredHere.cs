using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// What the selected storage still holds but doesn't accept, by its items or by a condition. Colonists haul it away only when
/// other storage takes it.
/// </summary>
public sealed class StoredHere
{
    private int countedAt = -1;

    // Null when the filter isn't the selected storage's
    public StorageSettings Settings { get; private set; }

    public readonly Dictionary<ThingDef, int> NotAllowed = new();

    // recount: goes up when the panel counts its items again, after an edit or every half second
    public void Update(
        ThingFilter filter,
        int recount
    )
    {
        if (recount == countedAt)
            return;

        countedAt = recount;
        NotAllowed.Clear();
        var group = Current.ProgramState == ProgramState.Playing ? SelectedWith(filter) : null;
        Settings = group?.Settings;
        if (group != null)
            Count(group, NotAllowed);
    }

    public static void Count(
        ISlotGroup group,
        Dictionary<ThingDef, int> counts
    )
    {
        foreach (var thing in group.HeldThings.Where(thing => !group.Settings.AllowedToAccept(thing)))
        {
            var def = thing.GetInnerIfMinified().def;
            counts[def] = counts.GetValueOrDefault(def) + thing.stackCount;
        }
    }

    // The panel is given only the filter. Linked shelves share one, and all of them count.
    public static ISlotGroup SelectedWith(
        ThingFilter filter
    )
    {
        foreach (var parent in Find.Selector.SelectedObjects.OfType<ISlotGroupParent>())
        {
            if (parent.GetSlotGroup() is { } slots && slots.Settings?.filter == filter)
                return (ISlotGroup)slots.StorageGroup ?? slots;
        }

        return null;
    }
}
