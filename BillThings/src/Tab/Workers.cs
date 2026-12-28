using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.BillThings;

// Who can work at a bench: the player's colonists, slaves and mechs on its map and the map's other MultiFloors levels
public static class Workers
{
    private static readonly Dictionary<ThingDef, List<WorkGiverDef>> givers = new();

    public static List<Pawn> On(
        Map map
    ) => MultiFloorsStack.WithLevels(map).SelectMany(level => level.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        .Where(pawn => (pawn.IsColonist || pawn.IsColonyMech) && pawn.workSettings is { EverWork: true }).ToList();

    // The work givers that do a recipe at a bench. Mods move recipes to other work types with requiredGiverWorkType.
    public static List<WorkGiverDef> GiversFor(
        ThingDef bench,
        RecipeDef recipe
    )
    {
        if (!givers.TryGetValue(bench, out var all))
        {
            givers[bench] = all = DefDatabase<WorkGiverDef>.AllDefsListForReading
                .Where(giver => giver.fixedBillGiverDefs != null && giver.fixedBillGiverDefs.Contains(bench) && giver.workType != null).ToList();
        }

        return recipe.requiredGiverWorkType == null ? all : all.Where(giver => giver.workType == recipe.requiredGiverWorkType).ToList();
    }

    public static bool Assigned(
        Pawn pawn,
        List<WorkGiverDef> givers
    ) => givers.Any(giver => (giver.canBeDoneByMechs || !pawn.IsColonyMech) && pawn.workSettings.WorkIsActive(giver.workType));

    // Whether someone assigned to the bench's work has the skills for a new bill of the recipe
    public static bool AnyoneCan(
        RecipeDef recipe,
        ThingDef bench,
        List<Pawn> pawns
    )
    {
        var recipeGivers = GiversFor(bench, recipe);
        // A bench no work giver lists is worked some other way, by a mod
        return recipeGivers.Count == 0 || pawns.Any(pawn => !pawn.Downed && Assigned(pawn, recipeGivers) && recipe.PawnSatisfiesSkillRequirements(pawn)
            && (!recipe.mechanitorOnlyRecipe || MechanitorUtility.IsMechanitor(pawn)));
    }
}
