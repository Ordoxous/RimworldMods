using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.AllowedThings;

/// <summary>
/// Resizing for the inspect tabs that are mostly a filter. They draw to a static 300x480 WinSize, so their FillTab is made to
/// use the tab's own size instead, which is set before each draw. A tab stands on the inspect pane at the left of the screen,
/// so its top and right edges are the ones that move.
/// </summary>
public static class TabResizer
{
    public static readonly Vector2 VanillaSize = new(300f, 480f);
    private static readonly Vector2 StorageSize = new(640f, 480f);
    private static readonly Vector2 MinSize = new(300f, 320f);

    private const float EdgeWidth = 8f;

    // The top edge starts right of the checkbox MultiFloors' stair tab has there, and both end before the close button
    private const float TopEdgeStart = 160f;
    private const float CloseButtonSpace = 26f;

    private static readonly Type[] TabTypes =
    {
        typeof(ITab_Storage), typeof(ITab_PenAnimals), typeof(ITab_PenAutoCut), typeof(ITab_WindTurbineAutoCut)
    };

    // The ones whose FillTab was changed
    public static readonly HashSet<Type> Resizable = new();

    private static readonly FieldInfo SizeField = AccessTools.Field(typeof(InspectTabBase), nameof(InspectTabBase.size));

    // The size each tab was made with
    private static readonly ConditionalWeakTable<InspectTabBase, StrongBox<Vector2>> MadeWith = new();

    private static InspectTabBase dragged;
    private static bool dragsWidth;
    private static Vector2 dragStart;
    private static Vector2 sizeAtStart;

    public static void Patch(
        Harmony harmony
    )
    {
        foreach (var type in TabTypes)
        {
            if (harmony.TryPatch(
                    AccessTools.DeclaredMethod(type, "FillTab"),
                    $"{type.Name}.FillTab",
                    "that tab can't be resized",
                    postfix: new HarmonyMethod(typeof(TabResizer), nameof(Postfix_DrawEdges)),
                    transpiler: new HarmonyMethod(typeof(TabResizer), nameof(Transpiler_UseTabSize))
                ))
            {
                Resizable.Add(type);
            }
        }

        if (!harmony.TryPatch(
                AccessTools.Method(typeof(InspectTabBase), nameof(InspectTabBase.DoTabGUI)),
                "InspectTabBase.DoTabGUI",
                "tabs can't be resized",
                prefix: new HarmonyMethod(typeof(TabResizer), nameof(Prefix_SetSize))
            ))
        {
            Resizable.Clear();
        }
    }

    public static string ScreenOf(
        InspectTabBase tab
    ) => tab.GetType().FullName;

    // Not with the original panel, and not for another mod's tab made in another size, which may draw to that
    public static bool Resizes(
        InspectTabBase tab
    ) => Resizable.Any(type => type.IsInstanceOfType(tab)) && MadeSize(tab) == VanillaSize && !Patches.UsesOriginal(ScreenOf(tab));

    public static Vector2 SizeOf(
        InspectTabBase tab
    ) => Fit(tab, AllowedThingsMod.Settings.sizes.TryGetValue(ScreenOf(tab), out var size) ? size : DefaultSize(tab));

    public static void SetSize(
        InspectTabBase tab,
        Vector2 size
    ) => AllowedThingsMod.Settings.sizes[ScreenOf(tab)] = Fit(tab, size);

    public static void ResetSize(
        InspectTabBase tab
    )
    {
        if (AllowedThingsMod.Settings.sizes.Remove(ScreenOf(tab)))
            AllowedThingsMod.Settings.Write();
    }

    public static Vector2 DefaultSize(
        InspectTabBase tab
    ) => tab is ITab_Storage ? StorageSize : VanillaSize;

    private static Vector2 MadeSize(
        InspectTabBase tab
    ) => MadeWith.GetValue(tab, made => new StrongBox<Vector2>(made.size)).Value;

    private static Vector2 Fit(
        InspectTabBase tab,
        Vector2 size
    ) => Fit(size, new Vector2(UI.screenWidth, tab.PaneTopY - 30f));

