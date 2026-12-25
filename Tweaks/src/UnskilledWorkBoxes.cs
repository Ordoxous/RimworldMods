using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Work tab cells for work no skill affects draw as a flat, dim box that's the same for every pawn, instead of a skill shade.
/// Vanilla's <see cref="WidgetsWork.DrawWorkBoxBackground"/> shades by <see cref="Pawn_SkillTracker.AverageOfRelevantSkillsFor"/>,
/// which is 3 for a work type with no relevant skill, so every pawn's cell looked like an awful skill. Fluffy's Work Tab draws
/// its work type and work giver cells through the same method.
/// <para>
/// Also covered are work types whose relevant skill changes nothing about the work (<see cref="SkillDoesNothing"/>). Their
/// defs are left alone, and only the drawing changes: a skill is disabled for a pawn when every work type listing it is, so
/// removing Social from Childcare would disable it for slaves, who can't be wardens.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class UnskilledWorkBoxes
{
    // Multiplies the mid-skill texture: a level grey, darker than a good pawn's cell and lighter than a bad one's.
    private static readonly Color Tint = new(0.55f, 0.55f, 0.55f);

    // Checked against the 1.7 code and defs of the player's mod list (2026-12-24):
    // - Childcare (Social): feeding, playing with, carrying and teaching children. A lesson's learning rate comes from the
    //   student alone (JobDriver_Lessongiving); the teacher's skills only choose which skill is taught.
    // - FSFNurse (Medicine): Complex Jobs moves feeding patients and prisoners, visiting the sick, bedpans and washing here;
    //   tending stays in Doctor, rescuing goes to its Rescue work type.
    // - FSFRefining (Crafting): every refinery bill is timed by GeneralLaborSpeed, which has no skill factor, and makes
    //   nothing with a quality.
    // - KAU_FinishingOff (Melee): Allow Utilities' finish off always kills (JobDriver_FinishOff.DoExecution).
    private static readonly HashSet<string> SkillDoesNothing =
    [
        "Childcare",
        "FSFNurse",
        "FSFRefining",
        "KAU_FinishingOff",
    ];

    static UnskilledWorkBoxes()
    {
        var harmony = new Harmony(typeof(UnskilledWorkBoxes).Namespace);

        harmony.TryPatch(
            AccessTools.Method(typeof(WidgetsWork), "DrawWorkBoxBackground"),
            "WidgetsWork.DrawWorkBoxBackground",
            "work tab cells of work types no skill affects keep their skill shading",
            prefix: new HarmonyMethod(Prefix_DrawWorkBoxBackground)
        );
    }

    public static bool IsUnskilled(
        WorkTypeDef workDef
    )
    {
        return workDef.relevantSkills.Count == 0 || SkillDoesNothing.Contains(workDef.defName);
    }

    // Skipping the original skips only what doesn't apply to these types: the skill shade, the "very bad skill" warning and
    // the passion icon. The precept warning is kept.
    public static bool Prefix_DrawWorkBoxBackground(
        Rect rect,
        Pawn p,
        WorkTypeDef workDef
    )
    {
        if (!IsUnskilled(workDef) || !TweaksSettings.UnskilledWorkBoxes)
        {
            return true;
        }

        var color = GUI.color;
        GUI.color = new Color(Tint.r, Tint.g, Tint.b, color.a);
        GUI.DrawTexture(rect, WidgetsWork.WorkBoxBGTex_Mid);
        if (p.Ideo != null && p.Ideo.IsWorkTypeConsideredDangerous(workDef))
        {
            GUI.color = Color.white;
            GUI.DrawTexture(rect, WidgetsWork.WorkBoxOverlay_PreceptWarning);
        }

        GUI.color = Color.white;
        return false;
    }
}
