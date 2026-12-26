using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.AllowedThings;

/// <summary>Every stockpile and shelf of the base, all its MultiFloors levels included, in a table.</summary>
public sealed class Dialog_StorageOverview : Window
{
    public enum Column
    {
        Label,
        Priority,
        Fill,
        Preset,
        Accepts
    }

    /// <summary>A storage and what's shown of it. Its counts are too slow to make for all of them each frame.</summary>
    public sealed class Row
    {
        public Storage Storage;
        public string Label;
        public string Level;
        public int Used;
        public int Room;
        public int NotAllowed;
        public FilterPreset Preset;
        public bool Differs;
        public string Accepts;
        public float CountedAt = float.MinValue;

        private FilterModel model;

        public void Count()
        {
            CountedAt = Time.realtimeSinceStartup;
            (Used, Room) = Storage.Fill();
            var notAllowed = new Dictionary<ThingDef, int>();
            StoredHere.Count(Storage.Group, notAllowed);
            NotAllowed = notAllowed.Values.Sum();

            if (model == null || model.Filter != Storage.Settings.filter)
                model = FilterModel.For(Storage.Settings);
            model.MarkDirty();
            model.Refresh();
            Accepts = model.Summary;
            Preset = Following.PresetOf(Storage.Settings);
            Differs = Preset != null && !Preset.Snapshot.Compare(model).None;
        }
    }

    private const float ListSeconds = 1f;
    private const float CountSeconds = 3f;
    private const float RowHeight = 28f;
    private const float Gap = 6f;
    private const float LabelWidth = 200f;
    private const float PriorityWidth = 90f;
    private const float FillWidth = 100f;
    private const float PresetWidth = 130f;

    private readonly QuickSearchWidget search = new();
    private readonly HashSet<StorageSettings> ticked = new();
    private List<Row> rows = new();
    private List<Thing> withoutStorage = new();
    private Vector2 scroll;
    private Map map;
    private float listedAt = float.MinValue;
    private Column sortBy = Column.Label;
    private bool descending;
    private int shown;

    public override Vector2 InitialSize => new(Mathf.Min(960f, UI.screenWidth), Mathf.Min(560f, UI.screenHeight - 100f));

    public Dialog_StorageOverview()
    {
        // The map stays usable, to look at a storage and come back to the list
        doCloseX = true;
        draggable = true;
        resizeable = true;
        preventCameraMotion = false;
        closeOnAccept = false;
        closeOnClickedOutside = false;
    }

    public static void Open()
    {
        if (!Find.WindowStack.IsOpen<Dialog_StorageOverview>())
            Find.WindowStack.Add(new Dialog_StorageOverview());
    }

    public static List<Row> RowsFor(
        Map map,
        List<Row> old
    )
    {
        var known = old.ToDictionary(row => row.Storage.Settings);
        var made = new List<Row>();
        foreach (var storage in Storage.On(MultiFloorsStack.WithLevels(map)))
        {
            var row = known.TryGetValue(storage.Settings, out var before) ? before : new Row();
            row.Storage = storage;
            row.Label = storage.Label;
            row.Level = Compat.Levels.NameOf(storage.Map);
            made.Add(row);
        }

        return made;
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        if (Find.CurrentMap == null)
        {
            Close();
            return;
        }

        if (Event.current.type == EventType.layout)
            Update();

        using var text = new TextBlock(GameFont.Small, TextAnchor.UpperLeft, Color.white);
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(inRect.TopPartPixels(32f), "Ordo_AllowedThings_Overview".Translate());
        inRect.yMin += 36f;
        DrawTools(inRect.TopPartPixels(24f));
        inRect.yMin += 24f + Gap;
        DrawWithoutStorage(inRect.BottomPartPixels(24f));
        inRect.yMax -= 24f + Gap;

        var listed = Listed();
        DrawHeadings(inRect.TopPartPixels(24f), listed);
        inRect.yMin += 24f;
        if (listed.Count == 0)
        {
            using (new TextBlock(TextAnchor.MiddleCenter, Color.gray))
                Widgets.Label(inRect, (search.filter.Active ? "Ordo_AllowedThings_NoResults" : "Ordo_AllowedThings_NoStorages").Translate());
            return;
        }

        var view = new Rect(0f, 0f, inRect.width - 16f, listed.Count * RowHeight);
        Widgets.BeginScrollView(inRect, ref scroll, view);
        try
        {
            for (var i = 0; i < listed.Count; i++)
            {
                var y = i * RowHeight;
                if (y + RowHeight >= scroll.y && y <= scroll.y + inRect.height)
                    DrawRow(new Rect(0f, y, view.width, RowHeight), listed[i], i);
            }
        }
        finally
        {
            Widgets.EndScrollView();
        }
    }

