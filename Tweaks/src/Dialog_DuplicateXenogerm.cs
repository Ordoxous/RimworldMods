using System.Collections.Generic;
using System.Linq;
using ReSpliceCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>Orders copies from a xenogerm duplicator: which xenogerm, how many, and with or without its archite genes.</summary>
public class Dialog_DuplicateXenogerm : Window
{
    private const float ButtonHeight = 38f;
    private const float LineHeight = 30f;
    // What ReSplice's DuplicationDuration takes per gene
    private const int TicksPerGene = 1875;

    private readonly CompXenogermDuplicatorOrder comp;
    private List<XenogermGroup> groups = [];
    private int capsulesStored;
    private float refreshedAt = -1f;
    private Vector2 scroll;

    public XenogermKind selected;
    public XenogermRepeat repeat;
    public int target = 1;
    public bool withoutArchites;
    private string targetBuffer;

    public override Vector2 InitialSize => new(760f, 620f);

    public Dialog_DuplicateXenogerm(CompXenogermDuplicatorOrder comp)
    {
        this.comp = comp;
        closeOnAccept = false;
        absorbInputAroundWindow = true;
        if (comp.order is { } order)
        {
            selected = order.original;
            repeat = order.repeat;
            target = order.target;
            withoutArchites = order.WithoutArchitesOn;
        }

        Refresh();
        if (selected == null && groups.Count == 1 && Usable(groups[0]))
        {
            selected = groups[0].kind;
        }
    }

    public List<XenogermGroup> Groups => groups;

    // The game may go on behind the window
    private void Refresh()
    {
        refreshedAt = Time.realtimeSinceStartup;
        var map = comp.parent.Map;
        groups = XenogermGroup.Make(XenogermDuplicators.InReach(map, ThingDefOf.Xenogerm).OfType<Xenogerm>());
        if (comp.order != null)
        {
            // Its xenogerm may be in the machine, and the only one
            XenogermGroup.Add(groups, comp.order.original);
            XenogermGroup.Sort(groups);
        }

        capsulesStored = XenogermDuplicators.InReach(map, ThingDefOf.ArchiteCapsule).Where(thing => !thing.IsForbidden(Faction.OfPlayer)).Sum(thing => thing.stackCount);
    }

    private bool IsCurrent(XenogermGroup group) => comp.order != null && comp.order.original.Matches(group.kind);

    private bool Usable(XenogermGroup group) => group.free.Count > 0 || IsCurrent(group);

    private int Capsules => withoutArchites ? 0 : selected.ArchiteGenes;

    private float Capacity => Machine.compRefuelable.Props.fuelCapacity;

    private Building_XenogermDuplicator Machine => (Building_XenogermDuplicator)comp.parent;

    // Why the order can't be placed, or null
    public string Problem()
    {
        if (selected == null)
        {
            return "Ordo_Tweaks_XenogermChoose".Translate();
        }

        return Capsules > Capacity ? "Ordo_Tweaks_XenogermTooManyCapsules".Translate(Capsules, Capacity) : null;
    }

    public void Accept()
    {
        comp.Place(new XenogermOrder(selected, withoutArchites, repeat, target));
        Close();
    }

    public override void DoWindowContents(Rect rect)
    {
        if (!comp.parent.Spawned)
        {
            Close();
            return;
        }

        if (Time.realtimeSinceStartup > refreshedAt + 1f)
        {
            Refresh();
        }

        Text.Font = GameFont.Medium;
        Widgets.Label(rect.TopPartPixels(35f), "RS.DuplicateXenogerm".Translate());
        Text.Font = GameFont.Small;

        var bottom = rect.BottomPartPixels(ButtonHeight + 3f * LineHeight + 12f);
        DrawList(new Rect(rect.x, rect.y + 39f, rect.width, bottom.y - rect.y - 39f - 8f));
        DrawOptions(bottom);
        DrawButtons(rect.BottomPartPixels(ButtonHeight));
    }

