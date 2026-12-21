using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.DrugPolicyUi;

// A tooltip on each pawn's drug policy in the Assign tab: when each scheduled group is next due for that pawn
public static class CooldownReadout
{
    // PawnColumnWorker_DrugPolicy.DoCell
    public static void DoCell_Postfix(
        Rect rect,
        Pawn pawn
    )
    {
        if (pawn.drugs?.CurrentPolicy == null || !Mouse.IsOver(rect))
            return;
        TooltipHandler.TipRegion(rect, new TipSignal(() => Text(pawn), pawn.thingIDNumber ^ 0x44525547));
    }

    // One line per scheduled group in the pawn's policy, or null if none is scheduled
    public static string Text(
        Pawn pawn
    )
    {
        var policy = pawn.drugs?.CurrentPolicy;
        if (policy == null)
            return null;
        var lines = new List<string>();
        foreach (var group in DrugGroups.All)
        {
            if (group.members.Count == 0)
                continue;
            var settings = PolicyGroups.For(policy, group);
            if (settings.allowScheduled)
                lines.Add($"{group.LabelCap}: {Status(pawn, group, settings)}");
        }

        if (lines.Count == 0)
            return "Ordo_DrugPolicyUi_ReadoutNone".Translate(policy.label);
        var text = new StringBuilder();
        text.AppendLine("Ordo_DrugPolicyUi_ReadoutTitle".Translate(policy.label));
        foreach (var line in lines)
            text.AppendLine("  " + line);
        return text.ToString().TrimEnd();
    }

    public static string Status(
        Pawn pawn,
        DrugGroup group,
        GroupSettings settings
    )
    {
        var intake = GroupIntake.Of(pawn.drugs, group);
        string due;
        if (settings.daysFrequency < 1f)
        {
            var doses = Mathf.RoundToInt(1f / settings.daysFrequency);
            due = "Ordo_DrugPolicyUi_ReadoutToday".Translate(intake.timesTakenToday, doses);
        }
        else if (!intake.everTaken)
        {
            due = "Ordo_DrugPolicyUi_ReadoutDueNow".Translate();
        }
        else
        {
            var days = intake.LastTakenDays + Mathf.RoundToInt(settings.daysFrequency) - GenDate.DaysPassed;
            due = days <= 0
                ? "Ordo_DrugPolicyUi_ReadoutDueNow".Translate()
                : days == 1
                    ? "Ordo_DrugPolicyUi_ReadoutDueTomorrow".Translate()
                    : "Ordo_DrugPolicyUi_ReadoutDueIn".Translate(days);
        }

        if (intake.everTaken && intake.lastDrug != null)
        {
            var ago = (Find.TickManager.TicksGame - intake.lastTakenTicks).ToStringTicksToPeriod(shortForm: true);
            due += " " + "Ordo_DrugPolicyUi_ReadoutLast".Translate(intake.lastDrug.label, ago).Colorize(ColoredText.SubtleGrayColor);
        }

        if (settings.onlyIfToleranceBelow < 1f)
        {
            foreach (var drug in group.members)
            {
                if (settings.Enabled(drug) && Tolerance.Blocks(pawn, drug, settings))
                {
                    due += " " + "Ordo_DrugPolicyUi_ReadoutTolerance".Translate(drug.label).Colorize(ColoredText.WarningColor);
                    break;
                }
            }
        }

        return due;
    }
}
