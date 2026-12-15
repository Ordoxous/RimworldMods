using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.OutfitPlanner;

// The planner: outfits on the left, the apparel the colony can make in the middle, and the chosen outfit on the right
// as a grid of body part groups by layer, its items with their bill settings, and its totals. Picking an item that
// clashes with the outfit swaps it in for what it clashes with.
public class Dialog_OutfitPlanner : Window
{
    private const float OutfitsWidth = 190f;
    private const float CatalogWidth = 320f;
    private const float Gap = 10f;
    private const float RowHeight = 28f;
    private const float GridRowHeight = 20f;
    private const float GridLabelWidth = 100f;

    private static readonly Color ClashColor = new(1f, 1f, 1f, 0.45f);
    private static readonly Color CellFilled = new(0.25f, 0.45f, 0.3f, 0.6f);
    private static readonly Color CellDoubled = new(0.6f, 0.2f, 0.2f, 0.7f);
    private static readonly Color CellEmpty = new(1f, 1f, 1f, 0.05f);

    // Kept between openings, as an index so a deleted outfit can't linger
    private static int selectedIndex = -1;

    private readonly QuickSearchWidget search = new();
    private readonly Dictionary<OutfitItem, string> countBuffers = new();
    private Vector2 outfitsScroll;
    private Vector2 catalogScroll;
    private Vector2 itemsScroll;
    private BodyPartGroupDef filterGroup;
    private ApparelLayerDef filterLayer;

    private List<ThingDef> catalog;
    private (bool children, bool unresearched) catalogKey;
    private float catalogBuiltAt = -1f;

    private static readonly List<OutfitItem> NoClashes = new();
    private (List<ApparelLayerDef> layers, List<BodyPartGroupDef> groups) axes;
    private List<ThingDef> axesFor;
    private readonly Dictionary<ThingDef, List<OutfitItem>> clashes = new();
    private List<ThingDef> clashesFor;
    private string clashesKey;

    // Fits a 720p screen too
    public override Vector2 InitialSize => new(Mathf.Min(1180f, UI.screenWidth - 20f), Mathf.Min(760f, UI.screenHeight - 20f));

    private static OutfitPlannerSettings Settings => OutfitPlannerMod.Settings;

    private static Outfit Selected =>
        selectedIndex >= 0 && selectedIndex < Settings.outfits.Count ? Settings.outfits[selectedIndex] : null;

    public Dialog_OutfitPlanner()
    {
        doCloseX = true;
        draggable = true;
        resizeable = true;
        forcePause = false;
        absorbInputAroundWindow = false;
        closeOnClickedOutside = false;
        preventCameraMotion = false;
        onlyOneOfTypeAllowed = true;

        // Enter in the search box would close it
        closeOnAccept = false;
    }

    public static void Toggle()
    {
        if (Find.WindowStack.WindowOfType<Dialog_OutfitPlanner>() is { } open)
        {
            open.Close();
        }
        else
        {
            Find.WindowStack.Add(new Dialog_OutfitPlanner());
        }
    }

    public override void PostOpen()
    {
        base.PostOpen();
        if (Selected == null && Settings.outfits.Count > 0)
        {
            Select(0);
        }

        savedFingerprint = Settings.Fingerprint();
    }

    public override void PostClose()
    {
        base.PostClose();
        Settings.Write();
    }

    // Saves a second or so after anything changes, so quitting with the window open loses nothing. Changes come from
    // many places (float menus, the count fields), so it compares what would be saved instead of tracking each one.
    private string savedFingerprint;
    private float checkedAt;

