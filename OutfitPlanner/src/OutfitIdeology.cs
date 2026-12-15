using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// What the player's ideoligions think of an outfit, without picking a role: the clothing (nudity) precepts and the
// human leather ones, checked the way their thought workers check a pawn's worn apparel, and the apparel they desire.
// Each thought worker below is matched by class name, its _Social twin (what others think on seeing the wearer)
// included; a precept whose thought isn't one of these isn't checked.
public static class OutfitIdeology
{
    // A thought worker's condition over an outfit's items, true when the wearer would get the thought
    private static readonly Dictionary<string, Func<List<OutfitItem>, bool>> Conditions = new()
    {
        ["ThoughtWorker_Precept_GroinUncovered"] = items => !Covers(items, "Legs"),
        ["ThoughtWorker_Precept_GroinOrChestUncovered"] = items => !(Covers(items, "Torso") && Covers(items, "Legs")),
        ["ThoughtWorker_Precept_GroinChestOrHairUncovered"] = items =>
            !(Covers(items, "Torso") && Covers(items, "Legs") && Covers(items, "UpperHead", "FullHead")),
        ["ThoughtWorker_Precept_GroinChestHairOrFaceUncovered"] = items =>
            !(Covers(items, "Torso") && Covers(items, "Legs") && Covers(items, "UpperHead", "FullHead") && Covers(items, "Eyes", "FullHead")),
        ["ThoughtWorker_Precept_FaceCovered"] = items => Covers(items, "UpperHead"),

        // These three only apply in safe temperatures, which the warning says
        ["ThoughtWorker_Precept_AnyBodyPartCovered"] = items => Clothing(items).Any(),
        ["ThoughtWorker_Precept_AnyBodyPartButGroinCovered"] = items =>
            Clothing(items).Any(t => Has(t, "Torso") || !Has(t, "Legs")),
        ["ThoughtWorker_Precept_AnyBodyPartButHairOrFaceCovered"] = items =>
            Clothing(items).Any(t => Has(t, "Torso") || (!Has(t, "UpperHead") && !Has(t, "FullHead"))),

        ["ThoughtWorker_Precept_HumanLeatherApparel"] = items => HumanLeather(items).Any(),
    };

    private static readonly HashSet<string> OnlyInSafeTemperatures = new()
    {
        "ThoughtWorker_Precept_AnyBodyPartCovered",
        "ThoughtWorker_Precept_AnyBodyPartButGroinCovered",
        "ThoughtWorker_Precept_AnyBodyPartButHairOrFaceCovered",
    };

    public static bool Active => ModsConfig.IdeologyActive && Faction.OfPlayerSilentFail?.ideos != null;

    private static IEnumerable<Ideo> Ideos => Active ? Faction.OfPlayer.ideos.AllIdeos : Enumerable.Empty<Ideo>();

    // The gender the outfit is for: one-gender apparel decides it, otherwise either (None)
    public static Gender GenderOf(
        IEnumerable<OutfitItem> items
    )
    {
        var genders = items.Select(i => i.Thing.apparel.gender).Where(g => g != Gender.None).Distinct().ToList();
        return genders.Count == 1 ? genders[0] : Gender.None;
    }

    // Whether something aimed at a gender applies to an outfit for that gender (None: everyone, or either)
    private static bool Applies(
        Gender target,
        Gender outfit
    ) => target == Gender.None || outfit == Gender.None || target == outfit;

    // The precepts the outfit goes against, one line each: "<ideo>: <the thought> (<issue>: <precept>)". The player's
    // ideoligions unless others are given (the scenarios' own).
    public static List<string> Disliked(
        Outfit outfit,
        IEnumerable<Ideo> ideos = null
    )
    {
        var items = outfit.UsableItems.ToList();
        var gender = GenderOf(items);
        var lines = new List<string>();
        foreach (var ideo in ideos ?? Ideos)
        {
            foreach (var precept in ideo.PreceptsListForReading)
            {
                var thought = precept.def.comps?.OfType<PreceptComp_SituationalThought>()
                    .Select(c => c.thought)
                    .FirstOrDefault(t => t?.workerClass != null && Applies(t.gender, gender) && Conditions.TryGetValue(WorkerName(t), out var holds) && holds(items));
                if (thought == null)
                {
                    continue;
                }

                var worker = WorkerName(thought);
                var label = thought.stages?.FirstOrDefault()?.label ?? thought.defName;
                label = label.Replace("{0}", HumanLeather(items).FirstOrDefault()?.Thing.label ?? "");
                if (OnlyInSafeTemperatures.Contains(worker))
                {
                    label += " " + "Ordo.OutfitPlanner.InSafeTemperatures".Translate();
                }

                lines.Add("Ordo.OutfitPlanner.IdeoDislikes".Translate(ideo.name, label, $"{precept.def.issue?.label}: {precept.def.label}"));
            }
        }

        return lines;
    }

    // The apparel each ideoligion desires for the outfit's gender, one line each, with what the outfit has marked
    public static List<string> Desired(
        Outfit outfit,
        IEnumerable<Ideo> ideos = null
    )
    {
        var items = outfit.UsableItems.ToList();
        var gender = GenderOf(items);
        var lines = new List<string>();
        foreach (var ideo in ideos ?? Ideos)
        {
            var desired = ideo.PreceptsListForReading.OfType<Precept_Apparel>()
                .Where(p => p.apparelDef != null && Applies(p.TargetGender, gender))
                .Select(p => p.apparelDef)
                .Distinct()
                .Select(d => items.Any(i => i.Thing == d) ? $"{d.label} ✓".Colorize(ColorLibrary.Green) : d.label)
                .ToList();
            if (desired.Count > 0)
            {
                lines.Add("Ordo.OutfitPlanner.IdeoDesires".Translate(ideo.name, desired.ToCommaList()));
            }
        }

        return lines;
    }

    private static string WorkerName(
        ThoughtDef thought
    )
    {
        var name = thought.workerClass.Name;
        return name.EndsWith("_Social") ? name.Substring(0, name.Length - "_Social".Length) : name;
    }

    // By name, not BodyPartGroupDefOf, which still points at the old defs after a def hot reload
    private static bool Has(
        ThingDef thing,
        string group
    ) => thing.apparel.bodyPartGroups.Any(g => g.defName == group);

    private static bool Covers(
        List<OutfitItem> items,
        params string[] groups
    ) => items.Any(i => groups.Any(g => Has(i.Thing, g)));

    private static IEnumerable<ThingDef> Clothing(
        List<OutfitItem> items
    ) => items.Select(i => i.Thing).Where(t => t.apparel.countsAsClothingForNudity);

    // Items made of human leather: only those with it chosen as their material, as "any" leaves it to the bill
    private static IEnumerable<OutfitItem> HumanLeather(
        List<OutfitItem> items
    )
    {
        var leather = DefDatabase<ThingDef>.GetNamedSilentFail("Human")?.race?.leatherDef;
        return leather == null ? Enumerable.Empty<OutfitItem>() : items.Where(i => i.Stuff == leather);
    }
}
