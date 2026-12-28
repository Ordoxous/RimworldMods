using System;
using System.Collections.Generic;
using NiceBillTab;
using Ordo.BillPolicies;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

// The bill queue's cards, in place of TabBillsDrawer.DrawBillPreview. Nice Bill Tab still lays them out, drags them and
// handles clicks on them, and uses the height this returns, so a card can be any height.
//   Full card: icon, then the name, the state, and the count, with the buttons to the right of the name and the count
//   One line (satisfied bills): small icon, name, policy, count
public static class BillCards
{
    private const float Line = 20f;
    private const float LineCardHeight = 26f;
    private const float DetailsWidth = 70f;
    private const float RowGap = 2f;

    private static readonly Color CardColor = Hex(0x292926);
    private static readonly Color CardHoverColor = Hex(0x4E4E39);
    private static readonly Color CardSelectedColor = Hex(0x656546);
    private static readonly Color IconBack = Hex(0x0C0E0F);
    private static readonly Color DimColor = new(0.7f, 0.7f, 0.7f);
    private static readonly Color UnderColor = new(0.86f, 0.68f, 0.3f);
    private static readonly Color MetColor = new(0.45f, 0.72f, 0.42f);
    private static readonly Color WorkColor = new(0.95f, 0.85f, 0.45f);
    private static readonly Color WorkIdleColor = new(0.8f, 0.8f, 0.76f);
    private static readonly Color OverColor = new(0.42f, 0.66f, 0.86f);

    // The bill to scroll to when it's next drawn, and until which frame to wait for it
    private static (Bill bill, int until) goingTo;

    private static BillThingsSettings Settings => BillThingsMod.Settings;

    private static Color Hex(
        int rgb
    ) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    public static bool DrawBillPreview_Prefix(
        ref Rect recipePreviewRect,
        Bill bill,
        bool selected,
        bool dragging,
        bool drawButtons,
        ref float __result
    )
    {
        if (drawButtons && goingTo.bill == bill)
        {
            if (Time.frameCount <= goingTo.until)
                Drawer.ScrollQueueTo(recipePreviewRect.y);
            goingTo = default;
        }

        if (!Settings.AnyCardChange || bill.billStack?.billGiver is not Building_WorkTable { Spawned: true } bench)
            return true;
        // Later postfixes see the card's own rect, as Nice Bill Tab leaves it
        var card = recipePreviewRect.ContractedBy(6f);
        var state = BillState.Of(bill, bench);
        var line = Settings.compactFinished && state.Kind == BillStateKind.Satisfied && !selected;
        var stateHeight = !Settings.explainStatus ? 0f : Text.TinyFontSupported ? 16f : 21f;
        card.height = line ? LineCardHeight : Mathf.Max(58f, 24f + stateHeight + Line + 3f);
        recipePreviewRect = card;

        var over = Mouse.IsOver(card);
        DrawBackground(card, state.Kind, selected, over);
        var buttons = drawButtons && !dragging && (!Settings.hoverControls || over || selected);
        Text.Anchor = TextAnchor.UpperLeft;
        var tagArea = line ? DrawLine(card, bill, state, buttons) : DrawFull(card, bill, state, selected, over, buttons, drawButtons, stateHeight);
        NiceBillTabTag.tagArea = tagArea;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        __result = card.height + RowGap;
        return false;
    }

    private static void DrawBackground(
        Rect card,
        BillStateKind kind,
        bool selected,
        bool over
    )
    {
        var color = selected ? CardSelectedColor : over ? CardHoverColor : CardColor;
        GUI.color = color;
        if (selected)
            GUI.DrawTexture(new Rect(card.xMax, card.y, 8f, card.height), Drawer.Arrow);
        GUI.DrawTexture(card, BaseContent.WhiteTex);
        Drawer.Background(card, color, kind switch
        {
            BillStateKind.Working => TabBillsDrawer.BillStatus.Processed,
            BillStateKind.Ready => TabBillsDrawer.BillStatus.Pending,
            BillStateKind.Blocked when Settings.explainStatus => TabBillsDrawer.BillStatus.NoOneCanDo,
            BillStateKind.Blocked => TabBillsDrawer.BillStatus.Pending,
            _ => TabBillsDrawer.BillStatus.Doned,
        });
        GUI.color = Color.white;
    }

