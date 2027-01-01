using System;
using System.Linq;
using System.Runtime.CompilerServices;
using ImprovedWorkbenches;
using RimWorld;
using Verse;

namespace Ordo.BillPolicies;

// The settings a crafting policy can hold. The order here is the order the manage window lists them in. They're saved
// by name, so they can be reordered.
public enum PolicyField
{
    RepeatMode,
    RepeatCount,
    TargetCount,
    PersonCounter,
    PauseWhenSatisfied,
    UnpauseWhenYouHave,
    CountEquipped,
    CountTainted,
    HitPoints,
    Quality,
    LookIn,
    CountAway,
    StoreMode,
    Worker,
    SkillRange,
    IngredientRadius,
}

public enum WorkerKind
{
    Anyone,
    Pawn,
    Slaves,
    Mechs,
    NonMechs,
}

// One set of bill settings: a policy's values, or a bill's as last seen, to tell which of them the player changed
public class BillSettings : IExposable
{
    public static readonly PolicyField[] AllFields = (PolicyField[])Enum.GetValues(typeof(PolicyField));

    public BillRepeatModeDef repeatMode = BillRepeatModeDefOf.RepeatCount;
    public int repeatCount = 1;
    public int targetCount = 10;

    // Everybody Gets One's person counter, as TD Find Lib's XML for a map-less copy of it. Null is EGO's default.
    // Not read by ReadFrom: comparing it means writing it out, so CraftingPolicies checks it only when its editor closes.
    public string personCounter;

    public bool pauseWhenSatisfied;
    public int unpauseWhenYouHave = 5;
    public bool includeEquipped;
    public bool includeTainted;
    public FloatRange hpRange = FloatRange.ZeroToOne;
    public QualityRange qualityRange = QualityRange.All;
    public ISlotGroup includeGroup;
    public bool countAway;
    public BillStoreModeDef storeMode = BillStoreModeDefOf.BestStockpile;
    public ISlotGroup storeGroup;
    public WorkerKind worker;
    public Pawn pawn;
    public IntRange allowedSkillRange = new(0, 20);
    public float ingredientSearchRadius = 999f;

    public static bool BwmActive => ModsConfig.IsActive("falconne.BWM");

    public static bool Exists(
        PolicyField field
    ) => field switch
    {
        PolicyField.CountAway => BwmActive,
        PolicyField.PersonCounter => Ego.Active,
        _ => true,
    };

    public void ReadFrom(
        Bill_Production bill
    )
    {
        repeatMode = bill.repeatMode;
        repeatCount = bill.repeatCount;
        targetCount = bill.targetCount;
        pauseWhenSatisfied = bill.pauseWhenSatisfied;
        unpauseWhenYouHave = bill.unpauseWhenYouHave;
        includeEquipped = bill.includeEquipped;
        includeTainted = bill.includeTainted;
        hpRange = bill.hpRange;
        qualityRange = bill.qualityRange;
        includeGroup = bill.GetIncludeSlotGroup();
        countAway = BwmActive && Bwm.GetCountAway(bill);
        storeMode = bill.GetStoreMode();
        storeGroup = bill.GetSlotGroup();
        pawn = bill.PawnRestriction;
        worker = pawn != null ? WorkerKind.Pawn
            : bill.SlavesOnly ? WorkerKind.Slaves
            : bill.MechsOnly ? WorkerKind.Mechs
            : bill.NonMechsOnly ? WorkerKind.NonMechs
            : WorkerKind.Anyone;
        allowedSkillRange = bill.allowedSkillRange;
        ingredientSearchRadius = bill.ingredientSearchRadius;
    }

    public void CopyFrom(
        BillSettings other
    )
    {
        foreach (var field in AllFields)
            CopyField(other, field);
    }

