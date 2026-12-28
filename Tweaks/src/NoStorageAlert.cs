using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// An alert for the kinds of item that no storage of a base is set to take, whether or not there are any about: a base
/// with no dumping stockpile hears about chunks and corpses before the first one lies in the way, as on each new map a
/// gravship lands on. A MultiFloors base is one base, so storage on any level will do. Only what's ticked in the storages'
/// filters counts, not their quality or hit point limits, their room, or whether anybody can get there.
///
/// Clicking it lists the items (<see cref="Dialog_ItemsWithNoStorage"/>), to untick the ones that need no storage. Those
/// are kept in Tweaks' settings file, for every save.
/// </summary>
public class Alert_ItemsWithNoStorage : Alert
{
    /// <summary>How often the storages are gone through, in real seconds, so a zone made while paused counts too.</summary>
    private const float CheckInterval = 2f;

    private const int MaxLines = 20;

    /// <summary>The bases with something missing, each with what it is, summed up by category.</summary>
    private readonly List<(string name, List<string> lines)> _bases = new();

    private int _kinds;

    private float _lastCheck = -CheckInterval;

    public Alert_ItemsWithNoStorage()
    {
        defaultPriority = AlertPriority.Medium;
    }

    public override AlertReport GetReport()
    {
        if (!TweaksSettings.NoStorageAlert)
            return false;

        if (Time.realtimeSinceStartup - _lastCheck >= CheckInterval)
            Recheck();
        return _bases.Count > 0;
    }

    public override string GetLabel() => _bases.Count == 1 && _bases[0].lines.Count == 1
        ? "Ordo_Tweaks_NoStorageFor".Translate(_bases[0].lines[0]).Resolve()
        : "Ordo_Tweaks_NoStorageForKinds".Translate(_kinds).Resolve();

    public override TaggedString GetExplanation()
    {
        var text = new StringBuilder();
        foreach (var (name, lines) in _bases)
        {
            if (_bases.Count > 1)
                text.AppendLine(name + ":");
            foreach (var line in lines.Take(MaxLines))
                text.AppendLine("  - " + line);
            if (lines.Count > MaxLines)
                text.AppendLine("  - " + "Ordo_Tweaks_UnreachableMore".Translate(lines.Count - MaxLines).Resolve());
        }

        return "Ordo_Tweaks_NoStorageForDesc".Translate(text.ToString().TrimEnd());
    }

    public override void OnClick()
    {
        var missing = Bases().SelectMany(Missing).ToHashSet();
        if (missing.Count > 0 && !Find.WindowStack.IsOpen<Dialog_ItemsWithNoStorage>())
            Find.WindowStack.Add(new Dialog_ItemsWithNoStorage(missing, () => _lastCheck = -CheckInterval));
    }

    private void Recheck()
    {
        _lastCheck = Time.realtimeSinceStartup;
        _bases.Clear();
        var kinds = new HashSet<ThingDef>();
        foreach (var levels in Bases())
        {
            var missing = Missing(levels).Where(def => !TweaksMod.Settings.NoStorageNeeded.Contains(def.defName)).ToHashSet();
            if (missing.Count == 0)
                continue;

            kinds.UnionWith(missing);
            var ground = levels.FirstOrDefault(level => !level.IsPocketMap) ?? levels[0];
            _bases.Add((ground.Parent.LabelCap, Summary(missing)));
        }

        _kinds = kinds.Count;
    }

    /// <summary>The player's bases with a colonist in them, each as the maps of its levels.</summary>
    private static IEnumerable<List<Map>> Bases()
    {
        foreach (var map in Find.Maps)
        {
            var levels = MultiFloorsStack.WithLevels(map).ToList();
            // Once per base, at the first of its levels
            if (levels.All(level => level.uniqueID >= map.uniqueID) && MultiFloorsStack.IsHome(map) && levels.Any(level => level.mapPawns.AnyColonistSpawned))
                yield return levels;
        }
    }

    /// <summary>What no storage of the map's base is set to take.</summary>
    public static List<ThingDef> Missing(
        Map map
    ) => Missing(MultiFloorsStack.WithLevels(map).ToList());

    /// <summary>What no storage on these maps is set to take, of all a storage tab lists but plants.</summary>
    public static List<ThingDef> Missing(
        List<Map> levels
    )
    {
        var left = Storable().ToList();
        var seen = new HashSet<StorageSettings>();
        foreach (var destination in levels.SelectMany(level => level.haulDestinationManager.AllHaulDestinationsListForReading))
        {
            // A grave in use takes no more, and an ancient shelf isn't the player's
            if (!destination.HaulDestinationEnabled || destination is Building_CorpseCasket { HasCorpse: true } || destination is Building building && building.Faction != Faction.OfPlayer)
                continue;
            // Linked shelves share their settings
            if (destination.GetStoreSettings() is { } settings && seen.Add(settings))
                left.RemoveAll(settings.AllowedToAccept);
        }

        return left;
    }