    private static Rect DrawFull(
        Rect card,
        Bill bill,
        BillState state,
        bool selected,
        bool over,
        bool buttons,
        bool pauseButton,
        float stateHeight
    )
    {
        var production = bill as Bill_Production;
        var icon = new Rect(card.x + 4f, card.center.y - 25f, 50f, 50f);
        DrawIcon(icon, bill);
        DrawWork(icon, state.Work, 3f);
        if (pauseButton && production != null)
            PauseButton(icon, bill, selected || over);

        var left = icon.xMax + 8f;
        var right = card.xMax - 4f;
        var bottom = card.yMax - Line - 3f;
        var nameRight = right;
        if (buttons)
        {
            var delete = new Rect(right - Line, card.y + 3f, Line, Line);
            if (Widgets.ButtonImage(delete, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
            {
                Delete(bill, selected);
                return Rect.zero;
            }

            nameRight = delete.x - 4f;
            if (production != null)
            {
                // Store mode and link from Better Workbench Management, and what the Expansion adds
                TabBillsDrawer.DoExtraQueuedBillButtons(production, delete.x, delete.y, Line, Color.white);
                nameRight -= 3f * (Line + 4f);
            }
        }

        Text.Font = GameFont.Small;
        GUI.color = state.Kind is BillStateKind.Satisfied or BillStateKind.Suspended ? DimColor : Color.white;
        LabelWithTip(new Rect(left, card.y + 2f, nameRight - left, 22f), bill.LabelCap);
        if (Settings.explainStatus)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = StateColor(state.Kind);
            LabelWithTip(new Rect(left, card.y + 23f, right - left, stateHeight), state.Text);
            Text.Font = GameFont.Small;
        }

        GUI.color = Color.white;
        if (production == null)
            return Rect.zero;
        var countEnd = DrawCount(new Rect(left, bottom, right - left, Line), production, state.Kind);
        if (Settings.progressBar)
            DrawProgress(new Rect(left, card.yMax - 3f, right - left, 2f), production);
        if (buttons && !bill.suspended)
        {
            var x = right;
            if (NiceBillTab.Settings.ExtraWideQueue)
            {
                x -= DetailsWidth;
                DetailsButton(new Rect(x, bottom, DetailsWidth, Line), production);
                x -= 4f;
            }

            var mode = production.repeatMode.LabelCap.Resolve().PadRight(14);
            var modeWidth = Text.CalcSize(mode).x + 16f;
            x -= modeWidth;
            if (Widgets.ButtonText(new Rect(x, bottom, modeWidth, Line), mode))
                BillRepeatModeUtility.MakeConfigFloatMenu(production);
            right = PlusMinus(x - 2f, bottom, production);
        }
        else if (!Settings.explainStatus && bill.suspended)
        {
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = DimColor;
            Widgets.Label(new Rect(left, bottom, right - left, Line), state.Text);
            Text.Anchor = TextAnchor.UpperLeft;
            right -= Text.CalcSize(state.Text).x;
        }

        return new Rect(countEnd + 8f, bottom, Mathf.Max(0f, right - countEnd - 12f), Line);
    }

    // A satisfied bill. Selecting it opens the full card
    private static Rect DrawLine(
        Rect card,
        Bill bill,
        BillState state,
        bool buttons
    )
    {
        var production = bill as Bill_Production;
        var icon = new Rect(card.x + 4f, card.y + 2f, 22f, 22f);
        DrawIcon(icon, bill);
        DrawWork(icon, state.Work, 2f);
        var y = card.y + 3f;
        var right = card.xMax - 4f;
        if (buttons)
        {
            var delete = new Rect(right - Line, y, Line, Line);
            if (Widgets.ButtonImage(delete, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
            {
                Delete(bill, false);
                return Rect.zero;
            }

            right = delete.x - 4f;
            if (production != null)
            {
                DetailsButton(new Rect(right - DetailsWidth, y, DetailsWidth, Line), production);
                right = PlusMinus(right - DetailsWidth - 2f, y, production) - 4f;
            }
        }

        Text.Font = GameFont.Small;
        if (production != null)
        {
            var count = production.RepeatInfoText;
            right -= Text.CalcSize(count).x;
            DrawCount(new Rect(right, y, card.xMax - right, Line), production, state.Kind);
            right -= 8f;
        }

        var left = icon.xMax + 6f;
        var name = bill.LabelCap;
        GUI.color = DimColor;
        LabelWithTip(new Rect(left, y, right - left, 22f), name);
        if (!Mouse.IsOver(new Rect(card.x, card.y, right - card.x, card.height)))
            GUI.color = Color.white;
        else
            TooltipHandler.TipRegion(new Rect(card.x, card.y, right - card.x, card.height), name + "\n" + state.Text);
        var nameEnd = left + Text.CalcSize(name).x + 8f;
        return buttons ? Rect.zero : new Rect(nameEnd, y, Mathf.Max(0f, right - nameEnd), Line);
    }

    private static Color StateColor(
        BillStateKind kind
    ) => kind switch
    {
        BillStateKind.Working => UnderColor,
        BillStateKind.Blocked => new Color(1f, 0.52f, 0.42f),
        BillStateKind.Satisfied => MetColor,
        _ => DimColor,
    };

    private static void LabelWithTip(
        Rect rect,
        string text
    )
    {
        if (rect.width <= 0f)
            return;
        // It shortens a text with less than 13 to spare
        var shown = Text.ClampTextWithEllipsis(new Rect(rect.x, rect.y, rect.width + 13f, rect.height), text);
        var wrap = Text.WordWrap;
        Text.WordWrap = false;
        Widgets.Label(rect, shown);
        Text.WordWrap = wrap;
        if (shown != text)
            TooltipHandler.TipRegion(rect, text);
    }

    private static void DrawIcon(
        Rect rect,
        Bill bill
    )
    {
        GUI.color = IconBack;
        GUI.DrawTexture(rect, BaseContent.WhiteTex);
        var (texture, color) = TabBillsDrawer.GetIcon(bill.recipe, TabBillsDrawer.GetMaterialFromBill(bill));
        if (bill.precept != null)
            texture = Widgets.GetIconFor(bill.precept.ThingDef, null, bill.precept.ideo.GetStyleFor(bill.precept.ThingDef));
        GUI.color = color;
        Widgets.DrawTextureFitted(rect.ContractedBy(2f), texture, 1f);
        GUI.color = Color.white;
        if (bill.precept == null)
            IconBadges.Draw(rect, bill.recipe);
    }

    // How far along the item that's been started is, under the icon. The bar under the whole card counts finished ones
    private static void DrawWork(
        Rect icon,
        BillWork work,
        float height
    )
    {
        if (!Settings.workProgress || work?.Done is not { } done)
            return;
        var bar = new Rect(icon.x, icon.yMax, icon.width, height);
        Widgets.DrawBoxSolid(bar, new Color(0.08f, 0.08f, 0.09f));
        Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * done, bar.height), work.Worker != null ? WorkColor : WorkIdleColor);
        GUI.color = Color.white;
        if (Mouse.IsOver(icon))
            TooltipHandler.TipRegion(icon, work.Tip());
    }

    // Nice Bill Tab's pause or play over the icon, shown while the mouse is on the card and on every suspended bill
    private static void PauseButton(
        Rect icon,
        Bill bill,
        bool show
    )
    {
        if (NiceBillTab.Settings.EnableClassicSuspendButton || !show && !bill.suspended)
            return;
        GUI.color = new Color(0f, 0f, 0f, bill.suspended ? 0.6f : 0.35f);
        GUI.DrawTexture(icon, BaseContent.BlackTex);
        GUI.color = Mouse.IsOver(icon) ? Hex(0xE5D68F) : new Color(0.84f, 0.76f, 0.55f, bill.suspended ? 0.7f : 0.4f);
        GUI.DrawTexture(icon, bill.suspended ? Drawer.PlayIcon : Drawer.PauseIcon);
        GUI.color = Color.white;
        if (TabBillsDrawer.NiceButtonInvisible(icon))
        {
            bill.suspended = !bill.suspended;
            SoundDefOf.Click.PlayOneShotOnCamera();
        }
    }

    private static void Delete(
        Bill bill,
        bool selected
    )
    {
        TabBillsDrawer.shouldRefreshFilter = true;
        TabBillsDrawer.LastSelTable.BillStack.Delete(bill);
        if (selected)
            TabBillsDrawer.SelectBill(null);
    }

    private static void DetailsButton(
        Rect rect,
        Bill_Production bill
    )
    {
        if (Widgets.ButtonText(rect, "Details".Translate() + "..."))
            Find.WindowStack.Add(bill.GetBillDialog());
    }

    // Returns where they start
    private static float PlusMinus(
        float right,
        float y,
        Bill_Production bill
    )
    {
        GUI.color = Color.white;
        var plus = new Rect(right - Line, y, Line, Line);
        var minus = new Rect(plus.x - Line + 4f, y, Line, Line);
        if (Widgets.ButtonImage(plus.ContractedBy(4f), TexButton.Plus, Color.white, GenUI.SubtleMouseoverColor))
        {
            Drawer.Plus(bill, bill.recipe);
            Drawer.PlusMinusSound(bill, bill.recipe);
        }

        if (Widgets.ButtonImage(minus.ContractedBy(4f), TexButton.Minus, Color.white, GenUI.SubtleMouseoverColor))
        {
            Drawer.Minus(bill, bill.recipe);
            Drawer.PlusMinusSound(bill, bill.recipe);
        }

        return minus.x;
    }

    // Returns where the count ends
    private static float DrawCount(
        Rect rect,
        Bill_Production bill,
        BillStateKind kind
    )
    {
        if (bill.repeatMode == BillRepeatModeDefOf.Forever && NiceBillTab.Settings.ReplaceInfinityTextToSymbol && Drawer.Infinity != null)
        {
            GUI.color = kind == BillStateKind.Suspended ? DimColor : Color.white;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.height, rect.height), Drawer.Infinity);
            GUI.color = Color.white;
            return rect.x + rect.height;
        }