    public bool Same(
        BillSettings other,
        PolicyField field
    ) => field switch
    {
        PolicyField.RepeatMode => repeatMode == other.repeatMode,
        PolicyField.RepeatCount => repeatCount == other.repeatCount,
        PolicyField.TargetCount => targetCount == other.targetCount,
        PolicyField.PersonCounter => personCounter == other.personCounter,
        PolicyField.PauseWhenSatisfied => pauseWhenSatisfied == other.pauseWhenSatisfied,
        PolicyField.UnpauseWhenYouHave => unpauseWhenYouHave == other.unpauseWhenYouHave,
        PolicyField.CountEquipped => includeEquipped == other.includeEquipped,
        PolicyField.CountTainted => includeTainted == other.includeTainted,
        PolicyField.HitPoints => hpRange == other.hpRange,
        PolicyField.Quality => qualityRange == other.qualityRange,
        PolicyField.LookIn => includeGroup == other.includeGroup,
        PolicyField.CountAway => countAway == other.countAway,
        PolicyField.StoreMode => storeMode == other.storeMode && storeGroup == other.storeGroup,
        PolicyField.Worker => worker == other.worker && pawn == other.pawn,
        PolicyField.SkillRange => allowedSkillRange == other.allowedSkillRange,
        PolicyField.IngredientRadius => ingredientSearchRadius == other.ingredientSearchRadius,
        _ => true,
    };

    public void CopyField(
        BillSettings other,
        PolicyField field
    )
    {
        switch (field)
        {
            case PolicyField.RepeatMode: repeatMode = other.repeatMode; break;
            case PolicyField.RepeatCount: repeatCount = other.repeatCount; break;
            case PolicyField.TargetCount: targetCount = other.targetCount; break;
            case PolicyField.PersonCounter: personCounter = other.personCounter; break;
            case PolicyField.PauseWhenSatisfied: pauseWhenSatisfied = other.pauseWhenSatisfied; break;
            case PolicyField.UnpauseWhenYouHave: unpauseWhenYouHave = other.unpauseWhenYouHave; break;
            case PolicyField.CountEquipped: includeEquipped = other.includeEquipped; break;
            case PolicyField.CountTainted: includeTainted = other.includeTainted; break;
            case PolicyField.HitPoints: hpRange = other.hpRange; break;
            case PolicyField.Quality: qualityRange = other.qualityRange; break;
            case PolicyField.LookIn: includeGroup = other.includeGroup; break;
            case PolicyField.CountAway: countAway = other.countAway; break;
            case PolicyField.StoreMode:
                storeMode = other.storeMode;
                storeGroup = other.storeGroup;
                break;
            case PolicyField.Worker:
                worker = other.worker;
                pawn = other.pawn;
                break;
            case PolicyField.SkillRange: allowedSkillRange = other.allowedSkillRange; break;
            case PolicyField.IngredientRadius: ingredientSearchRadius = other.ingredientSearchRadius; break;
        }
    }

    // Repeat modes that count products: vanilla's Do until X, Everybody Gets One's per-person ones, and Tweaks' per-adult one
    private static bool CountsProducts(
        BillRepeatModeDef mode
    ) => mode == BillRepeatModeDefOf.TargetCount || mode.defName is "TD_PersonCount" or "TD_XPerPerson" or "Ordo_OnePerAdult";

    // Whether this field's value can go on bill, and if not, why, for the manage window and the bill rows
    public bool CanApply(
        Bill_Production bill,
        PolicyField field,
        out string reason
    )
    {
        reason = null;
        switch (field)
        {
            case PolicyField.RepeatMode when repeatMode != null && CountsProducts(repeatMode) && !bill.recipe.WorkerCounter.CanCountProducts(bill):
                reason = "Ordo_BillThings_Reason_CantCount".Translate(repeatMode.LabelCap);
                return false;
            case PolicyField.RepeatMode when repeatMode?.defName == "TD_WithSurplusIng" && bill.recipe.ingredients.Count != 1:
                reason = "Ordo_BillThings_Reason_Surplus".Translate(repeatMode.LabelCap);
                return false;
            case PolicyField.LookIn when includeGroup != null && SlotGroups.MapOf(includeGroup) != bill.Map:
                reason = "Ordo_BillThings_Reason_OtherMap".Translate(includeGroup.GroupingLabel);
                return false;
            case PolicyField.StoreMode when storeGroup != null && SlotGroups.MapOf(storeGroup) != bill.Map:
                reason = "Ordo_BillThings_Reason_OtherMap".Translate(storeGroup.GroupingLabel);
                return false;
            case PolicyField.StoreMode when storeGroup == null && storeMode == BillStoreModeDefOf.SpecificStockpile:
                reason = "Ordo_BillThings_Reason_NoStockpile".Translate();
                return false;
            default:
                return true;
        }
    }

