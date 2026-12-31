using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// The "select xenogerm" window for implanting lists every xenogerm in a row of its own, and nothing says that one is
/// already meant for another pawn, whose surgery is canceled when it's chosen. With <c>XenogermSelectionGrouped</c> there's a
/// row per kind (see <see cref="XenogermKind"/>), which stands for the nearest one that's free, and says who the others are
/// for. The window's own list holds just those, so accepting works as before.
/// </summary>
[StaticConstructorOnStartup]
public static class XenogermSelection
{
    private static readonly ConditionalWeakTable<Dialog_SelectXenogerm, List<XenogermGroup>> Groups = new();

    static XenogermSelection()
    {
        if (!ModsConfig.BiotechActive)
        {
            return;
        }

        var harmony = new Harmony(typeof(XenogermSelection).Namespace);
        const string lost = "the list of xenogerms to implant has a row for each one";
        // Last, after SurgeryOrdersAcrossLevels has added those of other levels
        if (harmony.TryPatch(
                AccessTools.Method(typeof(Dialog_SelectXenogerm), nameof(Dialog_SelectXenogerm.DisplayXenogerms)),
                "Dialog_SelectXenogerm.DisplayXenogerms",
                lost,
                prefix: new HarmonyMethod(typeof(XenogermSelection), nameof(Prefix_DisplayXenogerms))))
        {
            harmony.TryPatch(
                AccessTools.Constructor(typeof(Dialog_SelectXenogerm), [typeof(Pawn), typeof(Map), typeof(Xenogerm), typeof(Action<Xenogerm>)]),
                "Dialog_SelectXenogerm",
                lost,
                postfix: new HarmonyMethod(typeof(XenogermSelection), nameof(Postfix_Constructor)) { priority = Priority.Last });
        }
    }

    public static void Postfix_Constructor(Dialog_SelectXenogerm __instance, Pawn pawn, Map map)
    {
        if (!TweaksSettings.XenogermSelectionGrouped)
        {
            return;
        }

        var groups = XenogermGroup.Make(__instance.xenogerms);
        __instance.xenogerms = groups.Select(group => Pick(group, pawn, map)).ToList();
        if (__instance.selected is { } selected)
        {
            var index = groups.FindIndex(group => group.all.Contains(selected));
            __instance.selected = index < 0 ? null : __instance.xenogerms[index];
        }

        Groups.Add(__instance, groups);
    }

    // The nearest free one. With none free, one that's at least not forbidden, and not meant for somebody, comes first
    private static Xenogerm Pick(XenogermGroup group, Pawn pawn, Map map) =>
        group.all.OrderBy(xenogerm => group.free.Contains(xenogerm) ? 0 : 1)
            .ThenBy(xenogerm => xenogerm.IsForbidden(Faction.OfPlayer) ? 1 : 0)
            .ThenBy(xenogerm => xenogerm.targetPawn != null ? 1 : 0)
            .ThenBy(xenogerm => xenogerm.MapHeld == map ? 0 : 1)
            .ThenBy(xenogerm => pawn is { Spawned: true } ? xenogerm.PositionHeld.DistanceToSquared(pawn.Position) : 0)
            .First();

    public static bool Prefix_DisplayXenogerms(Dialog_SelectXenogerm __instance, Rect rect)
    {
        if (!Groups.TryGetValue(__instance, out var groups))
        {
            return true;
        }

        Widgets.DrawMenuSection(rect);
        rect = rect.ContractedBy(4f);
        var height = groups.Count * XenogermRows.Height;
        var view = new Rect(0f, 0f, rect.width - (height > rect.height ? 16f : 0f), height);
        Widgets.BeginScrollView(rect, ref __instance.scrollPosition, view);
        for (var i = 0; i < groups.Count; i++)
        {
            var xenogerm = __instance.xenogerms[i];
            if (XenogermRows.Draw(new Rect(0f, i * XenogermRows.Height, view.width, XenogermRows.Height), i, groups[i], __instance.selected == xenogerm, usable: true, XenogermRows.Note(groups[i])))
            {
                __instance.selected = xenogerm;
            }
        }

        Widgets.EndScrollView();
        return false;
    }
}