    private void DrawList(Rect rect)
    {
        Widgets.DrawMenuSection(rect);
        rect = rect.ContractedBy(4f);
        if (groups.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, "Ordo_Tweaks_XenogermNone".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            return;
        }

        var height = groups.Count * XenogermRows.Height;
        var view = new Rect(0f, 0f, rect.width - (height > rect.height ? 16f : 0f), height);
        Widgets.BeginScrollView(rect, ref scroll, view);
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var note = XenogermRows.Note(group);
            if (IsCurrent(group))
            {
                string current = "Ordo_Tweaks_XenogermCurrent".Translate();
                note = note.NullOrEmpty() ? current : current + "; " + note;
            }

            var hours = "Ordo_Tweaks_XenogermHours".Translate((group.kind.genes.Count * TicksPerGene / (float)GenDate.TicksPerHour).ToString("0.#")).ToString();
            var costs = group.kind.ArchiteGenes is > 0 and var archites ? "Ordo_Tweaks_XenogermCosts".Translate(hours, archites).ToString() : hours;
            if (XenogermRows.Draw(new Rect(0f, i * XenogermRows.Height, view.width, XenogermRows.Height), i, group, group.kind.Matches(selected), Usable(group), note, costs))
            {
                selected = group.kind;
            }
        }

        Widgets.EndScrollView();
    }

    private void DrawOptions(Rect rect)
    {
        var line = rect.TopPartPixels(LineHeight);
        if (Widgets.ButtonText(new Rect(line.x, line.y, 200f, LineHeight), RepeatLabel(repeat)))
        {
            Find.WindowStack.Add(new FloatMenu(new[] { XenogermRepeat.Count, XenogermRepeat.Stock, XenogermRepeat.Forever }
                .Select(mode => new FloatMenuOption(RepeatLabel(mode), () => repeat = mode)).ToList()));
        }

        TooltipHandler.TipRegionByKey(new Rect(line.x, line.y, 200f, LineHeight), "Ordo_Tweaks_XenogermRepeatTip");
        if (repeat != XenogermRepeat.Forever)
        {
            Widgets.IntEntry(new Rect(line.x + 210f, line.y, 280f, LineHeight), ref target, ref targetBuffer);
            if (target < 1)
            {
                target = 1;
                targetBuffer = "1";
            }
        }

        line.y += LineHeight + 4f;
        if (selected is { ArchiteGenes: > 0 })
        {
            var box = new Rect(line.x, line.y, 200f, LineHeight);
            Widgets.CheckboxLabeled(box, "Ordo_Tweaks_XenogermLeaveOut".Translate(), ref withoutArchites);
            TooltipHandler.TipRegionByKey(box, "Ordo_Tweaks_XenogermLeaveOutTip");
        }

        line.y += LineHeight;
        if (Problem() is { } problem)
        {
            GUI.color = selected == null ? Color.gray : ColorLibrary.RedReadable;
            Widgets.Label(line, problem);
            GUI.color = Color.white;
        }
        else if (Capsules > 0)
        {
            // Not enough for one copy isn't a problem: the order waits for them
            var loaded = Machine.compRefuelable.Fuel;
            GUI.color = loaded + capsulesStored < Capsules ? ColorLibrary.Yellow : Color.white;
            Widgets.Label(line, "Ordo_Tweaks_XenogermCapsulesEach".Translate(Capsules, loaded.ToString("0"), capsulesStored));
            GUI.color = Color.white;
        }
    }

    private void DrawButtons(Rect rect)
    {
        if (Widgets.ButtonText(rect.LeftPartPixels(150f), "Close".Translate()))
        {
            Close();
        }

        if (Widgets.ButtonText(rect.RightPartPixels(150f), "Accept".Translate(), active: Problem() == null))
        {
            Accept();
        }
    }

    private static string RepeatLabel(XenogermRepeat mode) => ("Ordo_Tweaks_XenogermRepeat" + mode).Translate();
}
