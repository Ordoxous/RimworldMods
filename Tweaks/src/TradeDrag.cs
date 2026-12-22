using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Pressing one of a row's count arrows (<c>&lt;</c>, <c>&lt;&lt;</c>, <c>&gt;</c>, <c>&gt;&gt;</c>, or the <c>0</c> that
/// stands in for a double arrow) and dragging up or down presses an arrow on the same side of the count box on every row
/// the mouse passes over, once per row. This works in every dialog that draws its rows with
/// <see cref="TransferableUIUtility.DoCountAdjustInterface"/>: trade, caravan forming, transport pods. The arrow the drag
/// started on fixes the side; on each row passed over, the arrow pressed is whichever one on that side the mouse is over,
/// single or double. So a drag down the "sell one" column sells one of each, and sliding across to the double arrows on
/// the way sells all of those rows instead. The row the drag started on gets the arrow it started on.
/// <para>
/// While a row is being drawn, <see cref="Widgets.ButtonText(Rect, string, bool, bool, bool, TextAnchor?)"/> hands its
/// arrows to <see cref="Button"/>. That draws and clicks the button as before, and follows the drag through IMGUI's own
/// events (mouse down, drag, up), not through <see cref="Input"/>'s per-frame state. A plain click still acts on release.
/// The trade dialog's group headers (<see cref="TradeDialog"/>) go through <see cref="Button"/> too, so a drag takes them
/// in. Never the currency row.
/// </para>
/// <para>
/// Drag Select (telardo.DragSelect) does the same for these arrows with a Harmony infix: an inner postfix on each of
/// their ButtonText calls that always replaces the button's result with its own. It would overwrite this one's, so while
/// this setting is on its trade-arrow postfix is skipped. Its other drags (work tab, paste buttons) are untouched.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class TradeDrag
{
    // The row DoCountAdjustInterfaceInternal is drawing, and its middle, which tells a left arrow from a right one
    private static Transferable _row;
    private static float _rowCenterX;

    // True while Button draws its own ButtonText, so the prefix lets that one through
    private static bool _drawing;

    // The arrow the mouse went down on, until it comes up: its row, side and label, and where (on screen, so the same
    // point whichever group or scroll view the button is in)
    private static object _downRow;
    private static int _downSide;
    private static string _downLabel;
    private static Vector2 _downAt;

    // The side being dragged: -1 left, 1 right, 0 no drag
    private static int _side;
    private static readonly HashSet<object> Pressed = [];

    // How far the mouse moves with the button held before it's a drag rather than a click, in UI pixels
    private const float DragDistance = 6f;

    /// <summary>Whether an arrow is being dragged, so the trade list scrolls at its edges.</summary>
    public static bool Dragging => _side != 0;

    static TradeDrag()
    {
        var harmony = new Harmony(typeof(TradeDrag).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(TransferableUIUtility), nameof(TransferableUIUtility.DoCountAdjustInterfaceInternal)),
            "TransferableUIUtility.DoCountAdjustInterfaceInternal",
            "dragging across the trade and transfer arrows doesn't press them",
            prefix: new HarmonyMethod(Prefix_DoCountAdjustInterfaceInternal),
            finalizer: new HarmonyMethod(Finalizer_DoCountAdjustInterfaceInternal)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonText),
                [typeof(Rect), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(TextAnchor?)]),
            "Widgets.ButtonText",
            "dragging across the trade and transfer arrows doesn't press them",
            prefix: new HarmonyMethod(Prefix_ButtonText)
        );

        if (ModsConfig.IsActive(DragSelectId))
        {
            harmony.TryPatch(
                AccessTools.Method("DragSelect.HarmonyPatch_TransferableUIUtility:DraggableButtonText"),
                "Drag Select's HarmonyPatch_TransferableUIUtility.DraggableButtonText",
                "Drag Select overrides the trade arrows, and Tweaks' drag across them doesn't work",
                prefix: new HarmonyMethod(Prefix_DragSelect)
            );
        }
    }

    public const string DragSelectId = "telardo.DragSelect";

    // Waylith's GUI.Button has no hot control: it remembers the rect the mouse went down on and clicks when the mouse comes
    // up on that rect. Clearing this forgets the press. Null if the game's GUI has no such field.
    private static readonly AccessTools.FieldRef<bool> ButtonDownActive =
        AccessTools.Field(typeof(GUI), "_buttonDownActive") is { IsStatic: true, FieldType: var type } field && type == typeof(bool)
            ? AccessTools.StaticFieldRefAccess<bool>(field)
            : null;

    private static void CancelButtonDown()
    {
        if (ButtonDownActive != null)
            ButtonDownActive() = false;
        else
            GUIUtility.hotControl = 0;
    }

    // Skips Drag Select's inner postfix on the arrows, leaving the button's result as Button gave it
    public static bool Prefix_DragSelect() => !TweaksSettings.TradeDragAcrossRows;

    public static void Prefix_DoCountAdjustInterfaceInternal(Rect rect, Transferable trad)
    {
        _row = trad;
        _rowCenterX = rect.Rounded().center.x;
    }

    public static void Finalizer_DoCountAdjustInterfaceInternal() => _row = null;

    // The only ButtonText calls while a row is set are its arrows. Patching the callee rather than rewriting the calls in
    // DoCountAdjustInterfaceInternal leaves those calls in place for other mods' infixes.
    public static bool Prefix_ButtonText(Rect rect, string label, bool drawBackground, bool doMouseoverSound, bool active,
        TextAnchor? overrideTextAnchor, ref bool __result)
    {
        if (_drawing || _row == null || _row is Tradeable { IsCurrency: true } || !TweaksSettings.TradeDragAcrossRows)
            return true;

        __result = Button(rect, label, _row, _rowCenterX, drawBackground, doMouseoverSound, active, overrideTextAnchor);
        return false;
    }

    /// <summary>
    /// An arrow button that also fires when a drag started on a matching arrow passes over it.
    ///   row: what the button adjusts, pressed at most once per drag
    ///   rowCenterX: the middle of the row's count box; the button is left of it or right of it
    /// </summary>
    public static bool Button(Rect rect, string label, object row, float rowCenterX, bool drawBackground = true, bool doMouseoverSound = true,
        bool active = true, TextAnchor? overrideTextAnchor = null)
    {
        var ev = Event.current;
        var side = rect.center.x < rowCenterX ? -1 : 1;
        var enabled = TweaksSettings.TradeDragAcrossRows;

        if (ev.rawType == EventType.MouseUp)
        {
            _side = 0;
            _downRow = null;
        }
        else if (ev.type == EventType.MouseDown && ev.button == 0)
        {
            // Any press starts over: a drag left behind by a release the dialog never saw ends here
            _side = 0;
            _downRow = null;
            if (enabled && active && Mouse.IsOver(rect))
            {
                _downRow = row;
                _downSide = side;
                _downLabel = label;
                _downAt = UI.GUIToScreenPoint(ev.mousePosition);
            }
        }

        // Far enough from where it went down with the button held: a drag. The button it started on stops being a click
        // (GUI.Button would otherwise press it again if the mouse comes up on it), and is pressed below like any other.
        var moving = ev.type == EventType.MouseDrag;
        if (enabled && moving && _side == 0 && _downRow != null
            && (UI.GUIToScreenPoint(ev.mousePosition) - _downAt).sqrMagnitude > DragDistance * DragDistance)
        {
            _side = _downSide;
            Pressed.Clear();
            CancelButtonDown();
        }

        bool clicked;
        _drawing = true;
        try
        {
            clicked = Widgets.ButtonText(rect, label, drawBackground, doMouseoverSound, active, overrideTextAnchor);
        }
        finally
        {
            _drawing = false;
        }

        if (clicked)
            return true;
        if (!enabled || !active || _side != side || Pressed.Contains(row))
            return false;

        // On the row it started on, the arrow it started on, wherever the mouse is now (not the other arrow on that side,
        // even if the mouse has slid onto it). On any other row, whichever arrow on the dragged side the mouse is over
        // while it moves (or, where Input reports the button, on every frame, so rows scrolling under a still mouse count
        // too), single or double.
        if (row == _downRow)
        {
            if (label != _downLabel)
                return false;
        }
        else if (!(Mouse.IsOver(rect) && (moving || ev.type == EventType.Repaint && Input.GetMouseButton(0))))
        {
            return false;
        }
        Pressed.Add(row);
        return true;
    }
}
