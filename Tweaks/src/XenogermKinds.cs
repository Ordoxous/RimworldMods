using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// What makes xenogerms interchangeable: the same name and the same genes. A copy made without its archite genes keeps the
/// name (ReSplice's duplicator does that), so the name alone doesn't tell.
/// </summary>
public class XenogermKind : IExposable
{
    public string name;
    public XenotypeIconDef icon;
    public List<GeneDef> genes = [];

    // For loading
    public XenogermKind()
    {
    }

    public XenogermKind(string name, XenotypeIconDef icon, IEnumerable<GeneDef> genes)
    {
        this.name = name;
        this.icon = icon;
        this.genes = genes.ToList();
    }

    public static XenogermKind Of(Xenogerm xenogerm) => new(xenogerm.xenotypeName, xenogerm.iconDef, xenogerm.GeneSet.GenesListForReading);

    // The duplicator takes one capsule per archite gene, whatever the gene's own archite cost
    public int ArchiteGenes => genes.Count(gene => gene.biostatArc > 0);

    public string LabelCap => name.NullOrEmpty() ? ThingDefOf.Xenogerm.LabelCap.ToString() : "NamedXenogerm".Translate(name.Named("NAME")).ToString().CapitalizeFirst();

    public bool Matches(Xenogerm xenogerm) => xenogerm?.GeneSet != null && SameAs(xenogerm.xenotypeName, xenogerm.GeneSet.GenesListForReading);

    public bool Matches(XenogermKind other) => other != null && SameAs(other.name, other.genes);

    // A gene set holds each gene once
    private bool SameAs(string otherName, List<GeneDef> otherGenes) =>
        (name ?? "") == (otherName ?? "") && genes.Count == otherGenes.Count && genes.All(otherGenes.Contains);

    public Xenogerm Make()
    {
        var xenogerm = (Xenogerm)ThingMaker.MakeThing(ThingDefOf.Xenogerm);
        xenogerm.xenotypeName = name;
        xenogerm.iconDef = icon;
        xenogerm.geneSet = new GeneSet();
        foreach (var gene in genes)
        {
            xenogerm.geneSet.AddGene(gene);
        }

        return xenogerm;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref name, "name");
        Scribe_Defs.Look(ref icon, "icon");
        Scribe_Collections.Look(ref genes, "genes", LookMode.Def);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            genes ??= [];
            genes.RemoveAll(gene => gene == null);
            icon ??= XenotypeIconDefOf.Basic;
        }
    }
}

/// <summary>The xenogerms of one kind, for a list with a row per kind.</summary>
public class XenogermGroup
{
    public XenogermKind kind;
    public readonly List<Xenogerm> all = [];
    public readonly List<Xenogerm> free = [];
    // What a fuller one with the same name has and this one doesn't
    public List<GeneDef> missing = [];

    public int Forbidden => all.Count(xenogerm => xenogerm.IsForbidden(Faction.OfPlayer));

    // The colonists and prisoners it's already going to be implanted in
    public IEnumerable<Pawn> Targets => all.Where(xenogerm => xenogerm.targetPawn != null).Select(xenogerm => xenogerm.targetPawn);

    // Free: allowed, and not meant for a pawn or a duplicator
    public static bool IsFree(Xenogerm xenogerm) =>
        !xenogerm.IsForbidden(Faction.OfPlayer) && xenogerm.targetPawn == null && !XenogermDuplicators.IsWanted(xenogerm);

    public static List<XenogermGroup> Make(IEnumerable<Xenogerm> xenogerms)
    {
        var groups = new List<XenogermGroup>();
        foreach (var xenogerm in xenogerms)
        {
            if (xenogerm.GeneSet == null || xenogerm.GeneSet.Empty)
            {
                continue;
            }

            Add(groups, XenogermKind.Of(xenogerm)).Put(xenogerm);
        }

        Sort(groups);
        return groups;
    }

    // The group of the kind, added if there's none
    public static XenogermGroup Add(List<XenogermGroup> groups, XenogermKind kind)
    {
        var group = groups.FirstOrDefault(existing => existing.kind.Matches(kind));
        if (group == null)
        {
            group = new XenogermGroup { kind = kind };
            groups.Add(group);
        }

        return group;
    }

    // By name, the one with the most genes first, and what the others lack of it
    public static void Sort(List<XenogermGroup> groups)
    {
        var sorted = groups.OrderBy(group => group.kind.LabelCap).ThenByDescending(group => group.kind.genes.Count).ToList();
        groups.Clear();
        groups.AddRange(sorted);
        foreach (var group in groups)
        {
            var fullest = groups.First(other => other.kind.LabelCap == group.kind.LabelCap);
            group.missing = fullest.kind.genes.Except(group.kind.genes).ToList();
        }
    }

    private void Put(Xenogerm xenogerm)
    {
        all.Add(xenogerm);
        if (IsFree(xenogerm))
        {
            free.Add(xenogerm);
        }
    }