    // Gives bill this field's value. A value that can't apply to it leaves the bill's own (see CanApply).
    public void ApplyTo(
        Bill_Production bill,
        PolicyField field
    )
    {
        if (!CanApply(bill, field, out _))
            return;
        switch (field)
        {
            case PolicyField.RepeatMode:
                if (repeatMode != null)
                    bill.repeatMode = repeatMode;
                break;
            case PolicyField.RepeatCount: bill.repeatCount = repeatCount; break;
            case PolicyField.TargetCount: bill.targetCount = targetCount; break;
            case PolicyField.PersonCounter:
                if (Ego.Active)
                    Ego.Apply(bill, personCounter);
                break;
            case PolicyField.PauseWhenSatisfied: bill.pauseWhenSatisfied = pauseWhenSatisfied; break;
            case PolicyField.UnpauseWhenYouHave: bill.unpauseWhenYouHave = unpauseWhenYouHave; break;
            case PolicyField.CountEquipped: bill.includeEquipped = includeEquipped; break;
            case PolicyField.CountTainted: bill.includeTainted = includeTainted; break;
            case PolicyField.HitPoints: bill.hpRange = hpRange; break;
            case PolicyField.Quality: bill.qualityRange = qualityRange; break;
            case PolicyField.LookIn: bill.SetIncludeGroup(includeGroup); break;
            case PolicyField.CountAway:
                if (BwmActive)
                    Bwm.SetCountAway(bill, countAway);
                break;
            case PolicyField.StoreMode:
                if (storeMode != null)
                    bill.SetStoreMode(storeMode, storeGroup);
                break;
            case PolicyField.Worker:
                switch (worker)
                {
                    case WorkerKind.Pawn when pawn != null: bill.SetPawnRestriction(pawn); break;
                    case WorkerKind.Slaves: bill.SetAnySlaveRestriction(); break;
                    case WorkerKind.Mechs: bill.SetAnyMechRestriction(); break;
                    case WorkerKind.NonMechs: bill.SetAnyNonMechRestriction(); break;
                    default: bill.SetAnyPawnRestriction(); break;
                }

                break;
            case PolicyField.SkillRange: bill.allowedSkillRange = allowedSkillRange; break;
            case PolicyField.IngredientRadius: bill.ingredientSearchRadius = ingredientSearchRadius; break;
        }
    }

    // For the library, which outlives this game: stockpiles and pawns go back to their defaults
    public void StripReferences()
    {
        includeGroup = null;
        if (storeGroup != null || storeMode == BillStoreModeDefOf.SpecificStockpile)
        {
            storeGroup = null;
            storeMode = BillStoreModeDefOf.BestStockpile;
        }

        if (worker == WorkerKind.Pawn)
        {
            worker = WorkerKind.Anyone;
            pawn = null;
        }
    }

