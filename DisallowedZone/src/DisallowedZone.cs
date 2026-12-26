using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.DisallowedZone;

/// <summary>
/// A map's disallowed zone: the painted cells, whether the zone is switched on, and the
/// effective areas (each allowed area minus the zone) handed to pawns while it is on.
/// </summary>
public class DisallowedZone : MapComponent, ICellBoolGiver
{
    public static readonly Color ZoneColor = new(0.9f, 0.15f, 0.1f);

    /// <summary>A switched-off zone, drawn only while a zone tool is selected: grey, so it can't pass for one that's on.</summary>
    public static readonly Color OffColor = new(0.55f, 0.55f, 0.55f);

    /// <summary>The zones switched on, on any map. Usually empty, so the area patch exits at once.</summary>
    public static readonly List<DisallowedZone> ActiveZones = new();

    private BoolGrid grid;
    private bool active;
    private bool visible = true;

    // Set when clearing the last cell switched the zone off, so that painting it again switches it back on
    private bool resumeWhenPainted;
    // One drawer per colour: a CellBoolDrawer reads its colour once, when it first builds its material
    private CellBoolDrawer drawerOn;
    private CellBoolDrawer drawerOff;

    // Effective areas by the pawn's own allowed area; the unrestricted one is kept separately.
    private readonly Dictionary<Area, EffectiveArea> effectiveAreas = new();
    private EffectiveArea unrestricted;
    private EffectiveAreaSource pathSource;

    public DisallowedZone(Map map)
        : base(map)
    {
        grid = new BoolGrid(map);
    }

    public bool Active => active;

    /// <summary>Whether the zone is drawn while it's on. The zone designators always draw it.</summary>
    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    public int CellCount => grid.TrueCount;

    public bool this[int index] => grid[index];

    public bool this[IntVec3 c] => grid[map.cellIndices.CellToIndex(c)];

    /// <summary>Whether clearing the zone's last cell switched it off, so painting it again switches it back on.</summary>
    public bool ResumesWhenPainted => resumeWhenPainted;

    public Color Color => active ? ZoneColor : OffColor;

    private CellBoolDrawer Drawer => active
        ? drawerOn ??= new CellBoolDrawer(GetCellBool, () => ZoneColor, GetCellExtraColor, map.Size.x, map.Size.z, 3650, 0.4f)
        : drawerOff ??= new CellBoolDrawer(GetCellBool, () => OffColor, GetCellExtraColor, map.Size.x, map.Size.z, 3650, 0.4f);

    public static DisallowedZone For(Map map) => map?.GetComponent<DisallowedZone>();

    /// <summary>The active zone on <paramref name="map" />, found without a component search.</summary>
    internal static DisallowedZone ActiveOn(Map map)
    {
        var zones = ActiveZones;
        for (var i = 0; i < zones.Count; i++)
            if (zones[i].map == map)
                return zones[i];
        return null;
    }

    public bool GetCellBool(int index) => grid[index];

    public Color GetCellExtraColor(int index) => Color.white;

    public void Set(
        IntVec3 c,
        bool value
    )
    {
        var index = map.cellIndices.CellToIndex(c);
        if (grid[index] == value)
            return;
        grid[index] = value;
        drawerOn?.SetDirty();
        drawerOff?.SetDirty();
        foreach (var area in effectiveAreas.Values)
            area.UpdateCell(index);
        unrestricted?.UpdateCell(index);
        if (active && grid.TrueCount == 0)
        {
            // Cleared out, not switched off: it comes back on with the first cell painted, so a redrawn zone isn't left off
            SwitchTo(false, "Ordo_DisallowedZone_DeactivatedEmpty", MessageTypeDefOf.CautionInput);
            resumeWhenPainted = true;
        }
        else if (value && resumeWhenPainted && !active)
        {
            SwitchTo(true, "Ordo_DisallowedZone_Resumed", MessageTypeDefOf.CautionInput);
        }
    }

