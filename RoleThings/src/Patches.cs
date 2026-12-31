using System.Collections.Generic;
using System.Reflection.Emit;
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
        harmony.TryPatch(AccessTools.Method(typeof(Dialog_BeginRitual), "DrawRoleSelection"),
            "Dialog_BeginRitual.DrawRoleSelection", "the role change ritual's button opens the game's role menu instead of the role window",
            transpiler: new HarmonyMethod(typeof(Patches), nameof(RitualButtonTranspiler)));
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

    // The method's one text button, "Choose new role...", is drawn by RitualButton, which also gets the dialog and the pawn
    public static IEnumerable<CodeInstruction> RitualButtonTranspiler(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var button = AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonText),
            new[] { typeof(Rect), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(TextAnchor?) });
        var swapped = 0;
        foreach (var instruction in instructions)
        {
            if (button != null && instruction.Calls(button))
            {
                swapped++;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Patches), nameof(RitualButton))).MoveBlocksFrom(instruction);
            }
            else
            {
                yield return instruction;
            }
        }

        if (swapped != 1)
            Log.Warning($"[RoleThings] Found {swapped} buttons in the role change ritual's role row, not 1, so it may open the game's role menu.");
    }

    // True makes the game open its own menu
    public static bool RitualButton(
        Rect rect,
        string label,
        bool drawBackground,
        bool doMouseoverSound,
        bool active,
        TextAnchor? overrideTextAnchor,
        Dialog_BeginRitual dialog,
        Pawn pawn
    )
    {
        if (!Widgets.ButtonText(rect, label, drawBackground, doMouseoverSound, active, overrideTextAnchor))
            return false;
        if (!RoleThingsMod.Settings.roleWindow)
            return true;

        Find.WindowStack.Add(new Window_Roles(pawn, dialog));
        return false;
    }

    // The generic widget's code is shared between its closed types, so a psychic ritual's widget comes here too
    public static RoleRating RatingFor(
        object widget,
        Pawn pawn
    ) => RoleThingsMod.Settings.portraitLevels && widget is PawnRitualRoleSelectionWidget { ritualAssignments.RoleChangeSelection: { } role }
        ? RoleRanking.For(role).Of(pawn)
        : null;

    // Top left: the game's own icons fill the portrait from the bottom right, up to the top right corner when there are three.
    // MultiFloors puts the level of a pawn on another one there, so for a pawn on another map it goes below
    public static void PortraitPostfix(
        object __instance,
        Rect r,
        Pawn pawn,
        float scale
    )
    {
        if (RatingFor(__instance, pawn) is { Blocked: null, Skill: not null } rating)
            LevelBadge.Draw(BadgeRect(r, scale, pawn.Map != ((PawnRitualRoleSelectionWidget)__instance).target.Map), rating);
    }

    private static Rect BadgeRect(
        Rect portrait,
        float scale,
        bool below
    ) => new(portrait.x, portrait.y + (below ? 17f * scale : 0f), 20f * scale, (below ? 16f : 18f) * scale);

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