    public override void WindowUpdate()
    {
        base.WindowUpdate();
        if (Time.realtimeSinceStartup - checkedAt < 1f)
        {
            return;
        }

        checkedAt = Time.realtimeSinceStartup;
        var fingerprint = Settings.Fingerprint();
        if (fingerprint != savedFingerprint)
        {
            savedFingerprint = fingerprint;
            Settings.Write();
        }
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(inRect.TopPartPixels(34f), "Ordo.OutfitPlanner.Title".Translate());
        Text.Font = GameFont.Small;
        inRect.yMin += 40f;

        var outfits = inRect.LeftPartPixels(OutfitsWidth);
        var catalogRect = new Rect(outfits.xMax + Gap, inRect.y, CatalogWidth, inRect.height);
        var outfitRect = new Rect(catalogRect.xMax + Gap, inRect.y, inRect.xMax - catalogRect.xMax - Gap, inRect.height);

        DoOutfits(outfits);
        DoCatalog(catalogRect);
        DoOutfit(outfitRect);

        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    // ---- Outfits ----

    private void DoOutfits(
        Rect rect
    )
    {
        var buttons = rect.BottomPartPixels(RowHeight * 2f + 4f);
        var list = new Rect(rect.x, rect.y, rect.width, rect.height - buttons.height - 6f);
        Widgets.DrawMenuSection(list);

        var view = new Rect(0f, 0f, list.width - 16f, Settings.outfits.Count * RowHeight);
        Widgets.BeginScrollView(list.ContractedBy(2f), ref outfitsScroll, view);
        for (var i = 0; i < Settings.outfits.Count; i++)
        {
            var outfit = Settings.outfits[i];
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight);
            if (i == selectedIndex)
            {
                Widgets.DrawHighlightSelected(row);
            }
            else
            {
                Widgets.DrawHighlightIfMouseover(row);
            }

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(row.ContractedBy(4f, 0f), outfit.name);
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = Color.gray;
            Widgets.Label(row.ContractedBy(4f, 0f), outfit.items.Count.ToString());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(row))
            {
                Select(i);
            }
        }

        Widgets.EndScrollView();

        var half = (buttons.width - 4f) / 2f;
        var topLeft = new Rect(buttons.x, buttons.y, half, RowHeight);
        var topRight = new Rect(topLeft.xMax + 4f, buttons.y, half, RowHeight);
        var bottomLeft = new Rect(buttons.x, topLeft.yMax + 4f, half, RowHeight);
        var bottomRight = new Rect(topRight.x, bottomLeft.y, half, RowHeight);

        if (Widgets.ButtonText(topLeft, "Ordo.OutfitPlanner.New".Translate()))
        {
            Add(new Outfit { name = Settings.UniqueName("Ordo.OutfitPlanner.DefaultName".Translate()) });
        }

        var selected = Selected;
        if (Widgets.ButtonText(topRight, "Ordo.OutfitPlanner.Copy".Translate(), active: selected != null) && selected != null)
        {
            Add(selected.Copy(Settings.UniqueName(selected.name)));
        }

        if (Widgets.ButtonText(bottomLeft, "Ordo.OutfitPlanner.Rename".Translate(), active: selected != null) && selected != null)
        {
            Find.WindowStack.Add(new Dialog_RenameOutfit(selected));
        }

