using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.AllowedThings;

/// <summary>
/// One place that shows a filter: its layout, and what's selected in it. Kept by the caller's
/// <see cref="ThingFilterUI.UIState"/>, which a window or tab makes once.
/// </summary>
public sealed class FilterPanel
{
    // Narrower than this, the category pane becomes a menu
    private const float WideWidth = 420f;
    private const float CategoryPaneWidth = 190f;
    private const float RowHeight = 24f;
    private const float Gap = 4f;
    private const float DefaultShare = 0.5f;
    private const float MinShare = 0.15f;
    private const float MaxShare = 0.75f;

    private static readonly bool RanchingActive = ModsConfig.IsActive("VanillaExpanded.Ranching");
    private static readonly ConditionalWeakTable<ThingFilterUI.UIState, FilterPanel> Panels = new();

    private readonly ItemList items = new();
    private readonly ConditionList conditions = new();
    private readonly StoredHere stored = new();
    private FilterModel model;
    private ThingCategoryDef selected;
    private Vector2 categoryScroll;
    private bool showBlocked;

    // While listing only what's stored but not allowed. It stays the same while they're ticked, so rows don't move away.
    private HashSet<ThingDef> only;

    // With "In stock" on, what to list. It only grows while the filter is open, so rows don't move from under the mouse.
    private HashSet<ThingDef> inStock;
    private FilterModel stockedFor;

    // The preset the storage follows, and whether it differs from it
    private FilterPreset followed;
    private bool differs;
    private int comparedAt = -1;

    // The default for new storage like the one shown, and what would change it to that
    private Compat.DefaultedStorage defaulted;
    private Compat.StorageChange fromDefault;

    // While the line above the conditions is dragged
    private bool dragging;
    private float dragStart;
    private float shareAtStart;

    public static FilterPanel For(
        ThingFilterUI.UIState state
    ) => Panels.GetValue(state, _ => new FilterPanel());

    public void Draw(
        Rect rect,
        FilterContext context
    )
    {
        if (model == null || !model.Fits(context))
        {
            if (model != null && model.Filter != context.Filter)
            {
                showBlocked = false;
                only = null;
                inStock = null;
                comparedAt = -1;
            }

            // With several trees the panel's own is one entry, which starts open
            if (model == null && context.Beside != null)
                context.Root.treeNode.SetOpen(context.OpenMask, true);
            model = new FilterModel(context);
        }

        var history = FilterHistory.For(context.Filter);
        history.Watch(Event.current.type, Input.GetMouseButton(0));
        HandleKeys(context, history);
        model.Refresh();
        stored.Update(context.Filter, model.Counted);
        context.NotAllowedHere = stored.NotAllowed;
        var node = model.Find(selected) ?? model.Root;
        var quickSearch = context.State.quickSearch;
        var search = quickSearch.filter.Text.Trim();
        if (search.Length > 0)
            only = null;
        UpdateStock(context);
        UpdateFollowed();
        items.Update(model, node, search, showBlocked, only, inStock);
        quickSearch.noResultsMatched = items.Found.Count == 0;

        Widgets.DrawMenuSection(rect);
        rect = rect.ContractedBy(4f);
        using var text = new TextBlock(GameFont.Small, TextAnchor.UpperLeft, Color.white);

        var summary = TakeTop(ref rect, RowHeight);
        // A part of the filter is listed, whatever category is selected, and the buttons change just that
        var searching = search.Length > 0 || only != null;
        var wide = rect.width >= WideWidth;
        // Without the category pane, the buttons for search results take the category menu's row, to leave the search box its width
        DrawTools(TakeTop(ref rect, RowHeight), context, searching, wide || !searching, wide);
        DrawHistory(ref summary, history);
        if (wide)
            DrawPresetsButton(ref summary);
        DrawSummary(summary);

        var allConditions = AllowedThingsMod.Settings.allConditionsScreens.Contains(context.Screen);
        if (HasConditions(context, model))
        {
            var collapsed = AllowedThingsMod.Settings.collapsedScreens.Contains(context.Screen);
            // The rest goes to the items
            var share = Share(context.Screen, rect.height);
            var conditionsHeight = collapsed ? 0f : Mathf.Clamp(rect.height * share - RowHeight, 0f, conditions.Height);
            var bottom = rect.BottomPartPixels(conditionsHeight + RowHeight + (collapsed ? 0f : Gap));
            rect.yMax = bottom.yMin - Gap;
            if (!collapsed)
                DrawDivider(new Rect(bottom.x, bottom.yMin - Gap - 1f, bottom.width, 6f), context.Screen);
            DrawConditionsHeading(TakeTop(ref bottom, RowHeight), context, allConditions, collapsed);
            if (!collapsed)
                conditions.Draw(bottom, context, model, node, allConditions);
        }

        if (model.BlockedCount > 0)
        {
            DrawBlocked(rect.BottomPartPixels(RowHeight));
            rect.yMax -= RowHeight + Gap;
        }

        if (followed != null && differs)
        {
            DrawDiffers(rect.BottomPartPixels(RowHeight));
            rect.yMax -= RowHeight + Gap;
        }

        if (defaulted != null)
        {
            DrawDefault(rect.BottomPartPixels(RowHeight));
            rect.yMax -= RowHeight + Gap;
        }

        if (stored.NotAllowed.Count > 0 || only != null)
        {
            DrawStored(rect.BottomPartPixels(RowHeight), context);
            rect.yMax -= RowHeight + Gap;
        }

        if (wide)
        {
            DrawCategories(rect.LeftPartPixels(CategoryPaneWidth), context, node, searching);
            rect.xMin += CategoryPaneWidth + 6f;
        }
        else if (searching)
        {
            DrawBulkButtons(TakeTop(ref rect, RowHeight), true);
        }
        else
        {
            DrawCategoryMenu(TakeTop(ref rect, RowHeight), context, node);
        }

        if (items.Empty)
        {
            using (new TextBlock(TextAnchor.UpperLeft, Color.gray))
                Widgets.Label(rect, !searching && inStock != null
                    ? "Ordo_AllowedThings_NoneInStock".Translate()
                    : !searching && !showBlocked && model.BlockedCount > 0
                        ? "Ordo_AllowedThings_AllHidden".Translate(model.BlockedBy())
                        : "Ordo_AllowedThings_NoResults".Translate());
        }
        else
        {
            items.Draw(rect, context, model, searching, ShowsIcons(context), heading => Select(context, heading));
        }
    }