    private void Update()
    {
        var now = Time.realtimeSinceStartup;
        if (map != Find.CurrentMap || now - listedAt > ListSeconds)
        {
            // Another level of the same base has the same rows
            map = Find.CurrentMap;
            listedAt = now;
            rows = RowsFor(map, rows);
            ticked.RemoveWhere(settings => rows.All(row => row.Storage.Settings != settings));
            withoutStorage = Storage.WithoutStorage(MultiFloorsStack.WithLevels(map).ToList());
        }

        // One at a time, the one counted longest ago
        if (rows.Count > 0 && rows.MinBy(row => row.CountedAt) is var oldest && now - oldest.CountedAt > CountSeconds)
            oldest.Count();
    }

    // What the player changed shows at once
    private void CountAgain(
        IEnumerable<Row> changed
    )
    {
        foreach (var row in changed)
            row.Count();
    }

    private List<Row> Listed()
    {
        var found = rows.Where(row => !search.filter.Active || search.filter.Matches(row.Label) || search.filter.Matches(row.Accepts) ||
                                      row.Preset != null && search.filter.Matches(row.Preset.Name));
        var sorted = Sort(found, sortBy, descending);
        search.noResultsMatched = sorted.Count == 0;
        return sorted;
    }

    public static List<Row> Sort(
        IEnumerable<Row> rows,
        Column by,
        bool descending
    )
    {
        // The same way round for ties, so rows don't jump
        var byLabel = rows.OrderBy(row => row.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Storage.Settings.GetHashCode());
        IEnumerable<Row> sorted = by switch
        {
            Column.Priority => byLabel.OrderByDescending(row => row.Storage.Settings.Priority),
            Column.Fill => byLabel.OrderByDescending(row => row.Room == 0 ? 0f : (float)row.Used / row.Room),
            Column.Preset => byLabel.OrderBy(row => row.Preset == null).ThenBy(row => row.Preset?.Name),
            Column.Accepts => byLabel.OrderBy(row => row.Accepts),
            _ => byLabel
        };
        return descending ? sorted.Reverse().ToList() : sorted.ToList();
    }

    private void DrawTools(
        Rect rect
    )
    {
        search.OnGUI(rect.LeftPartPixels(240f));
        rect.xMin += 240f + Gap * 2f;
        var chosen = rows.Where(row => ticked.Contains(row.Storage.Settings)).ToList();
        if (Tool("Ordo_AllowedThings_ApplyTo"))
            Find.WindowStack.Add(new FloatMenu(PresetOptions(chosen, false)));
        if (Tool("Ordo_AllowedThings_FollowTo"))
            Find.WindowStack.Add(new FloatMenu(PresetOptions(chosen, true)));
        if (Tool("Ordo_AllowedThings_PriorityTo"))
            Find.WindowStack.Add(new FloatMenu(PriorityOptions(chosen)));
        using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
        {
            string line = chosen.Count == 0 ? "Ordo_AllowedThings_SelectFirst".Translate() : "Ordo_AllowedThings_SelectedCount".Translate(chosen.Count);
            Widgets.Label(rect, line.Truncate(rect.width));
        }

        return;

        bool Tool(
            string key
        )
        {
            string label = key.Translate();
            var button = rect.LeftPartPixels(Text.CalcSize(label).x + 16f);
            rect.xMin = button.xMax + Gap;
            TooltipHandler.TipRegionByKey(button, "Ordo_AllowedThings_BulkTip");
            return Widgets.ButtonText(button, label, true, true, chosen.Count > 0 ? Color.white : Color.gray, chosen.Count > 0);
        }
    }

    private List<FloatMenuOption> PresetOptions(
        List<Row> chosen,
        bool follow
    )
    {
        var options = Presets.All.Select(preset => new FloatMenuOption(preset.Name, () =>
        {
            foreach (var row in chosen)
            {
                if (follow)
                    Following.Follow(row.Storage.Settings, preset);
                else
                    Following.ApplyTo(row.Storage.Settings, preset.Snapshot);
            }

            CountAgain(chosen);
        })).ToList();
        if (options.Count == 0)
            options.Add(new FloatMenuOption("Ordo_AllowedThings_NoPresets".Translate(), null));
        if (follow && chosen.Any(row => row.Preset != null))
        {
            options.Insert(0, new FloatMenuOption("Ordo_AllowedThings_StopFollowingAll".Translate(), () =>
            {
                foreach (var row in chosen)
                    Following.Stop(row.Storage.Settings);
                CountAgain(chosen);
            }));
        }

        return options;
    }