    // The value as the manage window shows it
    public string Describe(
        PolicyField field
    )
    {
        switch (field)
        {
            case PolicyField.RepeatMode: return repeatMode?.LabelCap ?? "-";
            case PolicyField.RepeatCount: return repeatCount + "x";
            case PolicyField.TargetCount: return targetCount.ToString();
            case PolicyField.PersonCounter: return Ego.Active ? Ego.Describe(personCounter) : "-";
            case PolicyField.PauseWhenSatisfied: return YesNo(pauseWhenSatisfied);
            case PolicyField.UnpauseWhenYouHave: return unpauseWhenYouHave.ToString();
            case PolicyField.CountEquipped: return YesNo(includeEquipped);
            case PolicyField.CountTainted: return YesNo(includeTainted);
            case PolicyField.HitPoints: return hpRange.min.ToStringPercent() + " - " + hpRange.max.ToStringPercent();
            case PolicyField.Quality: return qualityRange.min.GetLabel() + " - " + qualityRange.max.GetLabel();
            case PolicyField.LookIn:
                return includeGroup == null ? "IncludeFromAll".Translate().ToString() : "IncludeSpecific".Translate(SlotGroups.Label(includeGroup)).ToString();
            case PolicyField.CountAway: return YesNo(countAway);
            case PolicyField.StoreMode:
                if (storeMode == BillStoreModeDefOf.SpecificStockpile && storeGroup != null)
                    return string.Format(BillStoreModeDefOf.SpecificStockpile.LabelCap, SlotGroups.Label(storeGroup));
                return storeMode?.LabelCap ?? "-";
            case PolicyField.Worker:
                return worker switch
                {
                    WorkerKind.Pawn => pawn?.LabelShortCap ?? "AnyWorker".Translate().ToString(),
                    WorkerKind.Slaves => "AnySlave".Translate(),
                    WorkerKind.Mechs => "AnyMech".Translate(),
                    WorkerKind.NonMechs => "AnyNonMech".Translate(),
                    _ => "AnyWorker".Translate(),
                };
            case PolicyField.SkillRange: return allowedSkillRange.min + " - " + allowedSkillRange.max;
            case PolicyField.IngredientRadius:
                return ingredientSearchRadius >= Bill.MaxIngredientSearchRadius
                    ? "Unlimited".TranslateSimple()
                    : ingredientSearchRadius.ToString("F0");
            default: return "";
        }
    }

    private static string YesNo(
        bool value
    ) => (value ? "Yes" : "No").Translate();

    public void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            // A stockpile or pawn that's gone can't be saved as a reference
            if (!SlotGroups.StillExists(includeGroup))
                includeGroup = null;
            if (!SlotGroups.StillExists(storeGroup))
            {
                storeGroup = null;
                if (storeMode == BillStoreModeDefOf.SpecificStockpile)
                    storeMode = BillStoreModeDefOf.BestStockpile;
            }

            if (pawn != null && pawn.Discarded)
            {
                pawn = null;
                worker = WorkerKind.Anyone;
            }
        }

        Scribe_Defs.Look(ref repeatMode, "repeatMode");
        Scribe_Values.Look(ref repeatCount, "repeatCount", 1);
        Scribe_Values.Look(ref targetCount, "targetCount", 10);
        Scribe_Values.Look(ref personCounter, "personCounter");
        Scribe_Values.Look(ref pauseWhenSatisfied, "pauseWhenSatisfied");
        Scribe_Values.Look(ref unpauseWhenYouHave, "unpauseWhenYouHave", 5);
        Scribe_Values.Look(ref includeEquipped, "includeEquipped");
        Scribe_Values.Look(ref includeTainted, "includeTainted");
        Scribe_Values.Look(ref hpRange, "hpRange", FloatRange.ZeroToOne);
        Scribe_Values.Look(ref qualityRange, "qualityRange", QualityRange.All);
        SlotGroups.Look(ref includeGroup, "includeGroup");
        Scribe_Values.Look(ref countAway, "countAway");
        Scribe_Defs.Look(ref storeMode, "storeMode");
        SlotGroups.Look(ref storeGroup, "storeGroup");
        Scribe_Values.Look(ref worker, "worker");
        Scribe_References.Look(ref pawn, "pawn");
        Scribe_Values.Look(ref allowedSkillRange, "allowedSkillRange", new IntRange(0, 20));
        Scribe_Values.Look(ref ingredientSearchRadius, "ingredientSearchRadius", 999f);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            repeatMode ??= BillRepeatModeDefOf.RepeatCount;
            storeMode ??= BillStoreModeDefOf.BestStockpile;
            if (worker == WorkerKind.Pawn && pawn == null)
                worker = WorkerKind.Anyone;
        }
    }
}