    // In the window that has the keyboard. While the search box has it, undo is the box's own.
    private void HandleKeys(
        FilterContext context,
        FilterHistory history
    )
    {
        var pressed = Event.current;
        if (pressed.type != EventType.keyDown || !pressed.control)
            return;

        var typing = context.State.quickSearch.CurrentlyFocused();
        if (pressed.keyCode == KeyCode.F && !pressed.shift && !pressed.alt)
            context.State.quickSearch.Focus();
        else if (!typing && pressed.keyCode == KeyCode.Z && !pressed.shift)
            history.Undo();
        else if (!typing && (pressed.keyCode == KeyCode.Y || pressed.keyCode == KeyCode.Z))
            history.Redo();
        else
            return;
        model.MarkDirty();
        pressed.Use();
    }

    private void UpdateStock(
        FilterContext context
    )
    {
        if (Current.ProgramState != ProgramState.Playing || !AllowedThingsMod.Settings.stockScreens.Contains(context.Screen))
        {
            inStock = null;
            return;
        }

        if (inStock != null && stockedFor == model)
            return;
        stockedFor = model;
        inStock ??= new HashSet<ThingDef>();
        inStock.UnionWith(model.Root.All.Where(def => StockCounter.Count(def, context.Map) > 0));
    }

    private void UpdateFollowed()
    {
        if (comparedAt == model.Counted)
            return;
        comparedAt = model.Counted;
        followed = Following.PresetOf(stored.Settings);
        differs = followed != null && !followed.Snapshot.Compare(model).None;
        defaulted = Compat.StorageDefaults.SelectedWith(model.Filter);
        fromDefault = defaulted == null ? null : Compat.StorageDefaults.Compare(defaulted, defaulted.Own, model);
    }