    private static List<FloatMenuOption> PriorityOptions(
        List<Row> chosen
    ) => PriorityRow.Priorities.Reverse().Select(priority => new FloatMenuOption(priority.Label().CapitalizeFirst(), () =>
    {
        foreach (var row in chosen)
            row.Storage.Settings.Priority = priority;
    })).ToList();

    private void DrawHeadings(
        Rect rect,
        List<Row> listed
    )
    {
        Widgets.DrawLightHighlight(rect);
        // As the rows, which leave room for the scroll bar
        rect.width -= 16f;
        var count = listed.Count(row => ticked.Contains(row.Storage.Settings));
        var state = count == 0 ? MultiCheckboxState.Off : count == listed.Count ? MultiCheckboxState.On : MultiCheckboxState.Partial;
        var all = state == MultiCheckboxState.On;
        if (listed.Count > 0 && Box(new Rect(rect.x + 4f, rect.y + 4f, 16f, 16f), ref all, state == MultiCheckboxState.Partial))
        {
            foreach (var row in listed)
                Tick(row, all);
        }

        rect.xMin += 28f;
        Heading(ref rect, LabelWidth, Column.Label, "Ordo_AllowedThings_ColumnStorage");
        Heading(ref rect, PriorityWidth, Column.Priority, "Priority");
        Heading(ref rect, FillWidth, Column.Fill, "Ordo_AllowedThings_ColumnFill");
        Heading(ref rect, PresetWidth, Column.Preset, "Ordo_AllowedThings_ColumnPreset");
        Heading(ref rect, rect.width, Column.Accepts, "Ordo_AllowedThings_ColumnAccepts");
    }

    private void Heading(
        ref Rect rect,
        float width,
        Column column,
        string key
    )
    {
        var cell = Take(ref rect, width);
        Widgets.DrawHighlightIfMouseover(cell);
        string label = key.Translate();
        using (new TextBlock(TextAnchor.MiddleLeft, sortBy == column ? Color.white : Color.gray))
            Widgets.Label(cell, label);
        if (sortBy == column)
        {
            var icon = new Rect(cell.x + Text.CalcSize(label).x + 4f, cell.y + 6f, 12f, 12f);
            GUI.DrawTexture(icon, descending ? TexButton.ReorderUp : TexButton.ReorderDown);
        }

        if (!Widgets.ButtonInvisible(cell))
            return;
        descending = sortBy == column && !descending;
        sortBy = column;
        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
    }

    private static Rect Take(
        ref Rect rect,
        float width
    )
    {
        var cell = new Rect(rect.x, rect.y, Mathf.Min(width, rect.width) - Gap, rect.height);
        rect.xMin = Mathf.Min(rect.x + width, rect.xMax);
        return cell;
    }

    private void Tick(
        Row row,
        bool on
    )
    {
        if (on)
            ticked.Add(row.Storage.Settings);
        else
            ticked.Remove(row.Storage.Settings);
    }

    // Empty when off: the game's red cross would look like "not allowed". Returns whether it changed.
    private static bool Box(
        Rect rect,
        ref bool on,
        bool partial
    )
    {
        Widgets.DrawBoxSolidWithOutline(rect, new Color(0.1f, 0.1f, 0.1f), Color.gray);
        if (on || partial)
            GUI.DrawTexture(rect, partial ? Widgets.CheckboxPartialTex : Widgets.CheckboxOnTex);
        var before = on;
        Widgets.ToggleInvisibleDraggable(rect.ExpandedBy(4f), ref on, doMouseoverSound: true, paintable: true);
        return on != before;
    }

    private void DrawRow(
        Rect rect,
        Row row,
        int index
    )
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(rect);
        Widgets.DrawHighlightIfMouseover(rect);
        // Not counted yet: the first look at a long list takes a moment
        var counted = row.Accepts != null;

        var on = ticked.Contains(row.Storage.Settings);
        if (Box(new Rect(rect.x + 4f, rect.y + 6f, 16f, 16f), ref on, false))
            Tick(row, on);
        rect.xMin += 28f;

        var cell = Take(ref rect, LabelWidth);
        var note = string.Join(", ", new[]
        {
            row.Level, row.Storage.Parents.Count > 1 ? "Ordo_AllowedThings_Shelves".Translate(row.Storage.Parents.Count).ToString() : null
        }.Where(part => part != null));
        using (new TextBlock(TextAnchor.MiddleRight, Color.gray))
            Widgets.Label(cell, note);
        using (new TextBlock(TextAnchor.MiddleLeft, Color.white))
            Widgets.Label(cell, row.Label.Truncate(cell.width - Text.CalcSize(note).x - 4f));
        TooltipHandler.TipRegion(cell, row.Label + "\n\n" + "Ordo_AllowedThings_JumpTip".Translate());
        if (Widgets.ButtonInvisible(cell))
            row.Storage.JumpTo();

