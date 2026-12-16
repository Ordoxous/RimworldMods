using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.OutfitPlanner;

// The right column: the selected outfit as a grid of body part groups by layer with the protection on each, its items
// with their bill settings and where they stand on the map, its totals and warnings, and the buttons that turn it into
// bills
public partial class MainTabWindow_OutfitPlanner
{
    private const float GridRowHeight = 20f;
    private const float GridLabelWidth = 100f;
    private const float ProtectionWidth = 120f;
    private const float ItemRowHeight = 56f;
    private const float ItemsHeaderHeight = 26f;

    // The grid gives way (scrolls) before the item list drops below this many rows
    private const int MinItemRows = 3;

    // The footer's text gives way (scrolls) beyond this share of the column
    private const float MaxFooterTextShare = 0.3f;

    private static readonly Color CellFilled = new(0.25f, 0.45f, 0.3f, 0.6f);
    private static readonly Color CellDoubled = new(0.6f, 0.2f, 0.2f, 0.7f);
    private static readonly Color CellEmpty = new(1f, 1f, 1f, 0.05f);

    private readonly Dictionary<OutfitItem, string> countBuffers = new();
    private Vector2 itemsScroll;
    private Vector2 gridScroll;
    private Vector2 footerScroll;

    // The footer text's height before a preview began
    private float heldFooterHeight;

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
        DoHeader(new Rect(rect.x, y, rect.width, 30f), outfit);
        y += 34f;

        // Space goes to the footer's text first (up to a share), then to the item list's first few rows, then to the
        // grid, which scrolls or folds when there isn't room for all of it, and the rest to the item list
        // Hovering a piece in the catalog shows the outfit as it would be with it: the grid, protection and footer
        var preview = Preview(outfit);
        var shown = preview?.preview ?? outfit;
        var usable = shown.UsableItems.ToList();
        var lines = FooterLines(shown, usable);
        if (preview != null && lines.Count > 0)
        {
            var with = (preview.Value.added == null ? "Ordo.OutfitPlanner.PreviewWithout" : "Ordo.OutfitPlanner.PreviewWith").Translate(hovered.label);
            lines[0] = with.Colorize(PreviewColor) + "  " + lines[0];
        }
        Text.Font = GameFont.Tiny;
        var textHeight = Text.CalcHeight(lines.ToLineList(), rect.width - 16f) + 2f;
        Text.Font = GameFont.Small;

        // While previewing, the footer keeps the height it had, so the item list doesn't jump as the mouse moves over the
        // catalog; the preview's text scrolls in it
        if (preview == null)
        {
            heldFooterHeight = textHeight;
        }

        var footerHeight = Mathf.Min(preview == null ? textHeight : heldFooterHeight, (rect.yMax - y) * MaxFooterTextShare) + RowHeight + 6f;
        var footer = new Rect(rect.x, rect.yMax - footerHeight, rect.width, footerHeight);

        var itemsMin = ItemsHeaderHeight + Mathf.Clamp(outfit.items.Count, 1, MinItemRows) * ItemRowHeight + 4f;
        var gridSpace = Mathf.Max(GridRowHeight * 4f, footer.y - 14f - y - itemsMin);
        y += DoGrid(new Rect(rect.x, y, rect.width, gridSpace), outfit, preview) + 8f;