// Saving, listing and checking the stockpiles and shelves a policy points at, the way Bill_Production saves its own
public static class SlotGroups
{
    public static Map MapOf(
        ISlotGroup group
    ) => group switch
    {
        SlotGroup slotGroup => slotGroup.parent?.Map,
        StorageGroup storageGroup => storageGroup.Map,
        _ => null,
    };

    // The group's name, and its map's when the colony has more than one
    public static string Label(
        ISlotGroup group
    )
    {
        var label = group.GroupingLabel ?? "-";
        var map = MapOf(group);
        return map != null && Find.Maps.Count(m => MultiFloorsStack.IsHome(m) || m.mapPawns.AnyColonistSpawned) > 1 && map.Parent != null
            ? label + " (" + map.Parent.LabelCap + ")"
            : label;
    }

    // Every stockpile, linked shelf group and named storage building on the player's maps, as the bill window lists them
    public static System.Collections.Generic.IEnumerable<ISlotGroup> AllOnPlayerMaps()
    {
        foreach (var map in Find.Maps.Where(map => MultiFloorsStack.IsHome(map) || map.mapPawns.AnyColonistSpawned))
        {
            var seen = new System.Collections.Generic.HashSet<ISlotGroup>();
            foreach (var slotGroup in map.haulDestinationManager.AllGroupsListInPriorityOrder)
            {
                if (slotGroup.StorageGroup != null)
                {
                    if (seen.Add(slotGroup.StorageGroup))
                        yield return slotGroup.StorageGroup;
                }
                else if (slotGroup.parent is not Building_Storage storage || storage is IRenameable)
                {
                    if (seen.Add(slotGroup))
                        yield return slotGroup;
                }
            }
        }
    }

    public static bool StillExists(
        ISlotGroup group
    )
    {
        switch (group)
        {
            case null:
                return true;
            case StorageGroup storageGroup:
                return storageGroup.Map != null && storageGroup.MemberCount > 0;
            case SlotGroup { parent: Zone zone }:
                return zone.zoneManager != null && zone.zoneManager.AllZones.Contains(zone);
            case SlotGroup { parent: Thing thing }:
                return !thing.Destroyed;
            default:
                return false;
        }
    }

    public static void Look(
        ref ISlotGroup group,
        string key
    )
    {
        ILoadReferenceable reference = null;
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            reference = group switch
            {
                ILoadReferenceable referenceable => referenceable,
                SlotGroup { parent: ILoadReferenceable parent } => parent,
                _ => null,
            };
            Scribe_References.Look(ref reference, key);
            return;
        }

        Scribe_References.Look(ref reference, key);
        if (Scribe.mode != LoadSaveMode.ResolvingCrossRefs)
            return;
        group = reference switch
        {
            ISlotGroup slotGroup => slotGroup,
            ISlotGroupParent parent => parent.GetSlotGroup(),
            _ => null,
        };
    }
}

// Better Workbench Management's "Count when away", which it keeps in a world component of its own. Only called while
// BWM is active, so its types are never resolved without it.
public static class Bwm
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool GetCountAway(
        Bill_Production bill
    ) => Find.World?.GetComponent<ExtendedBillDataStorage>()?.GetExtendedDataFor(bill)?.CountAway ?? false;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SetCountAway(
        Bill_Production bill,
        bool value
    )
    {
        var data = Find.World?.GetComponent<ExtendedBillDataStorage>()?.GetOrCreateExtendedDataFor(bill);
        if (data != null)
            data.CountAway = value;
    }
}