        if (Widgets.ButtonText(bottomRight, "Ordo.OutfitPlanner.Delete".Translate(), active: selected != null) && selected != null)
        {
            void Delete(
                bool clone
            )
            {
                Settings.outfits.Remove(selected);
                Select(Mathf.Min(selectedIndex, Settings.outfits.Count - 1));
                Settings.Write();
                if (clone)
                {
                    MintMenus.RemoveTemplate(selected.name);
                }
            }

            // With an exported clone, ask whether it goes too
            Find.WindowStack.Add(MintMenus.HasTemplate(selected.name)
                ? new Dialog_MessageBox(
                    "Ordo.OutfitPlanner.ConfirmDeleteWithClone".Translate(selected.name),
                    "Ordo.OutfitPlanner.DeleteBoth".Translate(),
                    () => Delete(clone: true),
                    "Ordo.OutfitPlanner.KeepClone".Translate(),
                    () => Delete(clone: false),
                    buttonADestructive: true)
                {
                    buttonCText = "Cancel".Translate(),
                    buttonCClose = true,
                }
                : Dialog_MessageBox.CreateConfirmation(
                    "Ordo.OutfitPlanner.ConfirmDelete".Translate(selected.name),
                    () => Delete(clone: false),
                    destructive: true));
        }
    }

    private void Select(
        int index
    )
    {
        selectedIndex = index;
        filterGroup = null;
        filterLayer = null;
        countBuffers.Clear();
    }

    private void Add(
        Outfit outfit
    )
    {
        Settings.outfits.Add(outfit);
        Select(Settings.outfits.Count - 1);
        Settings.Write();
    }

    // ---- Catalog ----

    private List<ThingDef> Catalog(
        bool children
    )
    {
        // Rebuilt each second at most, so research finishing while the window's open shows up
        var key = (children, Settings.includeUnresearched);
        if (catalog == null || key != catalogKey || Time.realtimeSinceStartup - catalogBuiltAt > 1f)
        {
            catalog = ApparelCatalog.Craftable(children, Settings.includeUnresearched);
            catalogKey = key;
            catalogBuiltAt = Time.realtimeSinceStartup;
        }

        return catalog;
    }

    // The grid's columns and rows, from the catalog, rebuilt with it
    private (List<ApparelLayerDef> layers, List<BodyPartGroupDef> groups) Axes(
        bool children
    )
    {
        var listed = Catalog(children);
        if (axesFor != listed)
        {
            axes = (ApparelCatalog.Layers(listed), ApparelCatalog.Groups(listed));
            axesFor = listed;
        }

        return axes;
    }

    // What each listed piece clashes with in the outfit, rebuilt when the catalog or the outfit's items change
    private List<OutfitItem> Clashes(
        Outfit outfit,
        ThingDef thing
    )
    {
        var listed = Catalog(outfit.forChildren);
        var key = outfit.name + outfit.forChildren + string.Join(",", outfit.items.Select(i => i.thingDef));
        if (clashesFor != listed || clashesKey != key)
        {
            clashes.Clear();
            foreach (var t in listed)
            {
                var with = ApparelCatalog.ClashesWith(outfit, t);
                if (with.Count > 0)
                {
                    clashes[t] = with;
                }
            }

            clashesFor = listed;
            clashesKey = key;
        }

        return clashes.TryGetValue(thing, out var found) ? found : NoClashes;
    }

    private void DoCatalog(
        Rect rect
    )
    {
        var outfit = Selected;
        var y = rect.y;
        search.OnGUI(new Rect(rect.x, y, rect.width, 24f));
        y += 28f;

        var half = (rect.width - Gap) / 2f;
        Widgets.CheckboxLabeled(new Rect(rect.x, y, half, 24f), "Ordo.OutfitPlanner.Unresearched".Translate(), ref Settings.includeUnresearched);
        Widgets.CheckboxLabeled(new Rect(rect.x + half + Gap, y, half, 24f), "Ordo.OutfitPlanner.HideClashing".Translate(), ref Settings.hideClashing);
        y += 28f;

        if (filterGroup != null && filterLayer != null)
        {
            var filterRow = new Rect(rect.x, y, rect.width, 24f);
            Widgets.DrawBoxSolid(filterRow, CellFilled);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(filterRow.ContractedBy(4f, 0f), "Ordo.OutfitPlanner.Covering".Translate(filterGroup.LabelCap, filterLayer.label));
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonImage(filterRow.RightPartPixels(24f).ContractedBy(4f), Widgets.CheckboxOffTex))
            {
                filterGroup = null;
                filterLayer = null;
            }

            y += 28f;
        }

        var list = new Rect(rect.x, y, rect.width, rect.yMax - y);
        Widgets.DrawMenuSection(list);

        var things = Catalog(outfit?.forChildren ?? false)
            .Where(t => search.filter.Matches(t.label))
            .Where(t => filterGroup == null || ApparelCatalog.Covers(t, filterGroup, filterLayer))
            .Where(t => !Settings.hideClashing || outfit == null || Contains(outfit, t) || Clashes(outfit, t).Count == 0)
            .ToList();

        var view = new Rect(0f, 0f, list.width - 16f, things.Count * RowHeight);
        Widgets.BeginScrollView(list.ContractedBy(2f), ref catalogScroll, view);
        for (var i = 0; i < things.Count; i++)
        {
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight);
            if (row.yMax < catalogScroll.y || row.y > catalogScroll.y + list.height)
            {
                continue;
            }

            DoCatalogRow(row, things[i], outfit);
        }

        Widgets.EndScrollView();
    }

    private static bool Contains(
        Outfit outfit,
        ThingDef thing
    ) => outfit.items.Any(i => i.thingDef == thing.defName);

    private void DoCatalogRow(
        Rect row,
        ThingDef thing,
        Outfit outfit
    )
    {
        var picked = outfit != null && Contains(outfit, thing);
        var clashes = outfit == null || picked ? NoClashes : Clashes(outfit, thing);
        var researched = ApparelCatalog.Researched(thing);

        if (picked)
        {
            Widgets.DrawHighlightSelected(row);
        }
        else
        {
            Widgets.DrawHighlightIfMouseover(row);
        }

        GUI.color = clashes.Count > 0 || !researched ? ClashColor : Color.white;
        Widgets.DefIcon(row.LeftPartPixels(RowHeight).ContractedBy(2f), thing);
        var labelRect = new Rect(row.x + RowHeight + 4f, row.y, row.width - RowHeight - 4f, row.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, thing.LabelCap);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color *= Color.gray;
        Widgets.Label(labelRect.ContractedBy(4f, 0f), ApparelCatalog.LayersLabel(thing));
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;

        // Built only while hovered: the stats behind it are too slow to work out for every row every frame
        TooltipHandler.TipRegion(row, new TipSignal(() =>
        {
            var tip = new StringBuilder(ThingTip(thing, null));
            if (!researched)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.NotResearched".Translate().Colorize(ColorLibrary.RedReadable));
            }

            if (picked)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.ClickToRemove".Translate());
            }
            else if (clashes.Count > 0)
            {
                tip.Append("\n\n").Append("Ordo.OutfitPlanner.Replaces".Translate(clashes.Select(c => c.Thing.label).ToCommaList()).Colorize(ColorLibrary.Gold));
            }

            return tip.ToString();
        }, thing.shortHash ^ 0x0F1A));

        if (!Widgets.ButtonInvisible(row))
        {
            return;
        }

        if (outfit == null)
        {
            Add(outfit = new Outfit { name = Settings.UniqueName("Ordo.OutfitPlanner.DefaultName".Translate()) });
        }

        if (picked)
        {
            outfit.items.RemoveAll(i => i.thingDef == thing.defName);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        else
        {
            outfit.items.RemoveAll(i => clashes.Contains(i));
            outfit.items.Add(OutfitItem.For(thing));
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }
    }

    // What a piece covers and protects, for tooltips
    private static string ThingTip(
        ThingDef thing,
        ThingDef stuff
    )
    {
        stuff ??= thing.MadeFromStuff ? GenStuff.DefaultStuffFor(thing) : null;
        var sb = new StringBuilder();
        sb.AppendLine(thing.LabelCap.Colorize(ColoredText.TipSectionTitleColor));
        sb.AppendLine("Ordo.OutfitPlanner.Layers".Translate(ApparelCatalog.LayersLabel(thing)));
        sb.AppendLine("Ordo.OutfitPlanner.Covers".Translate(thing.apparel.GetCoveredOuterPartsString(ApparelCatalog.Body)));
        if (stuff != null)
        {
            sb.AppendLine("Ordo.OutfitPlanner.StatsFor".Translate(stuff.label));
        }

        foreach (var stat in new[] { StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat, StatDefOf.Insulation_Cold, StatDefOf.Insulation_Heat })
        {
            var value = thing.GetStatValueAbstract(stat, stuff);
            if (value != 0f)
            {
                sb.AppendLine($"  {stat.LabelCap}: {stat.ValueToString(value)}");
            }
        }

        foreach (var offset in thing.equippedStatOffsets ?? new List<StatModifier>())
        {
            sb.AppendLine($"  {offset.stat.LabelCap}: {offset.stat.ValueToString(offset.value, ToStringNumberSense.Offset)}");
        }

        return sb.ToString().TrimEndNewlines();
    }

    // ---- The outfit ----

    private void DoOutfit(
        Rect rect
    )
    {
        var outfit = Selected;
        if (outfit == null)
        {
            Widgets.DrawMenuSection(rect);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = Color.gray;
            Widgets.Label(rect.ContractedBy(20f), "Ordo.OutfitPlanner.NoOutfit".Translate());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return;
        }

        var y = rect.y;
        var header = new Rect(rect.x, y, rect.width, 30f);
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(header, outfit.name);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        if (ModsConfig.BiotechActive)
        {
            var stage = header.RightPartPixels(140f);
            var label = (outfit.forChildren ? "Ordo.OutfitPlanner.Children" : "Ordo.OutfitPlanner.Adults").Translate();
            if (Widgets.ButtonText(stage, label))
            {
                outfit.forChildren = !outfit.forChildren;
            }

            TooltipHandler.TipRegion(stage, "Ordo.OutfitPlanner.StageTip".Translate());
        }

        y += 34f;

        // The grid shows the layers and groups of everything that can be picked, so its shape stays put as items change
        var gridHeight = DoGrid(new Rect(rect.x, y, rect.width, rect.height), outfit);
        y += gridHeight + 8f;

        const float footer = 96f;
        var items = new Rect(rect.x, y, rect.width, rect.yMax - y - footer - 6f);
        DoItems(items, outfit);
        DoFooter(new Rect(rect.x, rect.yMax - footer, rect.width, footer), outfit);
    }

    // Returns the height used
    private float DoGrid(
        Rect rect,
        Outfit outfit
    )
    {
        var (layers, groups) = Axes(outfit.forChildren);
        if (layers.Count == 0 || groups.Count == 0)
        {
            return 0f;
        }

        var cellWidth = (rect.width - GridLabelWidth) / layers.Count;
        var picked = outfit.WearableItems.ToList();

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        for (var c = 0; c < layers.Count; c++)
        {
            Widgets.Label(new Rect(rect.x + GridLabelWidth + c * cellWidth, rect.y, cellWidth, GridRowHeight), layers[c].LabelCap);
        }

        for (var r = 0; r < groups.Count; r++)
        {
            var y = rect.y + (r + 1) * GridRowHeight;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x, y, GridLabelWidth, GridRowHeight), groups[r].LabelCap);
            Text.Anchor = TextAnchor.MiddleCenter;
            for (var c = 0; c < layers.Count; c++)
            {
                var cell = new Rect(rect.x + GridLabelWidth + c * cellWidth, y, cellWidth, GridRowHeight).ContractedBy(1f);
                var covering = picked.Where(i => ApparelCatalog.Covers(i.Thing, groups[r], layers[c])).ToList();
                Widgets.DrawBoxSolid(cell, covering.Count switch { 0 => CellEmpty, 1 => CellFilled, _ => CellDoubled });
                if (covering.Count > 0)
                {
                    Widgets.DefIcon(cell.LeftPartPixels(cell.height), covering[0].Thing, covering[0].StatStuff);
                    var name = new Rect(cell.x + cell.height + 2f, cell.y, cell.width - cell.height - 2f, cell.height);
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label(name, covering.Count > 1 ? $"{covering[0].Thing.label} +{covering.Count - 1}" : covering[0].Thing.label);
                    Text.Anchor = TextAnchor.MiddleCenter;
                }

                var filtering = filterGroup == groups[r] && filterLayer == layers[c];
                if (filtering)
                {
                    Widgets.DrawBox(cell, 2);
                }

                Widgets.DrawHighlightIfMouseover(cell);
                var tip = "Ordo.OutfitPlanner.CellTip".Translate(groups[r].LabelCap, layers[c].label).ToString();
                if (covering.Count > 0)
                {
                    tip += "\n" + covering.Select(i => i.Thing.LabelCap.ToString()).ToLineList("  - ");
                }

                TooltipHandler.TipRegion(cell, tip);
                if (Widgets.ButtonInvisible(cell))
                {
                    filterGroup = filtering ? null : groups[r];
                    filterLayer = filtering ? null : layers[c];
                    catalogScroll = Vector2.zero;
                }
            }
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        return (groups.Count + 1) * GridRowHeight;
    }

    private void DoItems(
        Rect rect,
        Outfit outfit
    )
    {
        Widgets.DrawMenuSection(rect);
        if (outfit.items.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = Color.gray;
            Widgets.Label(rect.ContractedBy(10f), "Ordo.OutfitPlanner.PickItems".Translate());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return;
        }

        var view = new Rect(0f, 0f, rect.width - 16f, outfit.items.Count * RowHeight);
        Widgets.BeginScrollView(rect.ContractedBy(2f), ref itemsScroll, view);
        OutfitItem remove = null;
        for (var i = 0; i < outfit.items.Count; i++)
        {
            if (DoItemRow(new Rect(0f, i * RowHeight, view.width, RowHeight), outfit.items[i], outfit))
            {
                remove = outfit.items[i];
            }
        }

        Widgets.EndScrollView();
        if (remove != null)
        {
            outfit.items.Remove(remove);
            countBuffers.Remove(remove);
        }
    }

    // Returns true when the item's remove button was clicked
    private bool DoItemRow(
        Rect row,
        OutfitItem item,
        Outfit outfit
    )
    {
        Widgets.DrawHighlightIfMouseover(row);
        var thing = item.Thing;
        var x = row.xMax;

        var removeRect = new Rect(x - 24f, row.y + 2f, 24f, 24f);
        x = removeRect.x - 4f;
        var removed = Widgets.ButtonImage(removeRect.ContractedBy(2f), TexButton.Delete);
        TooltipHandler.TipRegion(removeRect, "Ordo.OutfitPlanner.Remove".Translate());

        // An item that can't be made for this outfit says why instead of showing its bill settings; it's kept, so a
        // mod coming back or switching adults and children back restores it
        var problem = item.Problem(outfit);
        if (problem != null)
        {
            var textX = row.x + 4f;
            if (thing != null)
            {
                GUI.color = ClashColor;
                Widgets.DefIcon(new Rect(row.x, row.y, RowHeight, RowHeight).ContractedBy(2f), thing);
                GUI.color = Color.white;
                textX = row.x + RowHeight + 4f;
            }

            var text = new Rect(textX, row.y, x - textX, row.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            var name = thing?.LabelCap.ToString() ?? item.thingDef;
            Widgets.Label(text, $"{name}: {problem.Translate().Colorize(ColorLibrary.RedReadable)}");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return removed;
        }

        // Count
        var mode = item.RepeatMode;
        var countRect = new Rect(x - 50f, row.y + 2f, 50f, 24f);
        x = countRect.x - 4f;
        if (mode != BillRepeatModeDefOf.Forever)
        {
            countBuffers.TryGetValue(item, out var buffer);
            Widgets.TextFieldNumeric(countRect, ref item.count, ref buffer, 0f, 99999f);
            countBuffers[item] = buffer;
            TooltipHandler.TipRegion(countRect, "Ordo.OutfitPlanner.CountTip".Translate());
        }

        // Repeat mode
        var modeRect = new Rect(x - 160f, row.y + 2f, 160f, 24f);
        x = modeRect.x - 4f;
        if (Widgets.ButtonText(modeRect, mode.LabelCap.Truncate(modeRect.width - 8f)))
        {
            Find.WindowStack.Add(new FloatMenu(DefDatabase<BillRepeatModeDef>.AllDefs
                .OrderBy(m => m.listOrder)
                .Select(m => new FloatMenuOption(m.LabelCap, () =>
                {
                    item.repeatModeDef = m.defName;
                    item.count = OutfitItem.DefaultCount(m);
                    countBuffers.Remove(item);
                }))
                .ToList()));
        }

        // Recipe, by its bench, when more than one makes it
        var recipe = item.Recipe;
        var recipes = ApparelCatalog.RecipesFor(thing);
        var benchRect = new Rect(x - 120f, row.y + 2f, 120f, 24f);
        x = benchRect.x - 4f;
        if (recipes.Count > 1)
        {
            if (Widgets.ButtonText(benchRect, ApparelCatalog.BenchLabel(recipe).Truncate(benchRect.width - 8f)))
            {
                Find.WindowStack.Add(new FloatMenu(recipes
                    .Select(r => new FloatMenuOption($"{ApparelCatalog.BenchLabel(r)}: {r.LabelCap}", () => item.recipeDef = r.defName))
                    .ToList()));
            }
        }
        else
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = Color.gray;
            Widgets.Label(benchRect, ApparelCatalog.BenchLabel(recipe).Truncate(benchRect.width));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        TooltipHandler.TipRegion(benchRect, "Ordo.OutfitPlanner.BenchTip".Translate() + "\n" + ApparelCatalog.BenchesList(recipe));

        // Material
        var stuffRect = new Rect(x - 100f, row.y + 2f, 100f, 24f);
        x = stuffRect.x - 4f;
        if (thing.MadeFromStuff)
        {
            var stuff = item.Stuff;
            if (Widgets.ButtonText(stuffRect, (stuff?.LabelCap ?? "Ordo.OutfitPlanner.AnyStuff".Translate()).Truncate(stuffRect.width - 8f)))
            {
                var options = new List<FloatMenuOption>
                {
                    new("Ordo.OutfitPlanner.AnyStuff".Translate(), () => item.stuffDef = null),
                };
                options.AddRange(ApparelCatalog.Stuffs(thing, recipe)
                    .Select(s => new FloatMenuOption(s.LabelCap, () => item.stuffDef = s.defName, s)));
                Find.WindowStack.Add(new FloatMenu(options));
            }

            TooltipHandler.TipRegion(stuffRect, "Ordo.OutfitPlanner.StuffTip".Translate());
        }

        // Icon, info card and label
        Widgets.DefIcon(new Rect(row.x, row.y, RowHeight, RowHeight).ContractedBy(2f), thing, item.StatStuff);
        Widgets.InfoCardButton(row.x + RowHeight + 2f, row.y + 2f, thing, item.StatStuff);
        var labelRect = new Rect(row.x + RowHeight + 30f, row.y, x - row.x - RowHeight - 30f, row.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, thing.LabelCap.Truncate(labelRect.width));
        Text.Anchor = TextAnchor.UpperLeft;
        var stuffForTip = item.StatStuff;
        TooltipHandler.TipRegion(labelRect, new TipSignal(() => ThingTip(thing, stuffForTip), thing.shortHash ^ 0x2B7C));

        return removed;
    }

    private void DoFooter(
        Rect rect,
        Outfit outfit
    )
    {
        var items = outfit.UsableItems.ToList();

        // Totals: insulation adds up across worn apparel, and so do equipped offsets. Armor is per body part, so it's
        // in each item's tooltip instead.
        var lines = new List<string>();
        var cold = items.Sum(i => i.Thing.GetStatValueAbstract(StatDefOf.Insulation_Cold, i.StatStuff));
        var heat = items.Sum(i => i.Thing.GetStatValueAbstract(StatDefOf.Insulation_Heat, i.StatStuff));
        var offsets = items
            .SelectMany(i => i.Thing.equippedStatOffsets ?? new List<StatModifier>())
            .GroupBy(m => m.stat)
            .Select(g => $"{g.Key.LabelCap} {g.Key.ValueToString(g.Sum(m => m.value), ToStringNumberSense.Offset)}")
            .ToList();
        var insulation = "Ordo.OutfitPlanner.Insulation".Translate(
            StatDefOf.Insulation_Cold.ValueToString(cold), StatDefOf.Insulation_Heat.ValueToString(heat)).ToString();
        lines.Add(offsets.Count > 0 ? insulation + "   " + offsets.ToCommaList() : insulation);

        var costs = new Dictionary<ThingDef, int>();
        var work = 0f;
        foreach (var item in items)
        {
            foreach (var cost in item.Thing.CostListAdjusted(item.StatStuff, errorOnNullStuff: false))
            {
                costs.TryGetValue(cost.thingDef, out var have);
                costs[cost.thingDef] = have + cost.count;
            }

            work += item.Recipe?.WorkAmountTotal(null) ?? 0f;
        }

        var unusable = outfit.items.Count - items.Count;
        if (unusable > 0)
        {
            lines.Add("Ordo.OutfitPlanner.LeftOut".Translate(unusable).Colorize(ColorLibrary.RedReadable));
        }

        if (items.Count > 0)
        {
            lines.Add("Ordo.OutfitPlanner.CostOfOne".Translate(
                costs.Select(c => $"{c.Value} {c.Key.label}").ToCommaList(),
                work.ToStringWorkAmount()));
        }

        Text.Font = GameFont.Tiny;
        var text = new Rect(rect.x, rect.y, rect.width, rect.height - RowHeight - 6f);
        Widgets.Label(text, lines.ToLineList());
        Text.Font = GameFont.Small;

        // Export
        var buttons = rect.BottomPartPixels(RowHeight);
        var width = (buttons.width - Gap) / 2f;
        var export = new Rect(buttons.x, buttons.y, width, RowHeight);
        var add = new Rect(export.xMax + Gap, buttons.y, width, RowHeight);

        if (MintMenus.Active)
        {
            var label = (MintMenus.HasTemplate(outfit.name) ? "Ordo.OutfitPlanner.UpdateClone" : "Ordo.OutfitPlanner.ExportClone").Translate();
            if (Widgets.ButtonText(export, label, active: items.Count > 0) && items.Count > 0)
            {
                var count = MintMenus.Export(outfit);
                Settings.Write();
                Messages.Message("Ordo.OutfitPlanner.Exported".Translate(outfit.name, count), MessageTypeDefOf.TaskCompletion, historical: false);
            }

            TooltipHandler.TipRegion(export, "Ordo.OutfitPlanner.ExportTip".Translate());
        }

        if (Widgets.ButtonText(add, "Ordo.OutfitPlanner.AddToBench".Translate(), active: items.Count > 0 && Find.CurrentMap != null) && items.Count > 0)
        {
            Find.WindowStack.Add(new FloatMenu(BenchOptions(outfit)));
        }

        TooltipHandler.TipRegion(add, "Ordo.OutfitPlanner.AddToBenchTip".Translate());
    }

    private static List<FloatMenuOption> BenchOptions(
        Outfit outfit
    )
    {
        var options = Find.CurrentMap.listerBuildings.allBuildingsColonist
            .OfType<Building_WorkTable>()
            .Select(b => (bench: b, missing: OutfitBills.MissingAt(outfit, b).Count))
            .Where(b => b.missing > 0)
            .OrderBy(b => b.bench.def.label)
            .Select(b => new FloatMenuOption(
                "Ordo.OutfitPlanner.BenchOption".Translate(b.bench.LabelCap, b.missing),
                () =>
                {
                    var added = OutfitBills.AddTo(outfit, b.bench);
                    Messages.Message("Ordo.OutfitPlanner.Added".Translate(added, b.bench.LabelCap), b.bench, MessageTypeDefOf.TaskCompletion, historical: false);
                },
                b.bench.def)
            {
                mouseoverGuiAction = _ => TargetHighlighter.Highlight(b.bench, arrow: true, colonistBar: false),
            })
            .ToList();

        if (options.Count == 0)
        {
            options.Add(new FloatMenuOption("Ordo.OutfitPlanner.NoBench".Translate(), null));
        }

        return options;
    }
}

public class Dialog_RenameOutfit : Dialog_Rename<Outfit>
{
    public Dialog_RenameOutfit(
        Outfit renaming
    ) : base(renaming)
    {
        oldName = renaming.name;
    }

    private readonly string oldName;

    // Names stay unique: an exported Mint clone is found by its outfit's name
    // Public only because the game assembly is publicized for compiling; the runtime allows widening an override
    public override AcceptanceReport NameIsValid(
        string name
    )
    {
        var result = base.NameIsValid(name);
        if (!result.Accepted)
        {
            return result;
        }

        return OutfitPlannerMod.Settings.outfits.Any(o => o != renaming && o.name == name) ? "NameIsInUse".Translate() : true;
    }

    // The exported clone takes the new name too
    public override void OnRenamed(
        string name
    )
    {
        base.OnRenamed(name);
        MintMenus.RenameTemplate(oldName, name);
        OutfitPlannerMod.Settings.Write();
    }
}