    // As the storage tab lists them (Listing_TreeThingFilter.Visible), but without the plants: those are only there because
    // trees can be extracted, and an extracted tree is for replanting rather than storing
    private static IEnumerable<ThingDef> Storable()
    {
        var hidden = Find.HiddenItemsManager;
        return StorageSettings.EverStorableFixedSettings().filter.AllowedThingDefs
            .Where(def => def.category != ThingCategory.Plant && def.PlayerAcquirable && def.virtualDefParent == null && !hidden.Hidden(def));
    }

    /// <summary>One line for each whole category that's missing, and for each other item.</summary>
    private static List<string> Summary(
        HashSet<ThingDef> missing
    )
    {
        var lines = new List<string>();
        var storable = Storable().ToHashSet();
        var listed = new HashSet<ThingDef>();
        foreach (var child in ThingCategoryDefOf.Root.childCategories)
            AddLines(child);
        foreach (var def in missing.Where(def => !listed.Contains(def)))
            lines.Add(def.label);
        return lines;

        void AddLines(
            ThingCategoryDef category
        )
        {
            var all = category.DescendantThingDefs.Where(storable.Contains).ToHashSet();
            var here = all.Where(missing.Contains).ToList();
            if (here.Count == 0)
                return;

            if (here.Count == all.Count && all.Count > 1)
            {
                // An item can be in two categories; the first will do
                if (here.Count(listed.Add) > 0)
                    lines.Add($"{category.label} ({here.Count})");
                return;
            }

            foreach (var child in category.childCategories)
                AddLines(child);
            foreach (var def in category.childThingDefs.Where(missing.Contains))
            {
                if (listed.Add(def))
                    lines.Add(def.label);
            }
        }
    }
}

/// <summary>
/// The items no storage takes, in the game's own item list. A tick means the alert is wanted for it; what's unticked is
/// kept in <see cref="TweaksModSettings.NoStorageNeeded"/>. Items added later, by a mod say, start ticked.
/// </summary>
public class Dialog_ItemsWithNoStorage : Window
{
    private readonly HashSet<ThingDef> _missing;

    private readonly System.Action _closed;

    private readonly ThingFilter _listed = new();

    private readonly ThingFilter _wanted = new();

    private readonly ThingFilterUI.UIState _state = new();

    public override Vector2 InitialSize => new(460f, Mathf.Min(640f, UI.screenHeight));

    public Dialog_ItemsWithNoStorage(
        HashSet<ThingDef> missing,
        System.Action closed
    )
    {
        _missing = missing;
        _closed = closed;
        foreach (var def in missing)
        {
            _listed.SetAllow(def, true);
            _wanted.SetAllow(def, !TweaksMod.Settings.NoStorageNeeded.Contains(def.defName));
        }

        doCloseX = true;
        doCloseButton = true;
        draggable = true;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = false;
        preventCameraMotion = false;
    }

    /// <summary>Whether the alert is wanted for the item, as its tick in the list says.</summary>
    public void Want(
        ThingDef def,
        bool wanted
    ) => _wanted.SetAllow(def, wanted);

    public override void DoWindowContents(
        Rect inRect
    )
    {
        inRect.yMax -= CloseButSize.y + 8f;
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(inRect.TopPartPixels(32f), "Ordo_Tweaks_NoStorageDialog".Translate());
        inRect.yMin += 36f;
        string tip = "Ordo_Tweaks_NoStorageDialogDesc".Translate();
        var height = Text.CalcHeight(tip, inRect.width);
        Widgets.Label(inRect.TopPartPixels(height), tip);
        inRect.yMin += height + 8f;
        ThingFilterUI.DoThingFilterConfigWindow(inRect, _state, _wanted, _listed, forceHiddenFilters: DefDatabase<SpecialThingFilterDef>.AllDefs,
            forceHideHitPointsConfig: true, forceHideQualityConfig: true);
    }

    public override void PreClose()
    {
        base.PreClose();
        var unneeded = TweaksMod.Settings.NoStorageNeeded;
        var changed = false;
        foreach (var def in _missing)
            changed |= _wanted.Allows(def) ? unneeded.Remove(def.defName) : unneeded.Add(def.defName);
        if (changed)
            TweaksMod.Settings.Write();
        _closed?.Invoke();
    }
}
