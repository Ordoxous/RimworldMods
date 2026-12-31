using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

[StaticConstructorOnStartup]
public static class Patches
{
    static Patches()
    {
        var harmony = new Harmony(typeof(Patches).Namespace);
        harmony.TryPatch(AccessTools.Method(typeof(SocialCardUtility), nameof(SocialCardUtility.DrawPawnRoleSelection)),
            "SocialCardUtility.DrawPawnRoleSelection", "the Social tab opens the game's role menu instead of the role window",
            prefix: new HarmonyMethod(typeof(Patches), nameof(RoleButtonPrefix)) { priority = Priority.Last });
        harmony.TryPatch(AccessTools.Method(typeof(PawnRoleSelectionWidgetBase<RitualRole>), "DrawPawnPortraitInternal"),
            "PawnRoleSelectionWidgetBase.DrawPawnPortraitInternal", "portraits in the role change ritual don't show levels",
            postfix: new HarmonyMethod(typeof(Patches), nameof(PortraitPostfix)));
        harmony.TryPatch(AccessTools.Method(typeof(PawnRitualRoleSelectionWidget), "ExtraTipContents"),
            "PawnRitualRoleSelectionWidget.ExtraTipContents", "portrait tooltips in the role change ritual don't explain the level",
            postfix: new HarmonyMethod(typeof(Patches), nameof(PortraitTipPostfix)));
    }

    // The button is where the game draws it, but opens the window. Last, and not when another mod hid the button (VFE Tribals
    // does before its culture research), which __runOriginal tells
    public static bool RoleButtonPrefix(
        Pawn pawn,
        Rect rect,
        bool __runOriginal
    )
    {
        if (!__runOriginal || !RoleThingsMod.Settings.roleWindow || !pawn.IsFreeNonSlaveColonist || pawn.Ideo == null)
            return __runOriginal;

        var size = SocialCardUtility.RoleChangeButtonSize;
        var button = new Rect(rect.width - 150f, rect.y + rect.height / 2f - 14f, size.x, size.y) { xMax = rect.width - 30f };
        if (Widgets.ButtonText(button, "ChooseRole".Translate() + "..."))
            Find.WindowStack.Add(new Window_Roles(pawn));
        return false;
    }

    // The generic widget's code is shared between its closed types, so a psychic ritual's widget comes here too
    public static RoleRating RatingFor(
        object widget,
        Pawn pawn
    ) => RoleThingsMod.Settings.portraitLevels && widget is PawnRitualRoleSelectionWidget { ritualAssignments.RoleChangeSelection: { } role }
        ? RoleRanking.For(role).Of(pawn)
        : null;

    // Top left: the game's own icons fill the portrait from the bottom right
    public static void PortraitPostfix(
        object __instance,
        Rect r,
        Pawn pawn,
        float scale
    )
    {
        if (RatingFor(__instance, pawn) is { Blocked: null, Skill: not null } rating)
            LevelBadge.Draw(new Rect(r.x, r.y, 20f * scale, 18f * scale), rating);
    }

    public static void PortraitTipPostfix(
        object __instance,
        Pawn pawn,
        ref string __result
    )
    {
        if (RatingFor(__instance, pawn) is not { } rating)
            return;

        var line = rating.Blocked?.Colorize(ColorLibrary.RedReadable) ?? (rating.Skill == null ? null
            : $"  - {rating.Skill.def.LabelCap}: {(rating.Skill.TotallyDisabled ? "-" : rating.Level.ToString())}");
        if (line != null)
            __result = __result.NullOrEmpty() ? line : __result.TrimEnd() + "\n" + line;
    }
}
