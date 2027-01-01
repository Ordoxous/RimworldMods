using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.BillThings;

// The Defaults button in the bar above the bill queue, and its options in a bill's right-click menu
public static class DefaultBillsUi
{
    public const float ButtonWidth = 130f;

    public static readonly Color SameColor = new(0.45f, 0.72f, 0.42f);
    public static readonly Color DiffersColor = new(0.95f, 0.75f, 0.35f);
    public static readonly Color OtherColor = new(0.7f, 0.7f, 0.7f);

    public static Color ColorOf(
        DefaultState state
    ) => state switch
    {
        DefaultState.Same => SameColor,
        DefaultState.Differs => DiffersColor,
        _ => OtherColor,
    };

    public static string StateText(
        DefaultRow row
    ) => row.State == DefaultState.Differs && row.Differences.Count == 1
        ? row.Differences[0]
        : ("Ordo_BillThings_Default_" + row.State).Translate(row.Differences.Count).ToString();

    public static void DrawButton(
        Rect rect,
        Building_WorkTable bench
    )
    {
        var rows = DefaultBills.RowsOf(bench);
        var count = rows.Count(row => row.State != DefaultState.NoDefault);
        // An empty list isn't one the bench has drifted from
        var changed = count > 0 && rows.Any(row => row.State != DefaultState.Same);
        Widgets.DrawBoxSolid(rect, new Color(0.14f, 0.15f, 0.13f));
        Widgets.DrawHighlightIfMouseover(rect);
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter, changed ? DiffersColor : new Color(0.75f, 0.75f, 0.75f)))
            Widgets.Label(rect, "Ordo_BillThings_DefaultsButton".Translate(count));
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, new TipSignal(() => Tip(bench, rows), 0x0D2DEF));
        if (Widgets.ButtonInvisible(rect))
        {
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            Find.WindowStack.Add(new Dialog_DefaultBills(bench));
        }
    }

    private static string Tip(
        Building_WorkTable bench,
        List<DefaultRow> rows
    )
    {
        var defaults = rows.Where(row => row.State != DefaultState.NoDefault).ToList();
        var lines = defaults.Take(15).Select(row => DefaultBills.Label(row) + " (" + DefaultBills.Amount(row) + "): " + StateText(row).Colorize(ColorOf(row.State))).ToList();
        if (defaults.Count > lines.Count)
            lines.Add("Ordo_BillThings_Default_More".Translate(defaults.Count - lines.Count));
        if (defaults.Count == 0)
            lines.Add("Ordo_BillThings_Default_None".Translate());
        if (rows.Count > defaults.Count)
            lines.Add("Ordo_BillThings_Default_Others".Translate(rows.Count - defaults.Count).Colorize(OtherColor));
        return "Ordo_BillThings_DefaultsTip".Translate(bench.def.label) + "\n\n" + lines.ToLineList();
    }

    // bills: the one clicked, or all the selected ones
    public static IEnumerable<FloatMenuOption> BillOptions(
        List<Bill> bills,
        Building_WorkTable bench
    )
    {
        var rows = DefaultBills.Compare(bench).Where(row => row.Bill != null && bills.Contains(row.Bill)).ToList();
        var differing = rows.Where(row => row.State == DefaultState.Differs).ToList();
        var missing = rows.Where(row => row.State == DefaultState.NoDefault).ToList();
        if (differing.Count > 0)
        {
            var tip = differing.Count == 1 ? differing[0].Differences.ToLineList("- ") : differing.Select(row => row.Bill.LabelCap).ToLineList("- ");
            yield return new FloatMenuOption(differing.Count == 1 ? "Ordo_BillThings_UpdateDefault".Translate() : "Ordo_BillThings_UpdateDefaults".Translate(differing.Count),
                () => Apply(differing))
            {
                tooltip = tip,
            };
        }

        if (missing.Count > 0)
        {
            yield return new FloatMenuOption(missing.Count == 1 ? "Ordo_BillThings_AddDefault".Translate() : "Ordo_BillThings_AddDefaults".Translate(missing.Count),
                () => Apply(missing));
        }

        void Apply(
            List<DefaultRow> changed
        )
        {
            foreach (var row in changed)
                DefaultBills.Update(row, bench);
            DefaultBills.Save();
            Messages.Message("Ordo_BillThings_DefaultsSaved".Translate(bench.def.label), MessageTypeDefOf.PositiveEvent, false);
        }
    }
}

