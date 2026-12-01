using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// What a fitted upgrade does to its bench. Each subclass overrides the hooks it uses; the bench adds up every fitted
/// upgrade's share, each scaled by that upgrade's quality and condition (see <see cref="UpgradeScale"/>).
/// </summary>
public abstract class UpgradeEffect
{
    // Optional: the effect only works while the bench's room has at least this much of a room stat, such as a
    // cleanroom's cleanliness
    public RoomStatDef requiredRoomStat;

    public float requiredRoomValue;

    public bool ActiveAt(
        Thing bench
    )
    {
        if (requiredRoomStat == null)
        {
            return true;
        }

        var room = bench.Spawned ? bench.GetRoom() : null;
        return room != null && !room.PsychologicallyOutdoors && room.GetStat(requiredRoomStat) >= requiredRoomValue;
    }

    // Levels taken off the skills bills at the bench require
    public virtual int SkillLevelsValue => 0;

    // Multiplies the ingredients a recipe at the bench needs
    public virtual float IngredientFactorFor(
        RecipeDef recipe
    ) => 1f;

    // Faster mech gestation, as a fraction
    public virtual float GestationSpeedValue => 0f;

    // Added to the bench's value of stat, as a fraction of it (0.1 = +10%)
    public virtual float OffsetFor(
        StatDef stat
    ) => 0f;

    // A fraction of a quality level for a product made at the bench
    public virtual float QualityFor(
        ThingDef product
    ) => 0f;

    // Extra yield, as a fraction, for a recipe done at the bench
    public virtual float YieldFor(
        RecipeDef recipe
    ) => 0f;

    // How much less likely a meal made at the bench is to be poisoned, as a fraction
    public virtual float FoodPoisonReductionValue => 0f;

    // Multiplies the fuel the bench burns and the power it draws
    public virtual float FuelFactorValue => 1f;

    public virtual float PowerFactorValue => 1f;

    // Whether bills at the bench make no filth
    public virtual bool SuppressesFilth => false;

    // Tool slots the bench gains while this is fitted
    public virtual int ExtraToolSlots => 0;

    // Multiplies how fast the bench's tools wear (a tool rack: below 1)
    public virtual float ToolWearFactor => 1f;

    // One line for the bench's inspect pane and stat explanations, at the given scale
    public abstract string Describe(
        float scale
    );

    public virtual IEnumerable<string> ConfigErrors()
    {
        yield break;
    }
}

/// <summary>A bench stat such as work or research speed, raised by a fraction of its value.</summary>
public class StatOffset : UpgradeEffect
{
    public StatDef stat;

    public float value;

    public override float OffsetFor(
        StatDef forStat
    ) => forStat == stat ? value : 0f;

    public override string Describe(
        float scale
    ) => $"{stat.LabelCap}: {(value * scale).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)}";

    public override IEnumerable<string> ConfigErrors()
    {
        if (stat == null)
        {
            yield return "StatOffset has no stat";
        }
    }
}

/// <summary>A tool rack: more tool slots on the bench, and its tools wear slower.</summary>
public class ToolRack : UpgradeEffect
{
    public int slots = 1;

    public float wearFactor = 1f;

    public override int ExtraToolSlots => slots;

    public override float ToolWearFactor => wearFactor;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_ToolRack".Translate(slots, (wearFactor - 1f).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}