    /// <summary>Switches the zone on or off, as the player does.</summary>
    public void SetActive(bool value)
    {
        if (value && grid.TrueCount == 0)
        {
            Messages.Message("Ordo_DisallowedZone_Empty".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }
        resumeWhenPainted = false;
        if (active == value)
            return;
        SwitchTo(value, value ? "Ordo_DisallowedZone_Activated" : "Ordo_DisallowedZone_Deactivated", MessageTypeDefOf.SilentInput);
    }

    private void SwitchTo(
        bool value,
        string messageKey,
        MessageTypeDef messageType
    )
    {
        active = value;
        resumeWhenPainted = false;
        Register();
        if (active)
            InterruptJobsInside();
        Messages.Message(messageKey.Translate(), messageType, historical: messageType != MessageTypeDefOf.SilentInput);
    }

    public void Toggle() => SetActive(!active);

    /// <summary>
    /// The area a pawn restricted to <paramref name="baseArea" /> (null: unrestricted) may use while
    /// the zone is on.
    /// </summary>
    public EffectiveArea EffectiveAreaFor(Area baseArea)
    {
        if (baseArea == null)
            return unrestricted ??= MakeEffectiveArea(null);
        if (!effectiveAreas.TryGetValue(baseArea, out var area))
        {
            area = MakeEffectiveArea(baseArea);
            effectiveAreas[baseArea] = area;
        }
        return area;
    }

    private EffectiveArea MakeEffectiveArea(Area baseArea)
    {
        if (pathSource == null)
        {
            pathSource = new EffectiveAreaSource();
            map.pathFinder.MapData.RegisterSource(pathSource);
        }
        var area = new EffectiveArea(map.areaManager, this, baseArea);
        pathSource.Add(area);
        return area;
    }

    internal void Notify_BaseAreaCellChanged(
        Area baseArea,
        IntVec3 c
    )
    {
        if (effectiveAreas.TryGetValue(baseArea, out var area))
            area.UpdateCell(map.cellIndices.CellToIndex(c));
    }

    internal void Notify_BaseAreaChanged(Area baseArea)
    {
        if (effectiveAreas.TryGetValue(baseArea, out var area))
            area.Recompute();
    }

    internal void Notify_BaseAreaRemoved(Area baseArea)
    {
        if (!effectiveAreas.TryGetValue(baseArea, out var area))
            return;
        effectiveAreas.Remove(baseArea);
        pathSource.Remove(area);
    }

    /// <summary>
    /// What vanilla does when a pawn's allowed area is changed: end jobs that target cells the pawn may
    /// no longer use. Called when the zone is switched on or grows while on.
    /// </summary>
    internal void InterruptJobsInside()
    {
        if (!active)
            return;
        var pawns = map.mapPawns.AllPawnsSpawned;
        for (var i = pawns.Count - 1; i >= 0; i--)
        {
            var pawn = pawns[i];
            var job = pawn.jobs?.curJob;
            if (job == null || pawn.playerSettings == null || pawn.Drafted)
                continue;
            if (!ForbidUtility.CaresAboutForbidden(pawn, cellTarget: true))
                continue;
            if (pawn.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap is EffectiveArea area && job.AnyTargetOutsideArea(area))
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }
    }

    public void MarkForDraw()
    {
        if (map == Find.CurrentMap && !Find.ScreenshotModeHandler.Active)
            Drawer.MarkForDraw();
    }

    public override void MapComponentUpdate()
    {
        if (active && visible)
            MarkForDraw();
        drawerOn?.CellBoolDrawerUpdate();
        drawerOff?.CellBoolDrawerUpdate();
    }

    public override void MapComponentOnGUI()
    {
        if (KeyBindings.Ordo_ToggleDisallowedZone != null && KeyBindings.Ordo_ToggleDisallowedZone.KeyDownEvent)
        {
            Toggle();
            Event.current.Use();
        }
    }

    public override void FinalizeInit()
    {
        ActiveZones.RemoveAll(zone => !Find.Maps.Contains(zone.map));
        Register();
    }

    public override void MapRemoved()
    {
        // The path finder may still have jobs reading the effective areas' grids; it frees them once they're done
        ActiveZones.Remove(this);
        effectiveAreas.Clear();
        unrestricted = null;
    }

    public override void ExposeData()
    {
        Scribe_Deep.Look(ref grid, "grid");
        Scribe_Values.Look(ref active, "active");
        Scribe_Values.Look(ref visible, "visible", true);
        Scribe_Values.Look(ref resumeWhenPainted, "resumeWhenPainted");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && grid == null)
            grid = new BoolGrid(map);
    }

    private void Register()
    {
        ActiveZones.Remove(this);
        if (active)
            ActiveZones.Add(this);
    }
}

[DefOf]
public static class KeyBindings
{
    public static KeyBindingDef Ordo_ToggleDisallowedZone;

    static KeyBindings() => DefOfHelper.EnsureInitializedInCtor(typeof(KeyBindings));
}