        cell = Take(ref rect, PriorityWidth);
        if (Widgets.ButtonText(cell.ContractedBy(0f, 2f), row.Storage.Settings.Priority.Label().CapitalizeFirst(), false))
            Find.WindowStack.Add(new FloatMenu(PriorityOptions(new List<Row> { row })));

        cell = Take(ref rect, FillWidth);
        if (counted)
            DrawFill(cell.ContractedBy(0f, 5f), row);

        cell = Take(ref rect, PresetWidth);
        string preset = row.Preset?.Name ?? "-";
        if (row.Differs)
            TooltipHandler.TipRegion(cell, "Ordo_AllowedThings_Differs".Translate(preset));
        if (counted && Widgets.ButtonText(cell.ContractedBy(0f, 2f), preset.Truncate(cell.width - 10f), false, true,
                row.Differs ? ItemList.NotAllowedColor : row.Preset == null ? Color.gray : Color.white))
            Find.WindowStack.Add(new FloatMenu(PresetOptions(new List<Row> { row }, true)));

        cell = rect;
        if (!counted)
            return;
        TooltipHandler.TipRegion(cell, row.Accepts);
        if (row.NotAllowed > 0)
        {
            string marked = "Ordo_AllowedThings_NotAllowedCount".Translate(row.NotAllowed);
            var mark = cell.RightPartPixels(Text.CalcSize(marked).x + 4f);
            cell.xMax = mark.xMin - Gap;
            using (new TextBlock(TextAnchor.MiddleRight, ItemList.NotAllowedColor))
                Widgets.Label(mark, marked);
            TooltipHandler.TipRegionByKey(mark, "Ordo_AllowedThings_StoredTip");
        }

        using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
            Widgets.Label(cell, row.Accepts.Truncate(cell.width));
    }

    private static readonly Color BarColor = new(0.25f, 0.36f, 0.25f);
    private static readonly Color FullColor = new(0.42f, 0.3f, 0.14f);

    private static void DrawFill(
        Rect rect,
        Row row
    )
    {
        var part = row.Room == 0 ? 0f : Mathf.Clamp01((float)row.Used / row.Room);
        Widgets.DrawBoxSolid(rect, new Color(0.1f, 0.1f, 0.1f));
        Widgets.DrawBoxSolid(rect.LeftPart(part), part >= 1f ? FullColor : BarColor);
        using (new TextBlock(TextAnchor.MiddleCenter, Color.white))
            Widgets.Label(rect.ExpandedBy(0f, 4f), $"{row.Used}/{row.Room}");
        TooltipHandler.TipRegion(rect, "Ordo_AllowedThings_FillTip".Translate(row.Used, row.Room));
    }

    private void DrawWithoutStorage(
        Rect rect
    )
    {
        withoutStorage.RemoveAll(thing => !thing.Spawned);
        if (withoutStorage.Count == 0)
        {
            using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
                Widgets.Label(rect, "Ordo_AllowedThings_NoStorageForNone".Translate());
            return;
        }

        // The corner is the handle that resizes the window
        rect.xMax -= 20f;
        string next = "Ordo_AllowedThings_ShowNext".Translate();
        var button = rect.RightPartPixels(Text.CalcSize(next).x + 16f);
        if (Widgets.ButtonText(button, next))
            CameraJumper.TryJumpAndSelect(withoutStorage[shown++ % withoutStorage.Count]);

        rect.xMax = button.xMin - Gap;
        var counts = withoutStorage.GroupBy(thing => thing.GetInnerIfMinified().def)
            .Select(group => $"{group.Key.LabelCap} x{group.Sum(thing => thing.stackCount)}").OrderBy(label => label).ToList();
        string line = "Ordo_AllowedThings_NoStorageFor".Translate(string.Join(", ", counts));
        using (new TextBlock(TextAnchor.MiddleLeft, ItemList.NotAllowedColor))
            Widgets.Label(rect, line.Truncate(rect.width));
        TooltipHandler.TipRegion(rect, "Ordo_AllowedThings_NoStorageTip".Translate() + "\n\n" + string.Join("\n", counts.Take(30)));
    }
}

/// <summary>The small button at the end of the bottom bar. Its key is set in the game's keyboard options.</summary>
public sealed class MainButtonWorker_StorageOverview : MainButtonWorker
{
    public override void Activate()
    {
        if (!Find.WindowStack.TryRemove(typeof(Dialog_StorageOverview)))
            Dialog_StorageOverview.Open();
    }
}
