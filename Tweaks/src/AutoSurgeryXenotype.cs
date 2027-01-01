using System;
using System.Collections.Generic;
using AutoSurgeryPolicy;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// A "Xenotype" condition for Auto Surgery Policy, so a rule that implants a xenogerm can be for baseliners only: the mod
/// itself only skips pawns whose xenotype already has the xenogerm's name. It goes through the patches of
/// <see cref="AutoSurgeryPain"/>, and like the pain range it's a <see cref="ConditionType"/> value the mod doesn't define.
/// The xenotype is kept in <c>hediffPartLabel</c>, a text the mod saves and clones: "def:" with a defName, or "name:" with
/// the name of a custom one. Without one, the condition is never met.
///
/// Baseliner means just that: not a custom xenotype or a hybrid, which the game also keeps as Baseliner underneath, and no
/// xenogenes, which an implanted xenogerm would replace.
///
/// No lambdas or queries here, so that it could be hot reloaded into a running game.
/// </summary>
public static class AutoSurgeryXenotype
{
    public const int XenotypeValue = 1001;

    private const string DefPrefix = "def:";
    private const string NamePrefix = "name:";

    public static bool IsXenotype(SurgeryCondition cond) => (int)cond.type == XenotypeValue;

    public static string KeyOf(XenotypeDef def) => DefPrefix + def.defName;

    public static string KeyOf(string customName) => NamePrefix + customName;

    public static bool Met(Pawn pawn, SurgeryCondition cond)
    {
        var key = cond.hediffPartLabel;
        var genes = pawn.genes;
        if (genes == null || key.NullOrEmpty())
            return false;
        if (genes.UniqueXenotype)
            return key == KeyOf(genes.xenotypeName);
        if (key != KeyOf(genes.Xenotype))
            return false;
        return genes.Xenotype != XenotypeDefOf.Baseliner || (!genes.hybrid && genes.Xenogenes.Count == 0);
    }

    public static string Label(SurgeryCondition cond)
    {
        var key = cond.hediffPartLabel;
        if (key.NullOrEmpty())
            return "ASP_None".Translate();
        if (key.StartsWith(NamePrefix))
            return key.Substring(NamePrefix.Length);
        var defName = key.Substring(DefPrefix.Length);
        var def = DefDatabase<XenotypeDef>.GetNamedSilentFail(defName);
        return def == null ? defName : LabelOf(def);
    }

    // With its mod's name when another has the same label: Faction - Orbiters has a "baseliner" of its own
    public static string LabelOf(XenotypeDef def)
    {
        string label = def.LabelCap;
        if (def.modContentPack is not { IsOfficialMod: false } mod)
            return label;
        foreach (var other in DefDatabase<XenotypeDef>.AllDefsListForReading)
        {
            if (other != def && other.label == def.label)
                return label + " (" + mod.Name + ")";
        }

        return label;
    }

    public static string Describe(SurgeryCondition cond) => "Xenotype".Translate() + ": " + Label(cond);

    // With the count of xenogenes, which keep a baseliner from counting as one
    public static string Current(Pawn pawn)
    {
        if (pawn.genes == null)
            return "ASP_None".Translate();
        var xenogenes = pawn.genes.Xenogenes.Count;
        var label = pawn.genes.UniqueXenotype ? pawn.genes.XenotypeLabelCap : LabelOf(pawn.genes.Xenotype);
        return xenogenes == 0 ? label : label + " +" + xenogenes;
    }

    public static void DrawRow(Rect rect, SurgeryCondition cond)
    {
        var y = rect.y + 2f;
        Widgets.Label(new Rect(rect.x, y, 110f, 24f), "Xenotype".Translate() + ":");
        var button = new Rect(rect.x + 110f, y, 220f, 24f);
        if (Widgets.ButtonText(button, Label(cond).Truncate(button.width - 10f)))
            Find.WindowStack.Add(new FloatMenu(Options(cond)));

        // Hot reloaded into a running game, its text isn't there yet
        if ("Ordo_Tweaks_AutoSurgeryXenotype_Tip".CanTranslate())
            TooltipHandler.TipRegion(new Rect(rect.x, rect.y, 330f, rect.height), "Ordo_Tweaks_AutoSurgeryXenotype_Tip".Translate());
    }

    // Baseliner, what the colony's people are, and a search through the rest
    public static List<FloatMenuOption> Options(SurgeryCondition cond)
    {
        var options = new List<FloatMenuOption>();
        var keys = new HashSet<string>();
        AddOption(options, keys, cond, KeyOf(XenotypeDefOf.Baseliner), XenotypeDefOf.Baseliner.LabelCap);
        foreach (var pawn in AutoSurgeryManager.GetTargetPawns(animals: false))
        {
            if (pawn.genes is { } genes)
                AddOption(options, keys, cond, genes.UniqueXenotype ? KeyOf(genes.xenotypeName) : KeyOf(genes.Xenotype),
                    genes.UniqueXenotype ? genes.XenotypeLabelCap : LabelOf(genes.Xenotype));
        }

        options.Add(new FloatMenuOption("ShowAll".Translate() + "...", new Choice(cond, null).Search));
        return options;
    }

    private static void AddOption(List<FloatMenuOption> options, HashSet<string> keys, SurgeryCondition cond, string key, string label)
    {
        if (keys.Add(key))
            options.Add(new FloatMenuOption(label, new Choice(cond, key).Choose));
    }

    private class Choice
    {
        private readonly SurgeryCondition cond;
        private readonly string key;

        public Choice(SurgeryCondition cond, string key)
        {
            this.cond = cond;
            this.key = key;
        }

        public void Choose() => cond.hediffPartLabel = key;

        public void Search() => Find.WindowStack.Add(new Dialog_DefSearchSelection<XenotypeDef>(DefDatabase<XenotypeDef>.AllDefsListForReading, Found));

        private void Found(XenotypeDef def)
        {
            if (def != null)
                cond.hediffPartLabel = KeyOf(def);
        }
    }
}

/// <summary>Adds a condition type from Auto Surgery Policy's menu.</summary>
public class AutoSurgeryConditionPick
{
    private readonly Action<ConditionType> onPick;
    private readonly int type;

    public AutoSurgeryConditionPick(Action<ConditionType> onPick, int type)
    {
        this.onPick = onPick;
        this.type = type;
    }

    public void Pick() => onPick((ConditionType)type);
}
