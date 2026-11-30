using RimWorld;
using Verse;

namespace Ordo.IngredientStaging;

[DefOf]
public static class StagingDefOf
{
    public static JobDef Ordo_StageIngredient;

    public static ReservationLayerDef Ordo_StagingDelivery;

    static StagingDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(StagingDefOf));
}
