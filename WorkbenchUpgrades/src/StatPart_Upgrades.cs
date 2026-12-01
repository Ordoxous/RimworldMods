using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// Added by patch to the bench stats upgrades raise: WorkTableWorkSpeedFactor, which Toils_Recipe.DoRecipeWork reads
/// through the recipe's workTableSpeedStat, and ResearchSpeedFactor, which JobDriver_Research reads.
/// </summary>
public class StatPart_Upgrades : StatPart
{
    public override void TransformValue(
        StatRequest req,
        ref float val
    )
    {
        if (req.Thing?.TryGetComp<CompUpgradeSlots>() is { } slots)
        {
            val *= 1f + slots.OffsetFor(parentStat);
        }
    }

    public override string ExplanationPart(
        StatRequest req
    )
    {
        if (req.Thing?.TryGetComp<CompUpgradeSlots>() is not { } slots)
        {
            return null;
        }

        var lines = slots.ActiveEffects
            .Where(entry => entry.effect.OffsetFor(parentStat) != 0f)
            .Select(entry => $"    {entry.upgrade.LabelCap}: {(entry.effect.OffsetFor(parentStat) * entry.scale).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)}")
            .ToList();
        if (lines.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder("Ordo_WorkbenchUpgrades_StatExplanation".Translate().Resolve());
        foreach (var line in lines)
        {
            text.AppendLine().Append(line);
        }

        return text.ToString();
    }
}
