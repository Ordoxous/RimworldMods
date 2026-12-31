using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.RoleThings;

public static class RoleChange
{
    // Opens the role change ritual's window for the colonist, as the game's own menu does. A null role takes theirs away.
    // Without a place for the ritual it says so, and leaves the role window open
    public static bool Begin(
        Pawn pawn,
        Precept_Role role,
        Window from = null,
        TargetInfo? at = null
    )
    {
        if (pawn.Ideo?.GetPrecept(PreceptDefOf.RoleChange) is not Precept_Ritual ritual)
            return false;

        var target = at ?? ritual.targetFilter.BestTarget(pawn, TargetInfo.Invalid);
        if (!target.IsValid)
        {
            Messages.Message((Find.IdeoManager.classicMode ? "AbilityDisabledNoRitualSpot" : "AbilityDisabledNoAltarIdeogramOrRitualsSpot").Translate(),
                pawn, MessageTypeDefOf.RejectInput, false);
            return false;
        }

        if (ritual.GetRitualBeginWindow(target, null, null, pawn, new Dictionary<string, Pawn> { { "role_changer", pawn } }) is not Dialog_BeginRitual dialog)
            return false;

        dialog.SetRoleToChangeTo(role);
        from?.Close(false);
        Find.WindowStack.Add(dialog);
        return true;
    }

    // Puts the choice into a role change ritual's window that's already open. For another colonist than its role changer it's
    // opened anew for them, at the same place if they can come to it: one chosen beforehand can't be swapped out
    public static bool Set(
        Dialog_BeginRitual dialog,
        Pawn changer,
        Pawn pawn,
        Precept_Role role
    )
    {
        if (pawn != changer)
            return Begin(pawn, role, dialog, dialog.assignments.AllCandidatePawns.Contains(pawn) ? dialog.target : null);

        // The confirmation the game's own menu sets
        var current = pawn.Ideo?.GetRole(pawn);
        if (role != null)
        {
            var details = RitualUtility.RoleChangeConfirmation(pawn, current, role);
            dialog.confirmText = "ChooseRoleConfirmAssign".Translate(role.Named("ROLE"), pawn.Named("PAWN"))
                + (details.NullOrEmpty() ? "" : "\n\n" + details) + "\n\n" + "ChooseRoleConfirmAssignPostfix".Translate();
        }
        else if (current != null)
        {
            dialog.confirmText = "ChooseRoleConfirmUnassign".Translate(current.Named("ROLE"), pawn.Named("PAWN"))
                + "\n\n" + "ChooseRoleConfirmAssignPostfix".Translate();
        }

        dialog.SetRoleToChangeTo(role);
        return true;
    }
}
