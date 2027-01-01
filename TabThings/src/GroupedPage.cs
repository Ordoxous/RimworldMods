using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.NatureTab;

// A column whose cells can also show an item of an open group
public sealed class GroupedColumn<TGroup, TItem> : Column<TGroup>
{
    // How an open group's items sort while this column is the sort; without it they keep the default item order
    public Func<TItem, float> itemSortValue;

    // Null leaves the cell empty on item rows
    public Action<Rect, TItem> drawItem;
}

// A table whose rows are groups, each of which opens to show its items in rows below it, drawn in the same columns
public abstract class GroupedPage<TGroup, TItem> : TablePage<TGroup>
    where TGroup : class
    where TItem : class
{
    // Room on the left for a group's open/close arrow; item rows draw their first cell indented by this much again
    private const float ArrowGutter = 24f;
    private const int MaxRows = 18;

    // Open groups by key, kept while the game runs so a refresh or reopening the tab leaves them open
    private readonly HashSet<object> open = new();

    // The hovered item, or null when the mouse is over its group's row
    private TItem hoveredItem;

    protected override float Gutter => ArrowGutter;
    public override bool UsesPlaceFilters => false;

    // Each group, and each item of an open group
    protected override int RowCount => rows.Sum(g => 1 + (IsOpen(g) ? Items(g).Count() : 0));
    protected override int MaxRowsShown => MaxRows;

    protected abstract object Key(TGroup group);

    protected abstract IEnumerable<TItem> Items(TGroup group);

    // The order of a group's items when the sort column has none for them, and for ties
    protected abstract IComparable ItemOrder(TItem item);

    protected abstract string OpenTipKey { get; }
    protected abstract string CloseTipKey { get; }

    // The item is null while a group's row is hovered
    protected abstract void DrawHighlight(
        TGroup group,
        TItem item,
        Map map);

    protected sealed override void DrawHighlight(
        TGroup group,
        Map map) =>
        DrawHighlight(group, hoveredItem, map);

    public bool IsOpen(TGroup group) => open.Contains(Key(group));

    public void SetOpen(
        TGroup group,
        bool value)
    {
        if (value)
            open.Add(Key(group));
        else
            open.Remove(Key(group));
    }

    public void OpenAll(bool value)
    {
        if (!value)
        {
            open.Clear();
            return;
        }
        foreach (TGroup group in rows)
            open.Add(Key(group));
    }

    public override void Clear()
    {
        base.Clear();
        hoveredItem = null;
    }

    protected override void DrawRows(
        Rect outRect,
        List<TGroup> shown)
    {
        // The rows to draw: each group, then its items if it's open
        var lines = new List<(TGroup group, TItem item)>();
        foreach (TGroup group in shown)
        {
            lines.Add((group, null));
            if (IsOpen(group))
                lines.AddRange(SortedItems(group).Select(item => (group, item)));
        }

        // Rows scrolled out of view still have rects, so only a mouse inside the list can hover one
        bool mouseInList = Mouse.IsOver(outRect);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, lines.Count * RowHeight);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        int firstVisible = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
        int lastVisible = Mathf.Min(lines.Count - 1, Mathf.CeilToInt((scroll.y + outRect.height) / RowHeight));
        int groupIndex = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            (TGroup group, TItem item) = lines[i];
            if (item == null)
                groupIndex++;
            // Only rows in view are drawn, since a big colony's open groups can make thousands
            if (i < firstVisible || i > lastVisible)
                continue;
            var rowRect = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
            if (item != null)
                Widgets.DrawBoxSolid(rowRect, new Color(0f, 0f, 0f, 0.15f));
            else if (groupIndex % 2 == 1)
                Widgets.DrawLightHighlight(rowRect);
            if (mouseInList && Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
                Hover(group);
                hoveredItem = item;
            }
            if (item == null)
                DoGroupRow(rowRect, group);
            else
                DoItemRow(rowRect, item);
        }
        Widgets.EndScrollView();
    }

    private IEnumerable<TItem> SortedItems(TGroup group)
    {
        Func<TItem, float> value = (SortBy as GroupedColumn<TGroup, TItem>)?.itemSortValue;
        if (value == null)
            return Items(group).OrderBy(ItemOrder);
        return (SortDescending ? Items(group).OrderByDescending(value) : Items(group).OrderBy(value)).ThenBy(ItemOrder);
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
        TooltipHandler.TipRegion(arrow, (isOpen ? CloseTipKey : OpenTipKey).Translate());
        DoRow(rect, group);
    }

    private void DoItemRow(
        Rect rect,
        TItem item)
    {
        float x = rect.x + Gutter;
        for (int i = 0; i < Columns.Count; i++)
        {
            Column<TGroup> column = Columns[i];
            Text.Anchor = column.leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            // The first cell is indented, so items read as under their group
            float indent = i == 0 ? Gutter : 0f;
            (column as GroupedColumn<TGroup, TItem>)?.drawItem?.Invoke(new Rect(x + indent, rect.y, column.width - indent, rect.height), item);
            x += column.width;
        }
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }
}
