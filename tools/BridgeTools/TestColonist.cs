using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools;

// The colonist every scenario gets: the same one each time. The game's own generator picks traits, backstories (and with them
// what they're incapable of), skills, addictions, pocket contents and clothes at random, so a scenario that doesn't care about
// one of those fails now and then because of it. One that does care sets it on the colonist it gets.
public static class TestColonist
{
    public const int SkillLevel = 8;
    private const float Age = 30f;

    private static BackstoryDef childhood;
    private static BackstoryDef adulthood;

    // Not spawned yet. Healthy, unarmed, with empty pockets, no traits or passions, every skill at SkillLevel and capable of all
    // work. Dressed is a cloth shirt and pants of normal quality. The number names them apart: "Tester 1".
    public static Pawn Make(
        int number = 1,
        bool dressed = false
    )
    {
        // Seeded for what isn't set below: looks, and whatever mods add
        Rand.PushState(7919 * number);
        try
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                PawnKindDefOf.Colonist,
                Faction.OfPlayer,
                forceGenerateNewPawn: true,
                canGeneratePawnRelations: false,
                allowFood: false,
                allowAddictions: false,
                fixedBiologicalAge: Age,
                fixedChronologicalAge: Age,
                fixedGender: Gender.Male,
                fixedIdeo: Faction.OfPlayer.ideos?.PrimaryIdeo,
                forbidAnyTitle: true,
                forcedXenotype: ModsConfig.BiotechActive ? XenotypeDefOf.Baseliner : null,
                forceNoGear: true
            ) { ForceBodyType = BodyTypeDefOf.Male });

            pawn.Name = new NameTriple("Tester", $"Tester {number}", "Colonist");
            pawn.story.Childhood = childhood ??= Plain(BackstorySlot.Childhood);
            pawn.story.Adulthood = adulthood ??= Plain(BackstorySlot.Adulthood);
            foreach (var trait in pawn.story.traits.allTraits.ToList())
                pawn.story.traits.RemoveTrait(trait);
            pawn.health.RemoveAllHediffs();
            pawn.equipment.DestroyAllEquipment();
            pawn.apparel.DestroyAll();
            pawn.inventory.DestroyAll();
            pawn.Notify_DisabledWorkTypesChanged();
            pawn.skills.Notify_SkillDisablesChanged();
            foreach (var skill in pawn.skills.skills)
            {
                skill.passion = Passion.None;
                skill.Level = SkillLevel;
                skill.xpSinceLastLevel = 0f;
            }

            pawn.guest.Recruitable = true;
            pawn.workSettings.EnableAndInitialize();
            if (dressed)
            {
                Wear(pawn, "Apparel_BasicShirt");
                Wear(pawn, "Apparel_Pants");
            }

            var wrong = Wrong(pawn).ToList();
            if (wrong.Count > 0)
                throw new InvalidOperationException($"The test colonist isn't as specified: {string.Join("; ", wrong)}. Set it in TestColonist.Make.");
            return pawn;
        }
        finally
        {
            Rand.PopState();
        }
    }

    // Makes a colonist incapable of exactly this kind of work, by a backstory of the base game, for a scenario about that
    public static void MakeIncapable(
        Pawn pawn,
        WorkTags work
    )
    {
        pawn.story.Adulthood = DefDatabase<BackstoryDef>.AllDefs
            .Where(def => def.slot == BackstorySlot.Adulthood && def.modContentPack?.IsCoreMod == true && def.workDisables == work && def.forcedTraits.NullOrEmpty())
            .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault() ?? throw new InvalidOperationException($"No backstory only disables {work}");
        pawn.Notify_DisabledWorkTypesChanged();
        pawn.skills.Notify_SkillDisablesChanged();
    }

    // What differs from the colonist described above, such as what a mod adds as pawns are generated
    public static IEnumerable<string> Wrong(
        Pawn pawn
    )
    {
        if (pawn.CombinedDisabledWorkTags != WorkTags.None)
            yield return $"incapable of {pawn.CombinedDisabledWorkTags}";
        if (pawn.story.traits.allTraits.Count > 0)
            yield return $"has traits {string.Join(", ", pawn.story.traits.allTraits.Select(trait => trait.def.defName))}";
        if (pawn.inventory.innerContainer.Any)
            yield return $"carries {string.Join(", ", pawn.inventory.innerContainer.Select(thing => thing.LabelCap))}";
        if (pawn.equipment.AllEquipmentListForReading.Count > 0)
            yield return $"is armed with {pawn.equipment.Primary?.LabelCap}";
        if (pawn.health.hediffSet.hediffs.Any(hediff => hediff.def.isBad))
            yield return $"has {string.Join(", ", pawn.health.hediffSet.hediffs.Where(hediff => hediff.def.isBad).Select(hediff => hediff.def.defName))}";
        if (pawn.skills.skills.Any(skill => skill.Level != SkillLevel))
            yield return $"has skills other than {SkillLevel}: {string.Join(", ", pawn.skills.skills.Where(skill => skill.Level != SkillLevel).Select(skill => $"{skill.def.defName} {skill.Level}"))}";
    }

    // Needs full, so nothing sends them off to eat, sleep or relax. After spawning, which can give them more needs.
    public static void FillNeeds(
        Pawn pawn
    )
    {
        foreach (var need in pawn.needs.AllNeeds)
            need.CurLevelPercentage = 1f;
    }

    // A backstory of the base game that changes nothing: the first by name, so it's the same each time
    private static BackstoryDef Plain(
        BackstorySlot slot
    ) => DefDatabase<BackstoryDef>.AllDefs
        .Where(def => def.slot == slot && def.modContentPack?.IsCoreMod == true && def.workDisables == WorkTags.None && def.requiredWorkTags == WorkTags.None
            && def.DisabledWorkTypes.Count == 0 && def.forcedTraits.NullOrEmpty() && def.shuffleable)
        .OrderBy(def => def.defName, StringComparer.Ordinal).First();

    private static void Wear(
        Pawn pawn,
        string defName
    )
    {
        var apparel = (Apparel)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName), ThingDefOf.Cloth);
        apparel.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
        pawn.apparel.Wear(apparel, false);
    }
}