    // How many can't be used now, and why: "1 forbidden, 1 for Alice"
    public string Unavailable()
    {
        var parts = new List<string>();
        if (Forbidden is > 0 and var forbidden)
        {
            parts.Add("Ordo_Tweaks_XenogermForbidden".Translate(forbidden));
        }

        parts.AddRange(Targets.Select(pawn => "Ordo_Tweaks_XenogermFor".Translate(pawn.LabelShortCap).ToString()));
        if (all.Count(XenogermDuplicators.IsWanted) is > 0 and var wanted)
        {
            parts.Add("Ordo_Tweaks_XenogermForDuplicator".Translate(wanted));
        }

        return string.Join(", ", parts);
    }
}

/// <summary>Draws a row for a kind of xenogerm, for the duplicator's window and the one that picks a xenogerm to implant.</summary>
public static class XenogermRows
{
    public const float Height = 44f;
    private const float GeneSize = 22f;
    private const int MaxGenes = 10;

    // Returns whether the row was clicked. note goes under the name, on the right are the genes and, if given, the costs
    public static bool Draw(Rect rect, int index, XenogermGroup group, bool selected, bool usable, string note, string costs = null)
    {
        if (index % 2 == 1)
        {
            Widgets.DrawLightHighlight(rect);
        }

        if (selected)
        {
            Widgets.DrawHighlightSelected(rect);
        }
        else if (Mouse.IsOver(rect))
        {
            Widgets.DrawHighlight(rect);
        }

        var row = rect;
        if (group.all.FirstOrDefault() is { } shown)
        {
            Widgets.InfoCardButton(row.xMax - 26f, row.y + 10f, shown);
        }

        row.xMax -= 32f;
        var anchor = Text.Anchor;
        var color = GUI.color;
        if (costs != null)
        {
            var costRect = row.RightPartPixels(96f);
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(costRect, costs);
            row.xMax = costRect.x - 6f;
        }

        var genes = group.kind.genes;
        var count = Mathf.Min(genes.Count, MaxGenes);
        if (genes.Count > MaxGenes)
        {
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(row.RightPartPixels(32f), "+" + (genes.Count - MaxGenes));
            row.xMax -= 34f;
        }

        for (var i = count - 1; i >= 0; i--)
        {
            var gene = genes[i];
            var iconRect = new Rect(row.xMax - GeneSize, row.center.y - GeneSize / 2f, GeneSize, GeneSize);
            Widgets.DefIcon(iconRect, gene, null, 1.25f);
            if (Mouse.IsOver(iconRect))
            {
                Widgets.DrawHighlight(iconRect);
                TooltipHandler.TipRegion(iconRect, () => gene.LabelCap + "\n\n" + gene.DescriptionFull, gene.shortHash ^ 0x58474B);
            }

            row.xMax -= GeneSize;
        }

        row.xMax -= 6f;
        row.xMin += 4f;
        if (Mouse.IsOver(row))
        {
            TooltipHandler.TipRegion(row, () => Tip(group), 0x58474C + index);
        }

        GUI.color = usable ? Color.white : Color.gray;
        if (group.kind.icon != null)
        {
            GUI.DrawTexture(new Rect(row.x, row.center.y - 14f, 28f, 28f), group.kind.icon.Icon);
        }

        row.xMin += 34f;
        var label = row;
        if (!note.NullOrEmpty())
        {
            label.yMax = row.y + 25f;
        }

        Text.Anchor = TextAnchor.MiddleLeft;
        var name = group.all.Count > 1 ? $"{group.kind.LabelCap} ×{group.all.Count}" : group.kind.LabelCap;
        Widgets.Label(label, name.Truncate(label.width));
        if (!note.NullOrEmpty())
        {
            var font = Text.Font;
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(row.x, row.y + 23f, row.width, row.height - 23f), note.Truncate(row.width));
            Text.Font = font;
        }

        GUI.color = color;
        Text.Anchor = anchor;
        return Widgets.ButtonInvisible(row) && usable;
    }

    // What sets the row apart: genes it lacks, and those that can't be used
    public static string Note(XenogermGroup group)
    {
        var parts = new List<string>();
        if (group.missing.Count > 0)
        {
            parts.Add("Ordo_Tweaks_XenogermMissing".Translate(string.Join(", ", group.missing.Select(gene => gene.label))));
        }

        if (group.Unavailable() is { Length: > 0 } unavailable)
        {
            parts.Add(unavailable);
        }

        return string.Join("; ", parts).CapitalizeFirst();
    }

    private static string Tip(XenogermGroup group)
    {
        var tip = group.kind.LabelCap + "\n\n" + "Genes".Translate().CapitalizeFirst() + ":\n" + group.kind.genes.Select(gene => gene.LabelCap.ToString()).ToLineList("  - ");
        return Note(group) is { Length: > 0 } note ? tip + "\n\n" + note : tip;
    }
}