        DoItems(new Rect(rect.x, y, rect.width, footer.y - 6f - y), outfit);
        DoFooter(footer, outfit, outfit.UsableItems.Any(), lines, textHeight);
    }

    // The name, then its buttons right after it rather than at the column's right edge, where the learning helper (top
    // right of the screen) would cover them
    private void DoHeader(
        Rect header,
        Outfit outfit
    )
    {
        const float StageWidth = 120f;
        const float CheckWidth = 170f;
        var options = OutfitRequirements.Options();
        var showCheck = options.Count > 0 || !outfit.requirementFor.NullOrEmpty();
        var buttons = (ModsConfig.BiotechActive ? StageWidth + 8f : 0f) + (showCheck ? CheckWidth + 8f : 0f);

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        var nameWidth = Mathf.Min(Text.CalcSize(outfit.name).x + 4f, header.width - buttons);
        Widgets.Label(new Rect(header.x, header.y, nameWidth, header.height), outfit.name.Truncate(nameWidth));
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        var x = header.x + nameWidth + 8f;

        if (ModsConfig.BiotechActive)
        {
            var stage = new Rect(x, header.y, StageWidth, header.height);
            x = stage.xMax + 8f;
            var label = (outfit.forChildren ? "Ordo.OutfitPlanner.Children" : "Ordo.OutfitPlanner.Adults").Translate();
            if (Widgets.ButtonText(stage, label))
            {
                outfit.forChildren = !outfit.forChildren;
            }

            TooltipHandler.TipRegion(stage, "Ordo.OutfitPlanner.StageTip".Translate());
        }

        // Which royal title's or Ideology role's apparel requirements to check the outfit against
        if (showCheck)
        {
            var check = new Rect(x, header.y, CheckWidth, header.height);
            var label = "Ordo.OutfitPlanner.CheckFor".Translate(OutfitRequirements.Label(outfit.requirementFor));
            if (Widgets.ButtonText(check, label.Truncate(check.width - 8f)))
            {
                var menu = new List<FloatMenuOption> { new(OutfitRequirements.Label(null), () => outfit.requirementFor = null) };
                menu.AddRange(options.Select(o => new FloatMenuOption(o.label, () => outfit.requirementFor = o.key)));
                Find.WindowStack.Add(new FloatMenu(menu));
            }

            TooltipHandler.TipRegion(check, "Ordo.OutfitPlanner.CheckForTip".Translate());
        }
    }

    // The grid shows the layers and groups of everything that can be picked, so its shape stays put as items change. Its
    // header row stays; the rows below scroll when they don't fit the space given, or fold away. Returns the height used.
    private float DoGrid(
        Rect rect,
        Outfit outfit,
        (Outfit preview, OutfitItem added)? preview
    )
    {
        var (layers, groups) = Axes(outfit.forChildren);
        if (layers.Count == 0 || groups.Count == 0)
        {
            return 0f;
        }

        var collapsed = Settings.gridCollapsed;
        var bodyHeight = groups.Count * GridRowHeight;
        var shownHeight = collapsed ? 0f : Mathf.Min(bodyHeight, rect.height - GridRowHeight);
        var scrolling = shownHeight < bodyHeight && !collapsed;
        var width = rect.width - (scrolling ? 16f : 0f);
        var cellWidth = (width - GridLabelWidth - ProtectionWidth) / layers.Count;
        var protectionX = width - ProtectionWidth;

        Text.Font = GameFont.Tiny;
        DoGridToggle(new Rect(rect.x, rect.y, GridLabelWidth, GridRowHeight), groups.Count);
        Text.Anchor = TextAnchor.MiddleCenter;
        for (var c = 0; c < layers.Count; c++)
        {
            DoLayerHeader(new Rect(rect.x + GridLabelWidth + c * cellWidth, rect.y, cellWidth, GridRowHeight), layers[c], layers);
        }

        var protectionHeader = new Rect(rect.x + protectionX, rect.y, ProtectionWidth, GridRowHeight);
        Widgets.Label(protectionHeader, "Ordo.OutfitPlanner.ProtectionHeader".Translate());
        TooltipHandler.TipRegion(protectionHeader, "Ordo.OutfitPlanner.ProtectionTip".Translate());

        if (!collapsed)
        {
            var body = new Rect(rect.x, rect.y + GridRowHeight, rect.width, shownHeight);
            var view = new Rect(0f, 0f, width, bodyHeight);
            Widgets.BeginScrollView(body, ref gridScroll, view, showScrollbars: scrolling);
            // With a preview, what it'd be, against what it is
            var picked = (preview?.preview ?? outfit).WearableItems.ToList();
            var before = preview != null ? outfit.WearableItems.ToList() : null;
            var added = preview?.added;
            for (var r = 0; r < groups.Count; r++)
            {
                var y = r * GridRowHeight;

                // Only the rows in sight, as each cell lists what covers it
                if (y + GridRowHeight < gridScroll.y || y > gridScroll.y + shownHeight)
                {
                    continue;
                }

                var group = groups[r];
                DoGroupLabel(new Rect(0f, y, GridLabelWidth, GridRowHeight), group);
                Text.Anchor = TextAnchor.MiddleCenter;
                for (var c = 0; c < layers.Count; c++)
                {
                    DoCell(new Rect(GridLabelWidth + c * cellWidth, y, cellWidth, GridRowHeight).ContractedBy(1f), picked, before, added, group, layers[c]);
                }

                DoProtection(new Rect(protectionX, y, ProtectionWidth, GridRowHeight), picked, before, group);
            }

            Widgets.EndScrollView();
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        return GridRowHeight + shownHeight;
    }

    // The grid's top left corner folds it away and back
    private static void DoGridToggle(
        Rect rect,
        int groups
    )
    {
        // A button, so it reads as one: its background, then the arrow and label over it
        var collapsed = Settings.gridCollapsed;
        var button = new Rect(rect.x, rect.y + 1f, rect.width - 4f, rect.height - 2f);
        var clicked = Widgets.ButtonText(button, "");
        GUI.DrawTexture(new Rect(button.x + 4f, button.y + (button.height - 12f) / 2f, 12f, 12f), collapsed ? TexButton.Reveal : TexButton.Collapse);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(button.x + 20f, button.y, button.width - 22f, button.height),
            collapsed ? "Ordo.OutfitPlanner.GridCollapsed".Translate(groups) : "Ordo.OutfitPlanner.Grid".Translate());
        TooltipHandler.TipRegion(button, "Ordo.OutfitPlanner.GridToggleTip".Translate());
        if (clicked)
        {
            Settings.gridCollapsed = !collapsed;
        }
    }

    // A column header: the layer, which lists only what goes on it when clicked
    private void DoLayerHeader(
        Rect rect,
        ApparelLayerDef layer,
        List<ApparelLayerDef> layers
    )
    {
        Widgets.Label(rect, ApparelCatalog.LayerLabel(layer, layers));
        var tip = "Ordo.OutfitPlanner.LayerTip".Translate(layer.LabelCap, layer.defName, layer.modContentPack?.Name ?? "-").ToString();
        var merged = ApparelCatalog.MergedInto(layer).Select(l => $"{l.label} ({l.defName})").ToList();
        if (merged.Count > 0)
        {
            tip += "\n" + "Ordo.OutfitPlanner.MergedLayers".Translate(merged.ToCommaList());
        }

        DoAxisButton(rect, null, layer, tip);
    }

    // A row label: the body part group, which lists only what covers it, on any layer, when clicked
    private void DoGroupLabel(
        Rect rect,
        BodyPartGroupDef group
    )
    {
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(rect, group.LabelCap);
        DoAxisButton(rect, group, null, "Ordo.OutfitPlanner.GroupTip".Translate(group.LabelCap));
    }

    // Filters the catalog to a group, a layer, or both (a cell); clicked again, lists everything
    private void DoAxisButton(
        Rect rect,
        BodyPartGroupDef group,
        ApparelLayerDef layer,
        string tip,
        System.Action rightClick = null
    )
    {
        var filtering = filterGroup == group && filterLayer == layer;
        if (filtering)
        {
            Widgets.DrawBox(rect, 2);
        }

        Widgets.DrawHighlightIfMouseover(rect);
        TooltipHandler.TipRegion(rect, tip);
        if (Widgets.ButtonInvisible(rect))
        {
            if (Event.current.button == 1)
            {
                rightClick?.Invoke();
                return;
            }

            filterGroup = filtering ? null : group;
            filterLayer = filtering ? null : layer;
            catalogScroll = Vector2.zero;
        }
    }

    // Red only when two of its pieces can't really be worn together: pieces on one layer can both reach a group
    // (a mod's "body" group, which every part is in) and still fit, by the game's rule. With a preview, the piece
    // coming in shows in blue, and what'd be left bare in faint red.
    private void DoCell(
        Rect cell,
        List<OutfitItem> picked,
        List<OutfitItem> before,
        OutfitItem added,
        BodyPartGroupDef group,
        ApparelLayerDef layer
    )
    {
        var covering = picked.Where(i => ApparelCatalog.Covers(i.Thing, group, layer)).ToList();
        var clash = covering.Any(a => covering.Any(b => ApparelCatalog.Clash(a.Thing, b.Thing)));
        var lost = before != null && covering.Count == 0 && before.Any(i => ApparelCatalog.Covers(i.Thing, group, layer));
        var color = covering.Count == 0 ? lost ? CellLost : CellEmpty
            : clash ? CellDoubled
            : added != null && covering.Contains(added) ? CellAdded
            : CellFilled;
        Widgets.DrawBoxSolid(cell, color);
        if (covering.Count > 0)
        {
            Widgets.DefIcon(cell.LeftPartPixels(cell.height), covering[0].Thing, covering[0].StatStuff);
            var name = new Rect(cell.x + cell.height + 2f, cell.y, cell.width - cell.height - 2f, cell.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(name, covering.Count > 1 ? $"{covering[0].Thing.label} +{covering.Count - 1}" : covering[0].Thing.label);
            Text.Anchor = TextAnchor.MiddleCenter;
        }

        var tip = "Ordo.OutfitPlanner.CellTip".Translate(group.LabelCap, layer.label).ToString();
        if (covering.Count > 0)
        {
            tip += "\n" + covering.Select(i => i.Thing.LabelCap.ToString()).ToLineList("  - ");
        }

        if (covering.Count > 1 && !clash)
        {
            tip += "\n" + "Ordo.OutfitPlanner.SharedCell".Translate();
        }

        // Right-clicking a filled cell finds its piece an upgrade, as clicking the item's icon does
        var piece = before == null ? covering.FirstOrDefault() : null;
        if (piece != null)
        {
            tip += "\n" + "Ordo.OutfitPlanner.CellReplaceTip".Translate(piece.Thing.label);
        }

        DoAxisButton(cell, group, layer, tip, piece == null ? null : () =>
        {
            replacing = piece;
            catalogScroll = Vector2.zero;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        });
    }

    // The share of sharp, blunt and heat damage the outfit stops on the group, on average
    private static void DoProtection(
        Rect rect,
        List<OutfitItem> picked,
        List<OutfitItem> before,
        BodyPartGroupDef group
    )
    {
        // Nothing over the group: a dash, so the covered rows stand out. With a preview, each share is green if it'd go
        // up and red if down.
        var covering = OutfitProtection.Covering(picked, group);
        var stopped = OutfitProtection.Stats.Select(s => OutfitProtection.Stopped(covering, s)).ToList();
        var was = before == null ? null : OutfitProtection.Stats.Select(s => OutfitProtection.Stopped(OutfitProtection.Covering(before, group), s)).ToList();

        string Share(
            int i
        )
        {
            var text = stopped[i].ToStringPercent("F0");
            if (was == null || Mathf.Abs(stopped[i] - was[i]) < 0.005f)
            {
                return text;
            }

            return text.Colorize(stopped[i] > was[i] ? Better : ColorLibrary.RedReadable);
        }

        var bare = covering.Count == 0 && (was == null || was.All(s => s < 0.005f));
        GUI.color = covering.Count == 0 ? Color.gray : Color.white;
        Widgets.Label(rect, bare ? "—" : string.Join(" · ", Enumerable.Range(0, stopped.Count).Select(Share)));
        GUI.color = Color.white;
        TooltipHandler.TipRegion(rect, new TipSignal(() =>
            "Ordo.OutfitPlanner.ProtectionRowTip".Translate(group.LabelCap, stopped[0].ToStringPercent("F0"), stopped[1].ToStringPercent("F0"), stopped[2].ToStringPercent("F0"))
            + (covering.Count > 0 ? "\n" + covering.Select(i => i.Thing.LabelCap.ToString()).ToLineList("  - ") : "")
            + "\n\n" + "Ordo.OutfitPlanner.ProtectionTip".Translate(), group.shortHash ^ 0x5E11));
    }

    private void DoItems(
        Rect rect,
        Outfit outfit
    )
    {
        // A header line with the undo button
        var header = rect.TopPartPixels(24f);
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.gray;
        Widgets.Label(header, "Ordo.OutfitPlanner.ItemsHeader".Translate(outfit.items.Count));
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        if (CanUndo(outfit))
        {
            var undo = header.RightPartPixels(90f);
            if (Widgets.ButtonText(undo, "Ordo.OutfitPlanner.Undo".Translate()))
            {
                Undo();
            }

            TooltipHandler.TipRegion(undo, "Ordo.OutfitPlanner.UndoTip".Translate());
        }

        rect.yMin += 26f;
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

        var status = OutfitStatus.Now;
        var view = new Rect(0f, 0f, rect.width - 16f, outfit.items.Count * ItemRowHeight);
        Widgets.BeginScrollView(rect.ContractedBy(2f), ref itemsScroll, view);
        OutfitItem remove = null;
        for (var i = 0; i < outfit.items.Count; i++)
        {
            var row = new Rect(0f, i * ItemRowHeight, view.width, ItemRowHeight);
            if (i % 2 == 1)
            {
                Widgets.DrawLightHighlight(row);
            }

            if (DoItemRow(row, outfit.items[i], outfit, status))
            {
                remove = outfit.items[i];
            }
        }

        Widgets.EndScrollView();
        if (remove != null)
        {
            RememberForUndo(outfit);
            outfit.items.Remove(remove);
            countBuffers.Remove(remove);
        }
    }

    // Two lines: the piece, with where it stands on the map, then its bill settings. Returns true when the item's remove
    // button was clicked.
    private bool DoItemRow(
        Rect row,
        OutfitItem item,
        Outfit outfit,
        OutfitStatus status
    )
    {
        var thing = item.Thing;
        var top = new Rect(row.x, row.y + 2f, row.width, 26f);
        var bottom = new Rect(row.x + RowHeight + 4f, row.y + 28f, row.width - RowHeight - 4f, 24f);

        var removeRect = new Rect(bottom.xMax - 24f, bottom.y, 24f, 24f);
        var removed = Widgets.ButtonImage(removeRect.ContractedBy(2f), TexButton.Delete);
        TooltipHandler.TipRegion(removeRect, "Ordo.OutfitPlanner.Remove".Translate());

        // An item that can't be made for this outfit says why instead of showing its bill settings; it's kept, so a
        // mod coming back or switching adults and children back restores it
        var problem = item.Problem(outfit);
        if (thing != null)
        {
            var icon = new Rect(row.x, row.y + 2f, RowHeight, RowHeight);
            if (item == replacing)
            {
                Widgets.DrawBoxSolid(row, CellAdded * new Color(1f, 1f, 1f, 0.5f));
            }

            GUI.color = problem == null ? Color.white : ClashColor;
            Widgets.DefIcon(icon.ContractedBy(2f), thing, item.StatStuff);
            GUI.color = Color.white;

            // Clicking the icon lists what could take the item's place, compared with it
            if (problem is null or OutfitItem.NoRecipe)
            {
                Widgets.DrawHighlightIfMouseover(icon);
                TooltipHandler.TipRegion(icon, (item == replacing ? "Ordo.OutfitPlanner.StopReplacingTip" : "Ordo.OutfitPlanner.ReplaceTip").Translate(thing.label));
                if (Widgets.ButtonInvisible(icon))
                {
                    replacing = item == replacing ? null : item;
                    catalogScroll = Vector2.zero;
                    SoundDefOf.Tick_High.PlayOneShotOnCamera();
                }
            }
        }

        if (problem != null)
        {
            var text = new Rect(row.x + RowHeight + 4f, top.y, row.width - RowHeight - 4f, top.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            Widgets.Label(text, thing?.LabelCap.ToString() ?? item.thingDef);
            GUI.color = Color.white;
            Widgets.Label(new Rect(bottom.x, bottom.y, removeRect.x - bottom.x - 4f, bottom.height), problem.Translate().Colorize(ColorLibrary.RedReadable));
            Text.Anchor = TextAnchor.UpperLeft;
            return removed;
        }

        var recipe = item.Recipe;
        DoItemTop(top, item, thing, recipe, status);
        DoItemSettings(new Rect(bottom.x, bottom.y, removeRect.x - bottom.x - 4f, bottom.height), outfit, item, thing, recipe);
        return removed;
    }

    // Info card, label, and on the right the bills for it on this map (their count, as the bill tab shows it) or, with
    // none, how many the colony has
    private static void DoItemTop(
        Rect top,
        OutfitItem item,
        ThingDef thing,
        RecipeDef recipe,
        OutfitStatus status
    )
    {
        Widgets.InfoCardButton(top.x + RowHeight + 2f, top.y + 1f, thing, item.StatStuff);

        var statusRect = top.RightPartPixels(Mathf.Min(220f, top.width * 0.45f));
        if (status.HasMap)
        {
            var (text, color, tip) = status.BillText(recipe);
            if (status.BillsFor(recipe).Count == 0)
            {
                text += " · " + "Ordo.OutfitPlanner.Have".Translate(status.Have(thing));
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = color;
            Widgets.Label(statusRect, text);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(statusRect, tip + "\n\n" + "Ordo.OutfitPlanner.HaveTip".Translate(status.Have(thing)));
        }

        var labelRect = new Rect(top.x + RowHeight + 30f, top.y, statusRect.x - top.x - RowHeight - 34f, top.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        var label = thing.LabelCap.ToString();
        if (CatalogSorting.GenderLabel(thing) is { } gender)
        {
            label += $" ({gender})";
        }

        Widgets.Label(labelRect, label.Truncate(labelRect.width));
        Text.Anchor = TextAnchor.UpperLeft;
        var stuff = item.StatStuff;
        var quality = item.minQuality;
        TooltipHandler.TipRegion(labelRect, new TipSignal(() => ThingTip(thing, stuff, quality), thing.shortHash ^ 0x2B7C));
    }

    // Material, bench, repeat mode, count and the details button, left to right
    private void DoItemSettings(
        Rect rect,
        Outfit outfit,
        OutfitItem item,
        ThingDef thing,
        RecipeDef recipe
    )
    {
        var x = rect.x;

        Rect Next(
            float width
        )
        {
            var r = new Rect(x, rect.y, Mathf.Min(width, rect.xMax - x), rect.height);
            x += width + 4f;
            return r;
        }

        // Material
        var stuffRect = Next(110f);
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

        // Recipe, by its bench, when more than one makes it. It takes the row's spare width, as bench names are long.
        // Quality and counting show on the row when the bench still gets its least width, else behind "...".
        var spare = rect.width - (110f + 150f + 50f) - 4 * 4f;
        var inline = spare - DetailsWidth - 4f >= 120f;
        var recipes = ApparelCatalog.RecipesFor(thing);
        var benchRect = Next(Mathf.Clamp(spare - (inline ? DetailsWidth : 24f) - 4f, 120f, 240f));
        if (recipes.Count > 1)
        {
            if (Widgets.ButtonText(benchRect, ApparelCatalog.BenchLabel(recipe, benchRect.width - 8f)))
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
            Widgets.Label(benchRect, ApparelCatalog.BenchLabel(recipe, benchRect.width));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        TooltipHandler.TipRegion(benchRect, "Ordo.OutfitPlanner.BenchTip".Translate() + "\n" + ApparelCatalog.BenchesList(recipe));

        // Repeat mode
        var mode = item.RepeatMode;
        var modeRect = Next(150f);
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

        // Count
        var countRect = Next(50f);
        if (mode != BillRepeatModeDefOf.Forever)
        {
            countBuffers.TryGetValue(item, out var buffer);
            Widgets.TextFieldNumeric(countRect, ref item.count, ref buffer, 0f, 99999f);
            countBuffers[item] = buffer;
            TooltipHandler.TipRegion(countRect, "Ordo.OutfitPlanner.CountTip".Translate());
        }

        if (inline)
        {
            DoItemDetails(Next(DetailsWidth), outfit, item);
            return;
        }

        // Details: quality, hit points, worn
        var detailsRect = Next(24f);
        if (Widgets.ButtonText(detailsRect, "..."))
        {
            Find.WindowStack.Add(new Dialog_OutfitItem(outfit, item));
        }

        TooltipHandler.TipRegion(detailsRect, "Ordo.OutfitPlanner.DetailsTip".Translate(
            item.minQuality.GetLabel(), item.minHp.ToStringPercent(), (item.countWorn ? "Yes" : "No").Translate()));
    }

    // Minimum quality, the hit points pieces count from, whether worn ones count, and giving every item the same: what
    // Dialog_OutfitItem holds, on the row
    private const float DetailsWidth = 80f + 60f + 90f + 70f + 40f + 4 * 4f;

    private static void DoItemDetails(
        Rect rect,
        Outfit outfit,
        OutfitItem item
    )
    {
        var x = rect.x;

        Rect Next(
            float width
        )
        {
            var r = new Rect(x, rect.y, width, rect.height);
            x += width + 4f;
            return r;
        }

        var qualityRect = Next(80f);
        if (Widgets.ButtonText(qualityRect, "Ordo.OutfitPlanner.MinQualityShort".Translate(item.minQuality.GetLabel().CapitalizeFirst())))
        {
            Dialog_OutfitItem.QualityMenu(item);
        }

        TooltipHandler.TipRegion(qualityRect, "Ordo.OutfitPlanner.MinQuality".Translate() + ": " + item.minQuality.GetLabel() + "\n\n"
            + "Ordo.OutfitPlanner.MinQualityTip".Translate());

        var hpLabel = Next(60f);
        var hpSlider = new Rect(hpLabel.xMax, rect.y, 90f, rect.height);
        x = hpSlider.xMax + 4f;
        Text.Anchor = TextAnchor.MiddleRight;
        Widgets.Label(hpLabel, "Ordo.OutfitPlanner.MinHpShort".Translate(item.minHp.ToStringPercent()));
        Text.Anchor = TextAnchor.UpperLeft;
        item.minHp = Widgets.HorizontalSlider(hpSlider.ContractedBy(4f, 0f), item.minHp, 0f, 1f, middleAlignment: true, roundTo: 0.05f);
        TooltipHandler.TipRegion(new Rect(hpLabel.x, rect.y, hpSlider.xMax - hpLabel.x, rect.height),
            "Ordo.OutfitPlanner.MinHp".Translate(item.minHp.ToStringPercent()) + "\n\n" + "Ordo.OutfitPlanner.MinHpTip".Translate());

        var wornRect = Next(70f);
        Widgets.CheckboxLabeled(wornRect, "Ordo.OutfitPlanner.CountWornShort".Translate(), ref item.countWorn);
        TooltipHandler.TipRegion(wornRect, "Ordo.OutfitPlanner.CountWorn".Translate() + "\n\n" + "Ordo.OutfitPlanner.CountWornTip".Translate());

        var allRect = Next(40f);
        if (Widgets.ButtonText(allRect, "Ordo.OutfitPlanner.ApplyToAllShort".Translate()))
        {
            Dialog_OutfitItem.ApplyToAll(outfit, item);
        }

        TooltipHandler.TipRegion(allRect, "Ordo.OutfitPlanner.ApplyToAll".Translate());
    }

    private void DoFooter(
        Rect rect,
        Outfit outfit,
        bool any,
        List<string> lines,
        float textHeight
    )
    {
        Text.Font = GameFont.Tiny;
        var text = new Rect(rect.x, rect.y, rect.width, rect.height - RowHeight - 6f);
        var view = new Rect(0f, 0f, text.width - 16f, textHeight);
        Widgets.BeginScrollView(text, ref footerScroll, view, showScrollbars: textHeight > text.height);
        Widgets.Label(view, lines.ToLineList());
        Widgets.EndScrollView();
        Text.Font = GameFont.Small;

        DoButtons(rect.BottomPartPixels(RowHeight), outfit, any);
    }

    // The footer's text: comfort, cost and stock, then warnings and what the ideoligions think
    private static List<string> FooterLines(
        Outfit outfit,
        List<OutfitItem> items
    )
    {
        var status = OutfitStatus.Now;
        var lines = new List<string>();

        // Comfortable temperatures: a human's range widened by the insulation, which adds up across worn apparel, and
        // the equipped offsets, which do too. Armor is per body part, so it's in the grid.
        var cold = items.Sum(i => StatDefOf.Insulation_Cold.Worker.GetValue(StatRequest.For(i.Thing, i.StatStuff, i.minQuality)));
        var heat = items.Sum(i => StatDefOf.Insulation_Heat.Worker.GetValue(StatRequest.For(i.Thing, i.StatStuff, i.minQuality)));
        var human = DefDatabase<ThingDef>.GetNamed("Human");
        var comfortable = "Ordo.OutfitPlanner.Comfortable".Translate(
            (human.GetStatValueAbstract(StatDefOf.ComfyTemperatureMin) - cold).ToStringTemperature("F0"),
            (human.GetStatValueAbstract(StatDefOf.ComfyTemperatureMax) + heat).ToStringTemperature("F0")).ToString();
        var offsets = items
            .SelectMany(i => i.Thing.equippedStatOffsets ?? new List<StatModifier>())
            .GroupBy(m => m.stat)
            .Select(g => $"{g.Key.LabelCap} {g.Key.ValueToString(g.Sum(m => m.value), ToStringNumberSense.Offset)}"
                + (OnlyForSlaves(g.Key) ? " " + "Ordo.OutfitPlanner.ForSlaves".Translate() : ""))
            .ToList();
        lines.Add(offsets.Count > 0 ? comfortable + "   " + offsets.ToCommaList() : comfortable);

        // One set's cost, and how many sets the stock covers for the colonists it's for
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

        if (items.Count > 0)
        {
            var cost = "Ordo.OutfitPlanner.CostOfOne".Translate(costs.Select(c => $"{c.Value} {c.Key.label}").ToCommaList(), work.ToStringWorkAmount()).ToString();
            var people = status.People(outfit.forChildren);
            if (status.HasMap && people > 0 && costs.Count > 0)
            {
                var sets = costs.Min(c => status.Stock(c.Key) / c.Value);
                var stock = "Ordo.OutfitPlanner.StockCovers".Translate(sets, people);
                cost += "   " + (sets >= people ? stock.ToString() : stock.Colorize(ColorLibrary.Gold));
            }

            lines.Add(cost);
        }

        // Warnings
        var unusable = outfit.items.Count - items.Count;
        if (unusable > 0)
        {
            lines.Add("Ordo.OutfitPlanner.LeftOut".Translate(unusable).Colorize(ColorLibrary.RedReadable));
        }

        if (items.Any(i => i.Thing.apparel.gender == Gender.Male) && items.Any(i => i.Thing.apparel.gender == Gender.Female))
        {
            lines.Add("Ordo.OutfitPlanner.MixedGenders".Translate().Colorize(ColorLibrary.Gold));
        }

        if (!outfit.requirementFor.NullOrEmpty())
        {
            var missing = OutfitRequirements.Missing(outfit);
            lines.Add(missing.Count == 0
                ? "Ordo.OutfitPlanner.RequirementsMet".Translate(OutfitRequirements.Label(outfit.requirementFor))
                : "Ordo.OutfitPlanner.RequirementsMissing".Translate(OutfitRequirements.Label(outfit.requirementFor), string.Join("; ", missing)).Colorize(ColorLibrary.Gold));
        }

        if (items.Count > 0 && OutfitIdeology.Active)
        {
            lines.AddRange(OutfitIdeology.Disliked(outfit).Select(l => l.Colorize(ColorLibrary.Gold)));
            lines.AddRange(OutfitIdeology.Desired(outfit));
        }

        return lines;
    }

    // Ideology's slave suppression stats, which do nothing for a free colonist
    private static bool OnlyForSlaves(
        StatDef stat
    ) => stat.defName.StartsWith("SlaveSuppression");

    private void DoButtons(
        Rect buttons,
        Outfit outfit,
        bool any
    )
    {
        var count = MintMenus.Active ? 3 : 2;
        var width = (buttons.width - Gap * (count - 1)) / count;
        var x = buttons.x;

        Rect Next()
        {
            var r = new Rect(x, buttons.y, width, RowHeight);
            x += width + Gap;
            return r;
        }

        if (MintMenus.Active)
        {
            var export = Next();
            var label = (MintMenus.HasTemplate(outfit.name) ? "Ordo.OutfitPlanner.UpdateClone" : "Ordo.OutfitPlanner.ExportClone").Translate();
            if (Widgets.ButtonText(export, label, active: any) && any)
            {
                var exported = MintMenus.Export(outfit);
                Settings.Write();
                Messages.Message("Ordo.OutfitPlanner.Exported".Translate(outfit.name, exported), MessageTypeDefOf.TaskCompletion, historical: false);
            }

            TooltipHandler.TipRegion(export, "Ordo.OutfitPlanner.ExportTip".Translate());
        }

        var hasMap = Find.CurrentMap != null;
        var add = Next();
        if (Widgets.ButtonText(add, "Ordo.OutfitPlanner.AddToBench".Translate(), active: any && hasMap) && any && hasMap)
        {
            Find.WindowStack.Add(new FloatMenu(BenchOptions(outfit)));
        }

        TooltipHandler.TipRegion(add, "Ordo.OutfitPlanner.AddToBenchTip".Translate());

        var update = Next();
        if (Widgets.ButtonText(update, "Ordo.OutfitPlanner.UpdateBills".Translate(), active: hasMap) && hasMap)
        {
            ConfirmUpdate(outfit);
        }

        TooltipHandler.TipRegion(update, "Ordo.OutfitPlanner.UpdateBillsTip".Translate());
    }

    private static void ConfirmUpdate(
        Outfit outfit
    )
    {
        var (update, remove) = OutfitBills.PlanUpdate(outfit, Settings.outfits, Find.CurrentMap);
        if (update.Count == 0 && remove.Count == 0)
        {
            Messages.Message("Ordo.OutfitPlanner.NothingToUpdate".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var text = "Ordo.OutfitPlanner.ConfirmUpdate".Translate(update.Count, remove.Count);
        if (remove.Count > 0)
        {
            text += "\n\n" + "Ordo.OutfitPlanner.WillDelete".Translate() + "\n"
                + remove.Select(r => $"{r.bill.LabelCap} ({r.bench.LabelCap})").ToLineList("  - ");
        }

        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () =>
        {
            OutfitBills.Update(outfit, update, remove);
            Settings.Write();
            Messages.Message("Ordo.OutfitPlanner.Updated".Translate(update.Count, remove.Count), MessageTypeDefOf.TaskCompletion, historical: false);
        }, destructive: remove.Count > 0));
    }

    private static List<FloatMenuOption> BenchOptions(
        Outfit outfit
    )
    {
        var options = MultiFloorsLevels.WithLevels(Find.CurrentMap)
            .SelectMany(m => m.listerBuildings.allBuildingsColonist)
            .OfType<Building_WorkTable>()
            .Select(b => (bench: b, missing: OutfitBills.MissingAt(outfit, b).Count))
            .Where(b => b.missing > 0)
            .OrderBy(b => b.bench.def.label)
            .Select(b => new FloatMenuOption(
                "Ordo.OutfitPlanner.BenchOption".Translate(b.bench.LabelCap, b.missing),
                () =>
                {
                    var added = OutfitBills.AddTo(outfit, b.bench);
                    Settings.Write();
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
