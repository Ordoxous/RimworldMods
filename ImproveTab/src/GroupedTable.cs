using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.ImproveTab;

// One column of a grouped table: its header, width, how it sorts, and how it draws a group's cell and an item's
public sealed class Column<TGroup, TItem>
{
    // Null for a column without a header, such as the row's buttons
    public string labelKey;
    public string tipKey;
    public float width;

    // Space before the header label, to line it up with the row's text after an icon
    public float headerIndent;
    public bool leftAligned;

    // Draws under the header's label, which then sits in the top half, such as labels for parts of the cell
    public Action<Rect> drawUnderHeader;

    // Groups sort by a number, or else by text; a column with neither doesn't sort
    public Func<TGroup, float> sortValue;
    public Func<TGroup, string> sortText;

    // How an open group's items sort while this column is the sort; without it they keep the default item order
    public Func<TItem, float> itemSortValue;

    // Most first, rather than least or A to Z first, when the column is first clicked
    public bool descendingFirst;
    public Action<Rect, TGroup> draw;

    // Null leaves the cell empty on item rows
    public Action<Rect, TItem> drawItem;

    public bool Sortable => sortValue != null || sortText != null;
}

// A sortable table of groups, each of which opens to show its items in rows below it, drawn in the same columns. This is
// Nature Tab's TablePage with groups added. It's a copy rather than shared code: Nature Tab's scenarios name its table
// types, so shared ones would have to be public, and BridgeTools, which references every mod, would then see two of
// each.
public sealed class GroupedTable<TGroup, TItem>
    where TGroup : class
    where TItem : class
{
    public const float RowHeight = 30f;
    // Room for two lines, for a column with labels under its header
    public const float HeaderHeight = 40f;
    public const float IconSize = 24f;

    // Room on the left for a group's open/close arrow; item rows draw their first cell indented by this much again
    public const float Gutter = 24f;

    private readonly List<Column<TGroup, TItem>> columns;
    private readonly Func<TGroup, object> key;
    private readonly Func<TGroup, IEnumerable<TItem>> items;
    private readonly Func<TGroup, string> label;
    private readonly Func<TItem, IComparable> itemOrder;
    private readonly string noneKey;

    private List<TGroup> groups = new();
    private Vector2 scroll;
    private Column<TGroup, TItem> sortBy;
    private bool sortDescending;
    private readonly int defaultSortColumn;
    private readonly bool defaultSortDescending;

    // Open groups by key, kept while the game runs so a refresh or reopening the tab leaves them open
    private readonly HashSet<object> open = new();

    // Hovered row, kept by frame for the map highlight drawn in the update loop: a group, or an item and its group
    private TGroup hoveredGroup;
    private TItem hoveredItem;
    private int hoveredFrame = -1;

    public GroupedTable(
        List<Column<TGroup, TItem>> columns,
        Func<TGroup, object> key,
        Func<TGroup, IEnumerable<TItem>> items,
        Func<TGroup, string> label,
        Func<TItem, IComparable> itemOrder,
        string noneKey,
        int defaultSortColumn = -1,
        bool defaultSortDescending = false)
    {
        this.columns = columns;
        this.key = key;
        this.items = items;
        this.label = label;
        this.itemOrder = itemOrder;
        this.noneKey = noneKey;
        this.defaultSortColumn = defaultSortColumn;
        this.defaultSortDescending = defaultSortDescending;
        ResetSort();
    }

    public List<Column<TGroup, TItem>> Columns => columns;
    public IReadOnlyList<TGroup> Groups => groups;
    public float Width => Gutter + columns.Sum(c => c.width);

    // Rows the table would like to show: each group, and each item of an open group
    public int RowCount => groups.Sum(g => 1 + (IsOpen(g) ? items(g).Count() : 0));

    public bool IsOpen(TGroup group) => open.Contains(key(group));

    public void SetOpen(
        TGroup group,
        bool value)
    {
        if (value)
            open.Add(key(group));
        else
            open.Remove(key(group));
    }

    public void OpenAll(bool value)
    {
        if (!value)
        {
            open.Clear();
            return;
        }
        foreach (TGroup group in groups)
            open.Add(key(group));
    }

    public void SetGroups(List<TGroup> value)
    {
        groups = value;
        Sort();
    }

    public void Clear()
    {
        groups = new List<TGroup>();
        hoveredGroup = null;
        hoveredItem = null;
    }

    public void ResetSort()
    {
        sortBy = defaultSortColumn >= 0 ? columns[defaultSortColumn] : null;
        sortDescending = defaultSortDescending;
        Sort();
    }

    // The column is kept by its header's key, so adding or reordering columns keeps it
    public void ExposeSort()
    {
        string sortKey = sortBy?.labelKey;
        bool descending = sortDescending;
        Scribe_Values.Look(ref sortKey, "sortBy");
        Scribe_Values.Look(ref descending, "sortDescending");
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;
        Column<TGroup, TItem> column = columns.FirstOrDefault(c => c.Sortable && c.labelKey != null && c.labelKey == sortKey);
        if (column == null)
            return;
        sortBy = column;
        sortDescending = descending;
        Sort();
    }

    // The row the mouse was over this frame or last, for the update loop's map highlight. The item is null for a group's row.
    public bool TryGetHovered(
        out TGroup group,
        out TItem item)
    {
        group = hoveredGroup;
        item = hoveredItem;
        return group != null && Time.frameCount - hoveredFrame <= 1;
    }

    // Returns whether the search hid every group
    public bool Draw(
        Rect rect,
        Func<TGroup, bool> shownFilter,
        bool searching)
    {
        DoHeader(new Rect(rect.x, rect.y, rect.width - 16f, HeaderHeight));

        var outRect = new Rect(rect.x, rect.y + HeaderHeight, rect.width, rect.height - HeaderHeight);
        List<TGroup> shown = shownFilter == null ? groups : groups.Where(shownFilter).ToList();
        if (shown.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(outRect.x, outRect.y, outRect.width, RowHeight * 2), noneKey.Translate());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return searching;
        }

        // The rows to draw: each group, then its items if it's open
        var rows = new List<(TGroup group, TItem item)>();
        foreach (TGroup group in shown)
        {
            rows.Add((group, null));
            if (IsOpen(group))
                rows.AddRange(SortedItems(group).Select(item => (group, item)));
        }

        // Rows scrolled out of view still have rects, so only a mouse inside the list can hover one
        bool mouseInList = Mouse.IsOver(outRect);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, rows.Count * RowHeight);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        int firstVisible = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
        int lastVisible = Mathf.Min(rows.Count - 1, Mathf.CeilToInt((scroll.y + outRect.height) / RowHeight));
        int groupIndex = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            (TGroup group, TItem item) = rows[i];
            if (item == null)
                groupIndex++;
            // Only rows in view are drawn, since a big colony's open groups can make thousands
            if (i < firstVisible || i > lastVisible)
                continue;
            var rowRect = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
            if (item == null)
            {
                if (groupIndex % 2 == 1)
                    Widgets.DrawLightHighlight(rowRect);
            }
            else
                Widgets.DrawBoxSolid(rowRect, new Color(0f, 0f, 0f, 0.15f));
            if (mouseInList && Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
                hoveredGroup = group;
                hoveredItem = item;
                hoveredFrame = Time.frameCount;
            }
            if (item == null)
                DoGroupRow(rowRect, group);
            else
                DoItemRow(rowRect, item);
        }
        Widgets.EndScrollView();
        return false;
    }

    private IEnumerable<TItem> SortedItems(TGroup group)
    {
        IEnumerable<TItem> list = items(group);
        if (sortBy?.itemSortValue == null)
            return list.OrderBy(itemOrder);
        return (sortDescending ? list.OrderByDescending(sortBy.itemSortValue) : list.OrderBy(sortBy.itemSortValue))
            .ThenBy(itemOrder);
    }

    private void Sort()
    {
        if (sortBy == null || !sortBy.Sortable)
        {
            groups = groups.OrderBy(label).ToList();
            return;
        }
        IOrderedEnumerable<TGroup> sorted;
        if (sortBy.sortValue != null)
            sorted = sortDescending ? groups.OrderByDescending(sortBy.sortValue) : groups.OrderBy(sortBy.sortValue);
        else
        {
            sorted = groups.OrderBy(g => string.IsNullOrEmpty(sortBy.sortText(g)));
            sorted = sortDescending ? sorted.ThenByDescending(sortBy.sortText) : sorted.ThenBy(sortBy.sortText);
        }
        groups = sorted.ThenBy(label).ToList();
    }

    private void DoHeader(Rect rect)
    {
        float x = rect.x + Gutter;
        foreach (Column<TGroup, TItem> column in columns)
        {
            var cell = new Rect(x, rect.y, column.width, rect.height);
            x += column.width;
            if (column.labelKey == null)
                continue;
            string text = column.labelKey.Translate();
            if (sortBy == column)
                text += sortDescending ? " ▼" : " ▲";
            var labelRect = new Rect(cell.x + column.headerIndent, cell.y, cell.width - column.headerIndent, cell.height);
            if (column.drawUnderHeader != null)
            {
                labelRect.height = cell.height / 2f;
                Text.Anchor = column.leftAligned ? TextAnchor.UpperLeft : TextAnchor.UpperCenter;
                Widgets.Label(labelRect, text);
                column.drawUnderHeader(new Rect(cell.x, cell.y + cell.height / 2f, cell.width, cell.height / 2f));
            }
            else
            {
                Text.Anchor = column.leftAligned ? TextAnchor.LowerLeft : TextAnchor.LowerCenter;
                Widgets.Label(labelRect, text);
            }
            if (column.tipKey != null)
                TooltipHandler.TipRegion(cell, column.tipKey.Translate());
            if (!column.Sortable)
                continue;
            Widgets.DrawHighlightIfMouseover(cell);
            if (Widgets.ButtonInvisible(cell))
            {
                if (sortBy == column)
                    sortDescending = !sortDescending;
                else
                {
                    sortBy = column;
                    sortDescending = column.descendingFirst;
                }
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                Sort();
            }
        }
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
    }

    private void DoGroupRow(
        Rect rect,
        TGroup group)
    {
        bool isOpen = IsOpen(group);
        var arrow = new Rect(rect.x + (Gutter - 18f) / 2f, rect.y + (rect.height - 18f) / 2f, 18f, 18f);
        if (Widgets.ButtonImage(arrow, isOpen ? TexButton.Collapse : TexButton.Reveal))
        {
            SetOpen(group, !isOpen);
            (isOpen ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
        }
        TooltipHandler.TipRegion(arrow, (isOpen ? "Ordo_ImproveTab_CloseGroup" : "Ordo_ImproveTab_OpenGroup").Translate());

        float x = rect.x + Gutter;
        foreach (Column<TGroup, TItem> column in columns)
        {
            Text.Anchor = column.leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            column.draw?.Invoke(new Rect(x, rect.y, column.width, rect.height), group);
            x += column.width;
        }
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DoItemRow(
        Rect rect,
        TItem item)
    {
        float x = rect.x + Gutter;
        for (int i = 0; i < columns.Count; i++)
        {
            Column<TGroup, TItem> column = columns[i];
            Text.Anchor = column.leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            // The first cell is indented, so items read as under their group
            float indent = i == 0 ? Gutter : 0f;
            column.drawItem?.Invoke(new Rect(x + indent, rect.y, column.width - indent, rect.height), item);
            x += column.width;
        }
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    // A column's cell: text in a color, with an optional tooltip
    public static void NumberCell(
        Rect rect,
        string text,
        Color color,
        string tip = null)
    {
        GUI.color = color;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
        if (tip != null)
            TooltipHandler.TipRegion(rect, tip);
    }

    public static void CountCell(
        Rect rect,
        int count,
        Color color) =>
        NumberCell(rect, count.ToString(), count > 0 ? color : Color.gray);

    // An icon and a label; clicking does the action
    public static void IconCell(
        Rect rect,
        Action<Rect> drawIcon,
        string text,
        string tip,
        Action clicked)
    {
        drawIcon(new Rect(rect.x + 2f, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize));
        var labelRect = new Rect(rect.x + IconSize + 8f, rect.y, rect.width - IconSize - 10f, rect.height);
        Widgets.Label(labelRect, text.Truncate(labelRect.width));
        Widgets.DrawHighlightIfMouseover(rect);
        TooltipHandler.TipRegion(rect, tip);
        if (Widgets.ButtonInvisible(rect))
            clicked();
    }

    // A row action button, drawn only when there's something for it to do
    public static bool ButtonCell(
        Rect rect,
        bool shown,
        string text,
        string tip)
    {
        if (!shown)
            return false;
        var button = new Rect(rect.x + 6f, rect.y + 3f, rect.width - 6f, rect.height - 6f);
        TooltipHandler.TipRegion(button, tip);
        Text.Anchor = TextAnchor.MiddleCenter;
        return Widgets.ButtonText(button, text);
    }

    // A toolbar checkbox with its label and tooltip; returns whether it changed
    public static bool Toggle(
        ref float x,
        Rect bar,
        string labelKey,
        ref bool value)
    {
        string text = labelKey.Translate();
        float width = Text.CalcSize(text).x + 34f;
        var rect = new Rect(x, bar.y, width, bar.height);
        bool before = value;
        Widgets.CheckboxLabeled(rect, text, ref value);
        TooltipHandler.TipRegion(rect, (labelKey + "Tip").Translate());
        x += width + 16f;
        return before != value;
    }
}
