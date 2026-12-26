using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// Bulk changes to a filter. Vanilla tells the filter's owner about every item changed, and a stockpile then rechecks
/// everything it holds each time; here it's told once.
/// </summary>
public static class FilterEditor
{
    public static bool SetItems(
        ThingFilter filter,
        IEnumerable<ThingDef> defs,
        bool allow
    ) => Batch(filter, () =>
    {
        var changed = false;
        foreach (var def in defs)
        {
            if (filter.Allows(def) == allow)
                continue;
            filter.SetAllow(def, allow);
            changed = true;
        }

        return changed;
    });

    // change returns whether it changed anything
    public static bool Batch(
        ThingFilter filter,
        Func<bool> change
    )
    {
        var callback = filter.settingsChangedCallback;
        bool changed;
        filter.settingsChangedCallback = null;
        try
        {
            changed = change();
        }
        finally
        {
            filter.settingsChangedCallback = callback;
        }

        if (changed)
            callback?.Invoke();
        return changed;
    }

    // Hidden items among those kept stay as they are
    public static bool SetOnly(
        FilterModel model,
        ICollection<ThingDef> kept
    ) => Batch(model.Filter, () => SetItems(model.Filter, model.Root.All.Where(def => !kept.Contains(def)), false) |
                                   SetItems(model.Filter, model.Unblocked(kept), true));

    // Allowing changes only the items shown, and forbidding also the ones a condition hides, so nothing forbidden comes back
    // when the condition is turned on again
    public static bool SetCategory(
        FilterModel model,
        CategoryNode node,
        bool allow,
        bool includeHidden
    ) => SetItems(model.Filter, allow && !includeHidden ? model.Unblocked(node.All) : node.All, allow);
}
