using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>What one call of <c>ThingFilterUI.DoThingFilterConfigWindow</c> asked for.</summary>
public sealed class FilterContext
{
    public string Screen;
    public ThingFilterUI.UIState State;
    public ThingFilter Filter;
    public ThingFilter Parent;
    public int OpenMask;

    // Often iterators the caller makes anew each frame, so they're read only when the model is built
    public IEnumerable<ThingDef> HiddenDefs;
    public IEnumerable<SpecialThingFilterDef> HiddenFilters;
    public bool HitPoints;
    public bool Quality;
    public bool MentalBreak;
    public List<ThingDef> SmallVolumeHidden;
    public Map Map;

    // Categories another mod lists beside the panel's own, whatever the parent filter allows. Their toggles aren't shown.
    public List<ThingCategoryDef> Beside;

    // Set by the panel: what the selected storage holds but doesn't accept
    public Dictionary<ThingDef, int> NotAllowedHere = new();

    public ThingCategoryDef Root => (Parent == null ? Filter.RootNode : Parent.DisplayRootCategory).catDef;

    // The type name of the window being drawn, or of the open tab when it's the inspect pane's (an unnamed ImmediateWindow)
    public static string CurrentScreen()
    {
        var window = Find.WindowStack?.currentlyDrawnWindow;
        if (window is null or ImmediateWindow && Current.Game != null &&
            MainButtonDefOf.Inspect?.TabWindow is MainTabWindow_Inspect { OpenTabType: { } tab })
        {
            return tab.FullName;
        }

        return window?.GetType().FullName ?? "";
    }
}
