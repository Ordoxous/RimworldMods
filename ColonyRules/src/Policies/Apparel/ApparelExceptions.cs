using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace Ordo.PolicyThings;

// Items of an apparel policy that follow their own quality, hit points and toggles. What's ticked in the filter is what the
// exception is for.
public class ApparelException : IExposable
{
    public ThingFilter filter = new();

    // Scroll position and search of this exception's filter panel
    [Unsaved] public readonly ThingFilterUI.UIState state = new();

    public bool Covers(
        ThingDef def
    ) => filter.Allows(def);

    // For no items yet, with the policy's own conditions to change from
    public static ApparelException From(
        ThingFilter policy
    )
    {
        var made = new ApparelException();
        made.filter.CopyAllowancesFrom(policy);
        foreach (var def in made.filter.AllowedThingDefs.ToList())
            made.filter.SetAllow(def, false);
        return made;
    }

    public ApparelException Copy()
    {
        var copy = new ApparelException();
        copy.filter.CopyAllowancesFrom(filter);
        return copy;
    }

    public void ExposeData()
    {
        Scribe_Deep.Look(ref filter, "filter");
        filter ??= new ThingFilter();
    }
}

// Every policy's exceptions, saved inside the policy and copied with it. The policy's own filter is never changed, so without
// the mod it applies to everything again.
public static class ApparelExceptions
{
    private static readonly ConditionalWeakTable<ApparelPolicy, List<ApparelException>> table = new();

    public static List<ApparelException> Of(
        ApparelPolicy policy
    ) => table.GetValue(policy, _ => new List<ApparelException>());

    // The first exception for an item decides, whether it's looser or stricter than the policy
    public static bool Allows(
        ApparelPolicy policy,
        Thing apparel
    )
    {
        if (table.TryGetValue(policy, out var exceptions))
        {
            foreach (var exception in exceptions)
            {
                if (exception.Covers(apparel.def))
                    return exception.filter.Allows(apparel);
            }
        }

        return policy.filter.Allows(apparel);
    }

    public static void CopyFrom(
        ApparelPolicy policy,
        ApparelPolicy other
    )
    {
        // Made before the clearing, as a policy may be copied onto itself
        var copies = Of(other).Select(exception => exception.Copy()).ToList();
        var list = Of(policy);
        list.Clear();
        list.AddRange(copies);
    }

    public static void Expose(
        ApparelPolicy policy
    )
    {
        // A policy without exceptions saves as it does without the mod
        if (Scribe.mode != LoadSaveMode.LoadingVars && (Scribe.mode != LoadSaveMode.Saving || Of(policy).Count == 0))
            return;
        var exceptions = Scribe.mode == LoadSaveMode.Saving ? Of(policy) : null;
        Scribe_Collections.Look(ref exceptions, "ordoExceptions", LookMode.Deep);
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;
        var list = Of(policy);
        list.Clear();
        if (exceptions != null)
            list.AddRange(exceptions.Where(exception => exception != null));
    }
}
