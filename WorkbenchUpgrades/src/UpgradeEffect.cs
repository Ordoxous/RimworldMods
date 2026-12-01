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
    // Added to the bench's value of stat, as a fraction of it (0.1 = +10%)
    public virtual float OffsetFor(
        StatDef stat
    ) => 0f;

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
