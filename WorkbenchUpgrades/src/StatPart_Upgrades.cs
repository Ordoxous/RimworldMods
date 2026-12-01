using System.Collections.Generic;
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
    // The defs with upgrade slots. HP and flammability are read for every thing in the game, so the part rules most out
    // with one set lookup before looking for the comp.
    private static HashSet<ThingDef> slotted;

    private static bool Slotted(
        Thing thing
    )
    {
        slotted ??= new HashSet<ThingDef>(DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.HasComp(typeof(CompUpgradeSlots))));
        return thing != null && slotted.Contains(thing.def);
    }

    // After a def reload the set is rebuilt
    public static void ResetCache() => slotted = null;

    public override void TransformValue(
        StatRequest req,
        ref float val
    )
    {
        if (Slotted(req.Thing) && req.Thing.TryGetComp<CompUpgradeSlots>() is { } slots)
        {
            val *= 1f + slots.OffsetFor(parentStat);
        }
    }

    public override string ExplanationPart(
        StatRequest req
    )
    {
        if (!Slotted(req.Thing) || req.Thing.TryGetComp<CompUpgradeSlots>() is not { } slots)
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
