using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

// The line at the bottom of the four policy windows: whether the policy is as in new games, and buttons to change that
[StaticConstructorOnStartup]
public static class DefaultPolicyRow
{
    public const float Height = 26f;
    private const float Gap = 4f;
    private const float MaxAge = 0.5f;
    private const int MaxLines = 15;

    private static readonly Color DiffersColor = new(0.95f, 0.75f, 0.35f);

    private static Policy comparedPolicy;
    private static float comparedAt;
    private static Policy known;
    private static List<string> changes = new();
    private static List<NewPawns> users = new();

    static DefaultPolicyRow()
    {
        if (!ModDefaults.Active || !Ordo.ColonyRules.Parts.Policies)
            return;
        var harmony = new Harmony(PolicyThingsMod.HarmonyId);
        // First, so the others that draw there get what's left
        foreach (var window in new[]
                 {
                     typeof(Dialog_ManageApparelPolicies), typeof(Dialog_ManageFoodPolicies), typeof(Dialog_ManageDrugPolicies), typeof(Dialog_ManageReadingPolicies)
                 })
        {
            harmony.TryPatch(AccessTools.DeclaredMethod(window, "DoContentsRect"), window.Name + ".DoContentsRect",
                "that window doesn't show whether a policy is a default for new games",
                prefix: new HarmonyMethod(typeof(DefaultPolicyRow), nameof(DoContentsRect_Prefix)) { priority = Priority.First });
        }
    }

    public static void DoContentsRect_Prefix(
        Window __instance,
        ref Rect rect
    )
    {
        // Defaults edits its own list in windows derived from these
        if (!DefaultPolicies.Shown || PolicyIn(__instance) is not { } policy)
            return;
        Draw(rect.BottomPartPixels(Height), policy);
        rect.yMax -= Height + Gap;
    }

    private static Policy PolicyIn(
        Window window
    ) => window.GetType() == typeof(Dialog_ManageApparelPolicies) ? ((Dialog_ManageApparelPolicies)window).SelectedPolicy
        : window.GetType() == typeof(Dialog_ManageFoodPolicies) ? ((Dialog_ManageFoodPolicies)window).SelectedPolicy
        : window.GetType() == typeof(Dialog_ManageDrugPolicies) ? ((Dialog_ManageDrugPolicies)window).SelectedPolicy
        : window.GetType() == typeof(Dialog_ManageReadingPolicies) ? ((Dialog_ManageReadingPolicies)window).SelectedPolicy
        : null;

    private static void Compare(
        Policy policy
    )
    {
        var now = Time.realtimeSinceStartup;
        if (comparedPolicy == policy && now - comparedAt < MaxAge)
            return;
        comparedPolicy = policy;
        comparedAt = now;
        known = DefaultPolicies.For(policy);
        changes = known == null ? new List<string>() : PolicyDifferences.Between(known, policy);
        users = DefaultPolicies.UsersOf(policy);
    }

    private static void Draw(
        Rect rect,
        Policy policy
    )
    {
        Compare(policy);
        using var text = new TextBlock(GameFont.Small, TextAnchor.UpperLeft, Color.white);
        if (DefaultPolicies.CanSet)
        {
            if (Button(ref rect, "Ordo_PolicyThings_UseFor".Translate(), "Ordo_PolicyThings_UseForTip".Translate()))
                OpenUsers(policy);
            if (known == null)
            {
                if (Button(ref rect, "Ordo_PolicyThings_AddDefault".Translate(), "Ordo_PolicyThings_AddDefaultTip".Translate()))
                    Set(policy);
            }
            else if (changes.Count > 0 && Button(ref rect, "Ordo_PolicyThings_SetDefault".Translate(), "Ordo_PolicyThings_SetDefaultTip".Translate() + Lines(changes)))
                Set(policy);
        }

        if (changes.Count > 0 && DefaultPolicies.CanLoad && Button(ref rect, "Ordo_PolicyThings_ResetToDefault".Translate(),
                "Ordo_PolicyThings_ResetToDefaultTip".Translate()))
        {
            policy.CopyFrom(known);
            comparedPolicy = null;
        }

        var line = (known == null ? "Ordo_PolicyThings_NoDefault" : changes.Count > 0 ? "Ordo_PolicyThings_DiffersFromDefault" : "Ordo_PolicyThings_SameAsDefault").Translate().ToString();
        var usedBy = users.Where(user => user.Use).Select(user => user.Label).ToList();
        if (usedBy.Count > 0)
            line += " (" + usedBy.ToCommaList() + ")";
        using (new TextBlock(TextAnchor.MiddleLeft, changes.Count > 0 ? DiffersColor : Color.gray))
            Widgets.Label(rect, line.Truncate(rect.width));
        TooltipHandler.TipRegion(rect, line + "\n\n" + "Ordo_PolicyThings_DefaultTip".Translate() + (changes.Count > 0 ? Lines(changes) : ""));
    }

    private static void Set(
        Policy policy
    )
    {
        DefaultPolicies.Update(policy);
        comparedPolicy = null;
        Messages.Message("Ordo_PolicyThings_DefaultSet".Translate(policy.label), MessageTypeDefOf.PositiveEvent, false);
    }

    private static void OpenUsers(
        Policy policy
    ) => Find.WindowStack.Add(new FloatMenu(DefaultPolicies.UsersOf(policy).Select(user => new FloatMenuOption(user.Label, () =>
    {
        DefaultPolicies.Use(policy, user, !user.Use);
        comparedPolicy = null;
    }, user.Use ? Widgets.CheckboxOnTex : Widgets.CheckboxOffTex, Color.white)).ToList()));

    private static string Lines(
        List<string> lines
    )
    {
        var shown = string.Join("\n", lines.Take(MaxLines));
        return "\n\n" + (lines.Count > MaxLines ? "Ordo_PolicyThings_ExceptionMore".Translate(shown + "\n...", lines.Count - MaxLines).ToString() : shown);
    }

    // At the right end of the rect
    private static bool Button(
        ref Rect rect,
        string label,
        string tip
    )
    {
        var button = rect.RightPartPixels(Text.CalcSize(label).x + 16f);
        rect.xMax = button.xMin - Gap;
        TooltipHandler.TipRegion(button, tip);
        return Widgets.ButtonText(button, label);
    }
}