        var text = bill.RepeatInfoText;
        GUI.color = kind == BillStateKind.Suspended ? DimColor
            : Settings.progressBar && TryProgress(text, out var have, out var target) && have >= target ? ProgressColor(have, target)
            : kind == BillStateKind.Satisfied ? DimColor : Color.white;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
        return rect.x + Text.CalcSize(text).x;
    }

    // "3/10", from vanilla's "Do until you have X" and other mods' modes such as Everybody Gets One's
    public static bool TryProgress(
        string text,
        out int have,
        out int target
    )
    {
        have = target = 0;
        var slash = text.IndexOf('/');
        return slash > 0 && int.TryParse(text.AsSpan(0, slash).Trim(), out have) && int.TryParse(text.AsSpan(slash + 1).Trim(), out target);
    }

    private static Color ProgressColor(
        int have,
        int target
    ) => have < target ? UnderColor : have == target ? MetColor : OverColor;

    // Over the target the whole bar is filled, with a notch where the target is
    private static void DrawProgress(
        Rect rect,
        Bill_Production bill
    )
    {
        if (!TryProgress(bill.RepeatInfoText, out var have, out var target))
            return;
        Widgets.DrawBoxSolid(rect, new Color(0.08f, 0.08f, 0.09f));
        var filled = target <= 0 ? 1f : Mathf.Clamp01((float)have / target);
        Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width * filled, rect.height), ProgressColor(have, target));
        if (have > target && target > 0)
            Widgets.DrawBoxSolid(new Rect(rect.x + rect.width * target / have - 1f, rect.y - 1f, 2f, rect.height + 1f), Color.white);
        GUI.color = Color.white;
    }

    // Selects a bill and scrolls the queue to it, unless the queue's search hides it
    public static void GoTo(
        Bill bill
    )
    {
        TabBillsDrawer.SelectBill(bill);
        QueueGroups.Reveal(bill);
        goingTo = (bill, Time.frameCount + 3);
    }
}
