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
        Window from = null
    )
    {
        if (pawn.Ideo?.GetPrecept(PreceptDefOf.RoleChange) is not Precept_Ritual ritual)
            return false;

        var target = ritual.targetFilter.BestTarget(pawn, TargetInfo.Invalid);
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
}