    private void DrawDefault(
        Rect rect
    )
    {
        var same = fromDefault.None;
        if (!same && Compat.StorageDefaults.CanLoad)
        {
            string reset = "Ordo_AllowedThings_ResetToPreset".Translate();
            var button = rect.RightPartPixels(ButtonWidth(reset));
            rect.xMax = button.xMin - Gap;
            if (Mouse.IsOver(button))
                TooltipHandler.TipRegion(button, "Ordo_AllowedThings_ResetToDefaultTip".Translate(defaulted.Own.Label) + "\n\n" + fromDefault.Describe(true));
            if (Widgets.ButtonText(button, reset))
            {
                Compat.StorageDefaults.Reset(defaulted, defaulted.Own, model);
                comparedAt = -1;
            }
        }

        // A stockpile can also change another kind, or be saved as a new one
        if ((!same || defaulted.Zone != null) && Compat.StorageDefaults.CanSet)
        {
            string set = "Ordo_AllowedThings_SetDefault".Translate();
            var button = rect.RightPartPixels(ButtonWidth(set));
            rect.xMax = button.xMin - Gap;
            if (Mouse.IsOver(button))
                TooltipHandler.TipRegion(button, defaulted.Zone != null
                    ? "Ordo_AllowedThings_SetKindTip".Translate().ToString()
                    : $"{"Ordo_AllowedThings_SetDefaultTip".Translate(defaulted.Own.Label)}\n\n{fromDefault.Describe(false)}");
            if (Widgets.ButtonText(button, set))
            {
                if (defaulted.Zone != null)
                    FilterMenu.OpenKinds(defaulted, model);
                else
                    FilterMenu.UpdateDefault(defaulted, defaulted.Own, model);
                comparedAt = -1;
            }
        }

        string line = (same ? "Ordo_AllowedThings_SameAsDefault" : "Ordo_AllowedThings_DiffersFromDefault").Translate(defaulted.Own.Label);
        using (new TextBlock(TextAnchor.MiddleLeft, same ? Color.gray : ItemList.NotAllowedColor))
            Widgets.Label(rect, line.Truncate(rect.width));
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, $"{line}\n{"Ordo_AllowedThings_DefaultTip".Translate()}" +
                                           (same ? "" : $"\n\n{"Ordo_AllowedThings_SetWould".Translate()}\n{fromDefault.Describe(false)}"));
    }

    private void DrawDiffers(
        Rect rect
    )
    {
        string reset = "Ordo_AllowedThings_ResetToPreset".Translate();
        var button = rect.RightPartPixels(ButtonWidth(reset));
        TooltipHandler.TipRegion(button, "Ordo_AllowedThings_ResetTip".Translate());
        if (Widgets.ButtonText(button, reset))
        {
            FilterMenu.Apply(model, followed.Snapshot);
            comparedAt = -1;
        }

        rect.xMax = button.xMin - Gap;
        string update = "Ordo_AllowedThings_UpdatePreset".Translate();
        button = rect.RightPartPixels(ButtonWidth(update));
        if (Mouse.IsOver(button))
            TooltipHandler.TipRegion(button, "Ordo_AllowedThings_UpdateTip".Translate(Following.Followers(followed).Count - 1));
        if (Widgets.ButtonText(button, update))
        {
            Presets.Replace(followed, followed.Snapshot.UpdatedFrom(model));
            comparedAt = -1;
        }

        rect.xMax = button.xMin - Gap;
        string line = "Ordo_AllowedThings_Differs".Translate(followed.Name);
        using (new TextBlock(TextAnchor.MiddleLeft, ItemList.NotAllowedColor))
            Widgets.Label(rect, line.Truncate(rect.width));
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, line + "\n\n" + "Ordo_AllowedThings_ResetWould".Translate() + "\n" + followed.Snapshot.Compare(model).Describe());
    }

    // Read from the real mouse, which can leave the line while it's dragged
    private float Share(
        string screen,
        float height
    )
    {
        var shares = AllowedThingsMod.Settings.conditionShares;
        if (dragging && !Input.GetMouseButton(0))
        {
            dragging = false;
            AllowedThingsMod.Settings.Write();
        }
        else if (dragging)
        {
            shares[screen] = Mathf.Clamp(shareAtStart - (UI.MousePositionOnUIInverted.y - dragStart) / height, MinShare, MaxShare);
        }

        return shares.TryGetValue(screen, out var share) ? share : DefaultShare;
    }

    private void DrawDivider(
        Rect rect,
        string screen
    )
    {
        var over = dragging || Mouse.IsOver(rect);
        if (over)
            Widgets.DrawHighlight(rect);
        Widgets.DrawBoxSolid(new Rect(rect.center.x - 16f, rect.y + 2f, 32f, 2f), over ? Color.white : Color.gray);
        TooltipHandler.TipRegionByKey(rect, "Ordo_AllowedThings_DividerTip");
        if (Event.current.type != EventType.mouseDown || Event.current.button != 0 || !Mouse.IsOver(rect))
            return;

        var shares = AllowedThingsMod.Settings.conditionShares;
        if (Event.current.clickCount == 2)
        {
            if (shares.Remove(screen))
                AllowedThingsMod.Settings.Write();
        }
        else
        {
            dragging = true;
            dragStart = UI.MousePositionOnUIInverted.y;
            shareAtStart = shares.TryGetValue(screen, out var share) ? share : DefaultShare;
        }

        Event.current.Use();
    }

    private static Rect TakeTop(
        ref Rect rect,
        float height
    )
    {
        var top = rect.TopPartPixels(height);
        rect.yMin += height + Gap;
        return top;
    }

    private void Select(
        FilterContext context,
        CategoryNode node
    )
    {
        selected = node.Def;
        only = null;
        context.State.quickSearch.Reset();
        context.State.scrollPosition = Vector2.zero;
        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
    }

    private void DrawSummary(
        Rect rect
    )
    {
        string line = "Ordo_AllowedThings_Accepts".Translate(model.Summary);
        using (new TextBlock(TextAnchor.MiddleLeft, Color.white))
            Widgets.Label(rect, line.Truncate(rect.width));
        TooltipHandler.TipRegion(rect, line);
    }

    // Takes the right end of the rect
    private void DrawHistory(
        ref Rect rect,
        FilterHistory history
    )
    {
        if (HistoryButton(ref rect, TexUI.RotRightTex, "Ordo_AllowedThings_Redo", history.NextRedo))
        {
            history.Redo();
            model.MarkDirty();
        }

        if (HistoryButton(ref rect, TexUI.RotLeftTex, "Ordo_AllowedThings_Undo", history.NextUndo))
        {
            history.Undo();
            model.MarkDirty();
        }
    }

    private static bool HistoryButton(
        ref Rect rect,
        Texture2D icon,
        string label,
        FilterStep step
    )
    {
        var button = rect.RightPartPixels(RowHeight);
        rect.xMax -= RowHeight + Gap;
        if (step == null)
        {
            using (new TextBlock(new Color(1f, 1f, 1f, 0.25f)))
                GUI.DrawTexture(button.ContractedBy(3f), icon);
            return false;
        }

        // Described only when looked at
        if (Mouse.IsOver(button))
            TooltipHandler.TipRegion(button, label.Translate(step.Describe()));
        return Widgets.ButtonImage(button.ContractedBy(3f), icon);
    }

    private void DrawPresetsButton(
        ref Rect rect
    )
    {
        // The one it follows, by name
        var following = followed != null;
        string label = following ? followed.Name.Truncate(140f) : "Ordo_AllowedThings_Presets".Translate();
        if (following)
            TooltipHandler.TipRegion(rect.RightPartPixels(ButtonWidth(label)), "Ordo_AllowedThings_Follows".Translate(followed.Name));
        var button = rect.RightPartPixels(ButtonWidth(label));
        rect.xMax = button.xMin - Gap;
        if (Widgets.ButtonText(button, label))
            FilterMenu.OpenPresets(model);
    }

    private void DrawTools(
        Rect rect,
        FilterContext context,
        bool searching,
        bool bulkButtons,
        bool wide
    )
    {
        var menu = rect.RightPartPixels(RowHeight);
        if (Widgets.ButtonText(menu, "..."))
            FilterMenu.Open(model, context.Screen);

        rect.xMax = menu.xMin - Gap;
        if (CanShowIcons(context))
        {
            DrawViewToggle(rect.RightPartPixels(RowHeight), context);
            rect.xMax -= RowHeight + Gap;
        }

        // Without room for it, it's in the menu
        if (wide && Current.ProgramState == ProgramState.Playing)
            DrawStockToggle(ref rect, context);

        var buttons = rect;
        if (bulkButtons)
            rect.xMax -= ButtonWidth(AllLabel(searching)) + ButtonWidth(NoneLabel(searching)) + Gap * 2f;
        // Before the buttons, which come and go with the search: a text field with a different number of controls before it
        // loses focus, so typing would stop at the first letter
        context.State.quickSearch.OnGUI(rect);
        if (bulkButtons)
            DrawBulkButtons(buttons, searching);
    }

    private void DrawStockToggle(
        ref Rect rect,
        FilterContext context
    )
    {
        var screens = AllowedThingsMod.Settings.stockScreens;
        var stock = screens.Contains(context.Screen);
        string label = "Ordo_AllowedThings_InStock".Translate();
        var button = rect.RightPartPixels(ButtonWidth(label));
        rect.xMax = button.xMin - Gap;
        TooltipHandler.TipRegionByKey(button, "Ordo_AllowedThings_StockTip");
        if (Widgets.ButtonText(button, label, true, true, stock ? Color.white : Color.gray))
        {
            AllowedThingsMod.Set(screens, context.Screen, !stock);
            context.State.scrollPosition = Vector2.zero;
        }

        if (stock)
            Widgets.DrawBox(button);
    }

    // Vanilla Ranching Expanded lists a pen's animals under each kind, which only the list has room for
    public static bool CanShowIcons(
        FilterContext context
    ) => !RanchingActive || context.Screen != typeof(ITab_PenAnimals).FullName;

    private static bool ShowsIcons(
        FilterContext context
    ) => CanShowIcons(context) && AllowedThingsMod.Settings.iconScreens.Contains(context.Screen);

    // Shows the view it changes to
    private static void DrawViewToggle(
        Rect rect,
        FilterContext context
    )
    {
        var icons = ShowsIcons(context);
        if (Widgets.ButtonText(rect, ""))
        {
            AllowedThingsMod.Set(AllowedThingsMod.Settings.iconScreens, context.Screen, !icons);
            context.State.scrollPosition = Vector2.zero;
        }

        TooltipHandler.TipRegionByKey(rect, icons ? "Ordo_AllowedThings_ShowList" : "Ordo_AllowedThings_ShowIcons");
        var inner = rect.ContractedBy(6f);
        for (var line = 0; line < 3; line++)
        {
            var y = inner.y + 1f + line * 4f;
            if (icons)
            {
                Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 2f), Color.white);
                continue;
            }

            for (var column = 0; column < 3; column++)
                Widgets.DrawBoxSolid(new Rect(inner.x + 1f + column * 4f, y, 3f, 3f), Color.white);
        }
    }

    private static string AllLabel(
        bool searching
    ) => (searching ? "Ordo_AllowedThings_AllowResults" : "Ordo_AllowedThings_All").Translate();

    private static string NoneLabel(
        bool searching
    ) => (searching ? "Ordo_AllowedThings_ForbidResults" : "Ordo_AllowedThings_None").Translate();

    private static float ButtonWidth(
        string label
    ) => Text.CalcSize(label).x + 14f;

    // At the right end of the rect
    private void DrawBulkButtons(
        Rect rect,
        bool searching
    )
    {
        var allLabel = AllLabel(searching);
        var noneLabel = NoneLabel(searching);
        var none = rect.RightPartPixels(ButtonWidth(noneLabel));
        rect.xMax = none.xMin - Gap;
        var all = rect.RightPartPixels(ButtonWidth(allLabel));

        TooltipHandler.TipRegion(all, searching ? "Ordo_AllowedThings_ResultsTip".Translate(items.Found.Count) : "Ordo_AllowedThings_AllTip".Translate());
        TooltipHandler.TipRegion(none, searching ? "Ordo_AllowedThings_ResultsTip".Translate(items.Found.Count) : "Ordo_AllowedThings_NoneTip".Translate());
        if (Widgets.ButtonText(all, allLabel))
            SetMany(searching, true);
        if (Widgets.ButtonText(none, noneLabel))
            SetMany(searching, false);
    }

    private void SetMany(
        bool searching,
        bool allow
    )
    {
        if (searching)
            FilterEditor.SetItems(model.Filter, items.Found, allow);
        else
            FilterEditor.SetCategory(model, model.Root, allow, showBlocked);
        model.MarkDirty();
        (allow ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
    }

    // For the whole filter, not the category shown, so the bar doesn't come and go
    public static bool HasConditions(
        FilterContext context,
        FilterModel model
    ) => context.HitPoints || context.Quality || context.MentalBreak || model.ConditionsFor(model.Root).Count > 0;

    private void DrawConditionsHeading(
        Rect rect,
        FilterContext context,
        bool all,
        bool collapsed
    )
    {
        var active = ActiveConditions(context);
        string heading = active > 0 ? "Ordo_AllowedThings_ConditionsActive".Translate(active) : "Ordo_AllowedThings_Conditions".Translate();
        var toggle = new Rect(rect.x, rect.y, 22f + Text.CalcSize(heading).x, rect.height);
        Widgets.DrawHighlightIfMouseover(toggle);
        GUI.DrawTexture(new Rect(rect.x, rect.y + 3f, 18f, 18f), collapsed ? TexButton.Reveal : TexButton.Collapse);
        // Folded away, it still shows that something is limited
        using (new TextBlock(TextAnchor.MiddleLeft, collapsed && active > 0 ? Color.white : Color.gray))
            Widgets.Label(new Rect(rect.x + 20f, rect.y, rect.width - 20f, rect.height), heading);
        if (Widgets.ButtonInvisible(toggle))
        {
            AllowedThingsMod.Set(AllowedThingsMod.Settings.collapsedScreens, context.Screen, !collapsed);
            (collapsed ? SoundDefOf.TabOpen : SoundDefOf.TabClose).PlayOneShotOnCamera();
        }

        if (collapsed)
            return;
        string label = (all ? "Ordo_AllowedThings_OnlyActiveConditions" : "Ordo_AllowedThings_ShowAllConditions").Translate();
        if (Widgets.ButtonText(rect.RightPartPixels(Text.CalcSize(label).x + 14f), label))
            AllowedThingsMod.Set(AllowedThingsMod.Settings.allConditionsScreens, context.Screen, !all);
    }

    private int ActiveConditions(
        FilterContext context
    )
    {
        var filter = model.Filter;
        return model.Conditions.Count(def => !filter.Allows(def)) +
               (context.HitPoints && (filter.AllowedHitPointsPercents != FloatRange.ZeroToOne || Compat.SpoilTime.IsLimited(filter)) ? 1 : 0) +
               (context.Quality && filter.AllowedQualityLevels != QualityRange.All ? 1 : 0) +
               (context.MentalBreak && filter.AllowedMentalBreakChance != FloatRange.ZeroToOne ? 1 : 0);
    }

    private void DrawBlocked(
        Rect rect
    )
    {
        var reasons = model.BlockedBy();
        string button = (showBlocked ? "Ordo_AllowedThings_Hide" : "Ordo_AllowedThings_Show").Translate();
        var buttonRect = rect.RightPartPixels(Text.CalcSize(button).x + 14f);
        if (Widgets.ButtonText(buttonRect, button))
            showBlocked = !showBlocked;

        rect.xMax = buttonRect.xMin - Gap;
        string line = model.AcceptsNothing
            ? "Ordo_AllowedThings_BlockedAll".Translate(reasons)
            : "Ordo_AllowedThings_HiddenItems".Translate(model.BlockedCount, reasons);
        using (new TextBlock(TextAnchor.MiddleLeft, model.AcceptsNothing ? ColorLibrary.RedReadable : Color.gray))
            Widgets.Label(rect, line.Truncate(rect.width));
        TooltipHandler.TipRegion(rect, "Ordo_AllowedThings_HiddenTip".Translate(reasons));
    }

    private void DrawStored(
        Rect rect,
        FilterContext context
    )
    {
        string button = (only != null ? "Ordo_AllowedThings_Back" : "Ordo_AllowedThings_Show").Translate();
        var buttonRect = rect.RightPartPixels(ButtonWidth(button));
        if (Widgets.ButtonText(buttonRect, button))
        {
            only = only != null ? null : stored.NotAllowed.Keys.ToHashSet();
            context.State.quickSearch.Reset();
            context.State.scrollPosition = Vector2.zero;
        }

        rect.xMax = buttonRect.xMin - Gap;
        var held = stored.NotAllowed.Keys.OrderBy(def => def.label).ToList();
        string line = held.Count == 0
            ? "Ordo_AllowedThings_StoredNone".Translate()
            : "Ordo_AllowedThings_Stored".Translate(FilterSummary.Names(held));
        using (new TextBlock(TextAnchor.MiddleLeft, held.Count == 0 ? Color.gray : ItemList.NotAllowedColor))
            Widgets.Label(rect, line.Truncate(rect.width));
        if (held.Count > 0 && Mouse.IsOver(rect))
        {
            var list = string.Join("\n", held.Select(def => $"{def.LabelCap} x{stored.NotAllowed[def]}"));
            TooltipHandler.TipRegion(rect, "Ordo_AllowedThings_StoredTip".Translate() + "\n\n" + list);
        }
    }

    private static string Count(
        CategoryNode node
    ) => $"{node.Allowed}/{node.Usable}";

    // Hides a category whose items are all ruled out, unless they're shown
    private bool Listed(
        CategoryNode node
    ) => showBlocked || node.Usable > 0;

    private void DrawCategoryMenu(
        Rect rect,
        FilterContext context,
        CategoryNode node
    )
    {
        ItemList.CategoryTick(rect.RightPartPixels(RowHeight), node, model);
        rect.xMax -= RowHeight + Gap;

        var label = $"{node.Label} ({Count(node)})";
        if (!Widgets.ButtonText(rect, label.Truncate(rect.width - 10f)))
            return;

        Find.WindowStack.Add(new FloatMenu(Branch(node).Where(Listed)
            .Select(option => new FloatMenuOption(
                new string(' ', option.Depth * 3) + $"{option.Label} ({Count(option)})", () => Select(context, option)))
            .ToList()));
    }

    // The top categories, and under the one that holds the current category, the way down to it and its own children. All of
    // them would fill the screen in a modded game.
    private IEnumerable<CategoryNode> Branch(
        CategoryNode current
    )
    {
        var open = new HashSet<CategoryNode> { model.Root };
        for (var at = current; at != null; at = at.Parent)
            open.Add(at);
        return model.Root.ThisAndDescendants().Where(node => node.Parent == null || open.Contains(node.Parent));
    }

    private void DrawCategories(
        Rect rect,
        FilterContext context,
        CategoryNode current,
        bool searching
    )
    {
        var rows = new List<CategoryNode>();
        AddOpen(model.Root, context.OpenMask, rows);
        var view = new Rect(0f, 0f, rect.width - 16f, rows.Count * RowHeight);
        Widgets.BeginScrollView(rect, ref categoryScroll, view);
        try
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var y = i * RowHeight;
                if (y + RowHeight >= categoryScroll.y && y <= categoryScroll.y + rect.height)
                    DrawCategory(new Rect(0f, y, view.width, RowHeight), context, rows[i], !searching && rows[i] == current);
            }
        }
        finally
        {
            Widgets.EndScrollView();
        }
    }

    private void DrawCategory(
        Rect rect,
        FilterContext context,
        CategoryNode node,
        bool isCurrent
    )
    {
        if (isCurrent)
            Widgets.DrawHighlightSelected(rect);
        ItemList.CategoryTick(new Rect(rect.xMax - 22f, rect.y + 2f, 20f, 20f), node, model);
        rect.xMax -= 26f;

        rect.xMin += Mathf.Max(0, node.Depth - 1) * 10f;
        if (node.Parent != null && node.Children.Any(Listed))
        {
            var open = node.Def.treeNode.IsOpen(context.OpenMask);
            if (Widgets.ButtonImage(new Rect(rect.x, rect.y + 3f, 18f, 18f), open ? TexButton.Collapse : TexButton.Reveal))
            {
                node.Def.treeNode.SetOpen(context.OpenMask, !open);
                (open ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
            }
        }

        rect.xMin += 20f;
        Widgets.DrawHighlightIfMouseover(rect);
        var count = Count(node);
        var countWidth = Text.CalcSize(count).x;
        using (new TextBlock(TextAnchor.MiddleRight, Color.gray))
            Widgets.Label(rect, count);
        using (new TextBlock(TextAnchor.MiddleLeft, Color.white))
            Widgets.Label(rect, node.Label.Truncate(rect.width - countWidth - 4f));
        if (ItemList.RightClicked(rect))
            FilterMenu.OpenFor(model, node);
        TooltipHandler.TipRegionByKey(rect, "Ordo_AllowedThings_CategoryTip");
        if (Widgets.ButtonInvisible(rect))
            Select(context, node);
    }

    // The root's children always show; deeper ones follow vanilla's own open and closed state
    private void AddOpen(
        CategoryNode node,
        int openMask,
        List<CategoryNode> rows
    )
    {
        if (!Listed(node))
            return;
        rows.Add(node);
        if (node.Parent != null && !node.Def.treeNode.IsOpen(openMask))
            return;
        foreach (var child in node.Children)
            AddOpen(child, openMask, rows);
    }
}