    // A size saved on a larger screen still fits this one, but never below the smallest: a headless game's screen is 0x0
    public static Vector2 Fit(
        Vector2 size,
        Vector2 room
    ) => new(
        Mathf.Round(Mathf.Max(Mathf.Min(size.x, room.x), MinSize.x)),
        Mathf.Round(Mathf.Max(Mathf.Min(size.y, room.y), MinSize.y))
    );

    public static void Prefix_SetSize(
        InspectTabBase __instance
    )
    {
        if (!Resizable.Any(type => type.IsInstanceOfType(__instance)))
            return;
        if (!Resizes(__instance))
        {
            __instance.size = MadeSize(__instance);
            return;
        }

        if (dragged != null)
            Drag();
        __instance.size = SizeOf(__instance);
    }

    // Read from the real mouse, which can be outside the tab while it's dragged
    private static void Drag()
    {
        if (!Input.GetMouseButton(0))
        {
            dragged = null;
            AllowedThingsMod.Settings.Write();
            return;
        }

        var moved = UI.MousePositionOnUIInverted - dragStart;
        SetSize(dragged, dragsWidth
            ? new Vector2(sizeAtStart.x + moved.x, sizeAtStart.y)
            : new Vector2(sizeAtStart.x, sizeAtStart.y - moved.y));
    }

    // After the tab, whose own controls get the mouse first
    public static void Postfix_DrawEdges(
        InspectTabBase __instance
    )
    {
        if (!Resizes(__instance))
            return;
        var size = __instance.size;
        Edge(__instance, new Rect(size.x - EdgeWidth, CloseButtonSpace, EdgeWidth, size.y - CloseButtonSpace), true);
        Edge(__instance, new Rect(TopEdgeStart, 0f, size.x - TopEdgeStart - CloseButtonSpace, EdgeWidth), false);
    }

    private static void Edge(
        InspectTabBase tab,
        Rect rect,
        bool width
    )
    {
        var active = dragged == tab ? dragsWidth == width : dragged == null && Mouse.IsOver(rect);
        // A short grip in the middle
        var grip = width
            ? new Rect(rect.x + 3f, rect.center.y - 16f, 2f, 32f)
            : new Rect(rect.center.x - 16f, rect.y + 3f, 32f, 2f);
        if (active)
            Widgets.DrawHighlight(rect);
        Widgets.DrawBoxSolid(grip, active ? Color.white : Color.gray);
        TooltipHandler.TipRegionByKey(rect, "Ordo_AllowedThings_ResizeTip");

        if (Event.current.type != EventType.mouseDown || Event.current.button != 0 || !Mouse.IsOver(rect))
            return;
        if (Event.current.clickCount == 2)
        {
            dragged = null;
            ResetSize(tab);
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
        }
        else
        {
            dragged = tab;
            dragsWidth = width;
            dragStart = UI.MousePositionOnUIInverted;
            sizeAtStart = tab.size;
        }

        Event.current.Use();
    }

    // WinSize -> this.size, and the storage tab's priority button -> PriorityRow.Button
    public static IEnumerable<CodeInstruction> Transpiler_UseTabSize(
        IEnumerable<CodeInstruction> instructions,
        MethodBase original
    )
    {
        var winSize = AccessTools.DeclaredField(original.DeclaringType, "WinSize");
        var button = AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonText), new[]
        {
            typeof(Rect), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(TextAnchor?)
        });
        var replaced = 0;
        foreach (var instruction in instructions)
        {
            if (winSize != null && (instruction.opcode == OpCodes.Ldsfld || instruction.opcode == OpCodes.Ldsflda) &&
                Equals(instruction.operand, winSize))
            {
                replaced++;
                var load = instruction.opcode == OpCodes.Ldsfld ? OpCodes.Ldfld : OpCodes.Ldflda;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                yield return new CodeInstruction(load, SizeField);
            }
            else if (original.DeclaringType == typeof(ITab_Storage) && instruction.Calls(button))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                yield return CodeInstruction.Call(typeof(PriorityRow), nameof(PriorityRow.Button));
            }
            else
            {
                yield return instruction;
            }
        }

        if (replaced == 0)
            throw new InvalidOperationException("it doesn't use WinSize");
    }
}
