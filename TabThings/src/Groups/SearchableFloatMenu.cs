using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.TabGroups;

// A float menu with a search box on top, for long groups. It's the window's CommonSearchWidget, which Window draws before
// the contents and which, while focused, stops every key binding (main button hotkeys included) from firing, so typing
// doesn't open tabs. The box has focus as the menu opens, Enter picks the first match, and the list is drawn below it.
public class SearchableFloatMenu : FloatMenu
{
    private const float SearchHeight = 28f;

    // As a menu option's own background and outline, so the box reads as part of the menu
    private static readonly Color SearchBackground = new ColorInt(21, 25, 29).ToColor;
    private static readonly Color SearchOutline = new(0.35f, 0.35f, 0.35f);

    private readonly List<FloatMenuOption> allOptions;
    private readonly QuickSearchWidget search = new();
    private int focusFrames = 2;

    public SearchableFloatMenu(
        List<FloatMenuOption> options
    ) : base(options)
    {
        // The base sorted them by priority; keep that order
        allOptions = this.options.ToList();
    }

    public string Filter
    {
        get => search.filter.Text;
        set
        {
            search.filter.Text = value;
            Notify_CommonSearchChanged();
        }
    }

    // The options the filter leaves, as drawn
    public IReadOnlyList<FloatMenuOption> Shown => options;

    public override QuickSearchWidget CommonSearchWidget => search;

    public override Vector2 InitialSize => base.InitialSize + new Vector2(0f, SearchHeight);

    // Window asks for the box's rect just before drawing it, so its backing is drawn here, under it
    public override Rect QuickSearchWidgetRect(
        Rect winRect,
        Rect inRect
    )
    {
        var rect = new Rect(inRect.x, inRect.y, inRect.width, SearchHeight - 1f);
        Widgets.DrawBoxSolidWithOutline(rect, SearchBackground, SearchOutline);
        return rect.ContractedBy(2f);
    }

    public override void Notify_CommonSearchChanged()
    {
        options = allOptions.Where(option => search.filter.Matches(option.Label.StripTags())).ToList();
        search.noResultsMatched = options.Count == 0;
    }

    // The first match that isn't disabled, as Enter picks it
    public FloatMenuOption FirstMatch => options.FirstOrDefault(option => !option.Disabled);

    public override void DoWindowContents(
        Rect rect
    )
    {
        // The box only exists once it has been drawn, so focus it on the first frames rather than on opening
        if (focusFrames > 0 && Event.current.type == EventType.Repaint)
        {
            search.Focus();
            focusFrames--;
        }

        if (Event.current.type == EventType.KeyDown && Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
        {
            Event.current.Use();
            var first = FirstMatch;
            first?.Chosen(givesColonistOrders, this);
            Close();
            return;
        }

        var list = new Rect(0f, SearchHeight, rect.width, rect.height - SearchHeight);
        Widgets.BeginGroup(list);
        base.DoWindowContents(list.AtZero());
        Widgets.EndGroup();
    }
}