// A bench's default bills beside the bills it has. It stays open while the bills are changed in the tab.
public class Dialog_DefaultBills : Window
{
    private const float RowHeight = 48f;
    private const float ButtonHeight = 26f;

    private readonly Building_WorkTable bench;
    private Vector2 scroll;
    private bool changed;

    public Dialog_DefaultBills(
        Building_WorkTable bench
    )
    {
        this.bench = bench;
        doCloseX = true;
        doCloseButton = true;
        draggable = true;
        preventCameraMotion = false;
    }

    public override Vector2 InitialSize => new(640f, 560f);

    // At the right edge, clear of the Bills tab where the screen is wide enough
    public override void SetInitialSizeAndPosition()
    {
        base.SetInitialSizeAndPosition();
        windowRect.x = Mathf.Max(0f, UI.screenWidth - windowRect.width - 20f);
    }

    // Once, not at each click: Defaults writes all its settings, and may back them up
    public override void PostClose()
    {
        base.PostClose();
        if (changed)
            DefaultBills.Save();
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        if (bench.Destroyed)
        {
            Close();
            return;
        }

        var rows = DefaultBills.RowsOf(bench);
        var defaults = rows.Where(row => row.State != DefaultState.NoDefault).ToList();
        var others = rows.Where(row => row.State == DefaultState.NoDefault).ToList();
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 30f, 34f), "Ordo_BillThings_DefaultsTitle".Translate(bench.def.label));
        using (new TextBlock(GameFont.Tiny, TextAnchor.UpperLeft, OtherText))
        {
            var benches = DefaultBills.GroupOf(bench.def).Select(def => def.label).ToCommaList();
            Widgets.Label(new Rect(inRect.x, inRect.y + 34f, inRect.width, 34f), "Ordo_BillThings_DefaultsIntro".Translate(benches));
        }

        var y = inRect.y + 72f;
        DrawTopButtons(new Rect(inRect.x, y, inRect.width, 30f), defaults, others);
        y += 36f;

        var outRect = new Rect(inRect.x, y, inRect.width, inRect.yMax - y - CloseButSize.y - 10f);
        Widgets.DrawMenuSection(outRect);
        outRect = outRect.ContractedBy(4f);
        var height = 28f + Mathf.Max(1, defaults.Count) * RowHeight + (others.Count > 0 ? 34f + others.Count * RowHeight : 0f);
        var view = new Rect(0f, 0f, outRect.width - 16f, height);
        Widgets.BeginScrollView(outRect, ref scroll, view);
        var rowY = 0f;
        Header(ref rowY, view.width, "Ordo_BillThings_DefaultsHeader".Translate());
        if (defaults.Count == 0)
        {
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter, OtherText))
                Widgets.Label(new Rect(0f, rowY, view.width, RowHeight), "Ordo_BillThings_Default_None".Translate());
            rowY += RowHeight;
        }

        foreach (var row in defaults)
            DrawRow(row, ref rowY, view.width);
        if (others.Count > 0)
        {
            rowY += 6f;
            Header(ref rowY, view.width, "Ordo_BillThings_OthersHeader".Translate());
            foreach (var row in others)
                DrawRow(row, ref rowY, view.width);
        }

        Widgets.EndScrollView();
    }

    private static Color OtherText => ColoredText.SubtleGrayColor;

    private static void Header(
        ref float y,
        float width,
        string text
    )
    {
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColoredText.TipSectionTitleColor))
            Widgets.Label(new Rect(4f, y, width - 4f, 26f), text);
        y += 28f;
    }

    private void DrawTopButtons(
        Rect rect,
        List<DefaultRow> defaults,
        List<DefaultRow> others
    )
    {
        var width = (rect.width - 12f) / 3f;
        var updates = others.Count + defaults.Count(row => row.State == DefaultState.Differs);
        var update = new Rect(rect.x, rect.y, width, rect.height);
        TooltipHandler.TipRegionByKey(update, "Ordo_BillThings_UpdateAllTip");
        if (Widgets.ButtonText(update, "Ordo_BillThings_UpdateAll".Translate(updates), active: updates > 0) && updates > 0)
            Changed(() => DefaultBills.UpdateAll(bench));

        var replace = new Rect(update.xMax + 6f, rect.y, width, rect.height);
        TooltipHandler.TipRegionByKey(replace, "Ordo_BillThings_ReplaceDefaultsTip");
        if (Widgets.ButtonText(replace, "Ordo_BillThings_ReplaceDefaults".Translate()))
        {
            var lost = defaults.Where(row => row.State == DefaultState.NoBill).Select(DefaultBills.Label).ToList();
            if (lost.Count == 0)
                Changed(() => DefaultBills.Replace(bench));
            else
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("Ordo_BillThings_ReplaceDefaultsConfirm".Translate(lost.ToLineList("- ")),
                    () => Changed(() => DefaultBills.Replace(bench)), true));
        }

        var own = new Rect(replace.xMax + 6f, rect.y, width, rect.height);
        TooltipHandler.TipRegionByKey(own, "Ordo_BillThings_OwnListTip");
        if (Widgets.ButtonText(own, "Ordo_BillThings_OwnList".Translate()))
        {
            changed = true;
            DefaultBills.OpenOwnList(bench);
        }
    }

    private void Changed(
        System.Action change
    )
    {
        change();
        changed = true;
        DefaultBills.Forget();
        SoundDefOf.Click.PlayOneShotOnCamera();
    }

    private void DrawRow(
        DefaultRow row,
        ref float y,
        float width
    )
    {
        var rect = new Rect(0f, y, width, RowHeight - 4f);
        y += RowHeight;
        Widgets.DrawLightHighlight(rect);
        Widgets.DrawHighlightIfMouseover(rect);
        var right = rect.xMax - 4f;
        var hasDefault = row.State != DefaultState.NoDefault;
        if (hasDefault)
        {
            var delete = new Rect(right - 22f, rect.y + 11f, 22f, 22f);
            TooltipHandler.TipRegionByKey(delete, "Ordo_BillThings_RemoveDefaultTip");
            if (Widgets.ButtonImage(delete, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
                Changed(() => DefaultBills.Remove(row));
            right = delete.x - 6f;

            var used = DefaultBills.Used(row);
            var before = used;
            var check = new Rect(right - 22f, rect.y + 11f, 22f, 22f);
            TooltipHandler.TipRegionByKey(check, "Ordo_BillThings_UsedTip");
            Widgets.Checkbox(check.position, ref used, 22f);
            if (used != before)
            {
                DefaultBills.SetUsed(row, used);
                changed = true;
            }

            right = check.x - 6f;
            if (Button("Ordo_BillThings_EditDefault", 60f))
            {
                changed = true;
                DefaultBills.OpenEditor(row);
            }
        }

        switch (row.State)
        {
            case DefaultState.Differs when Button("Ordo_BillThings_UpdateFromBill", 110f):
                Changed(() => DefaultBills.Update(row, bench));
                break;
            case DefaultState.NoDefault when Button("Ordo_BillThings_MakeDefault", 110f):
                Changed(() => DefaultBills.Update(row, bench));
                break;
            case DefaultState.NoBill when DefaultBills.CanAddBill(bench) && Button("Ordo_BillThings_AddToBench", 110f):
                DefaultBills.AddBill(row, bench);
                break;
        }

        Widgets.DefIcon(new Rect(rect.x + 4f, rect.y + 6f, 32f, 32f), DefaultBills.Recipe(row));
        var text = new Rect(rect.x + 42f, rect.y + 2f, right - rect.x - 46f, 22f);
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, false))
            Widgets.Label(text, (DefaultBills.Label(row) + " (" + DefaultBills.Amount(row) + ")").Truncate(text.width));
        if (hasDefault)
        {
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, false))
            {
                GUI.color = DefaultBillsUi.ColorOf(row.State);
                Widgets.Label(new Rect(text.x, text.yMax, text.width, 18f), DefaultBillsUi.StateText(row).Truncate(text.width));
                GUI.color = Color.white;
            }
        }

        if (row.State == DefaultState.Differs)
            TooltipHandler.TipRegion(new Rect(rect.x, rect.y, right - rect.x, rect.height), "Ordo_BillThings_DifferencesTip".Translate() + "\n" + row.Differences.ToLineList("- "));
        return;

        bool Button(
            string key,
            float size
        )
        {
            var button = new Rect(right - size, rect.y + (rect.height - ButtonHeight) / 2f, size, ButtonHeight);
            right = button.x - 6f;
            return Widgets.ButtonText(button, key.Translate());
        }
    }
}
