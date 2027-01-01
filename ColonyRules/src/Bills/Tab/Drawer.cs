using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NiceBillTab;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

// Every private member of Nice Bill Tab and its Expansion this mod uses, looked up once. Ready is false when Nice Bill
// Tab no longer has one the cards need, and its own cards are drawn then.
[StaticConstructorOnStartup]
public static class Drawer
{
    // By name, and the delegates with its types as Delegate: without Nice Bill Tab this class has to load, with everything null
    private static readonly Type Tab = AccessTools.TypeByName("NiceBillTab.TabBillsDrawer");
    private static readonly Type Assets = AccessTools.TypeByName("NiceBillTab.Assets");
    private static readonly Type SideBySide = AccessTools.TypeByName("NiceBillTabExpansion.NiceBillTab.SideBySideBillsTabDrawer");

    private static readonly Delegate background = Tab == null ? null : MakeBackground();
    public static readonly Action<Bill_Production, RecipeDef> Minus = Delegate<Action<Bill_Production, RecipeDef>>("MinusAction");
    public static readonly Action<Bill_Production, RecipeDef> Plus = Delegate<Action<Bill_Production, RecipeDef>>("PlusAction");
    public static readonly Action<Bill_Production, RecipeDef> PlusMinusSound = Delegate<Action<Bill_Production, RecipeDef>>("PlusMinusActionTrigger");
    // Selects a recipe on a click and adds a bill on a double click
    private static readonly Delegate recipeClick = Tab == null ? null : MakeRecipeClick();

    public static readonly Texture2D PauseIcon = Texture("ButtonPause", TexButton.Suspend);
    public static readonly Texture2D PlayIcon = Texture("ButtonPlay", TexButton.Suspend);
    public static readonly Texture2D Arrow = Texture("ArrowEdge", BaseContent.ClearTex);
    public static readonly Texture2D Infinity = Texture("InfTex", null);

    private static readonly FieldInfo treeRoot = Tab == null ? null : AccessTools.Field(AccessTools.TypeByName("NiceBillTab.CategoryTreeBuilder"), "rootNode");
    private static readonly FieldInfo ownScroll = Tab == null ? null : AccessTools.Field(Tab, "scrollPosition");
    private static readonly FieldInfo expansionScroll = SideBySide == null ? null : AccessTools.Field(SideBySide, "billScrollPosition");
    private static readonly MethodInfo sideBySideOn = SideBySide == null ? null : AccessTools.PropertyGetter(SideBySide, "Enabled");

    public static readonly MethodInfo ExpansionSearch = SideBySide == null ? null : AccessTools.Method(SideBySide, "DrawRecipeSearch");

    private static readonly AccessTools.FieldRef<bool> dragging = Static<bool>("isDragging");
    private static readonly AccessTools.FieldRef<int> draggedIndex = Static<int>("draggedBillIndex");
    private static readonly AccessTools.FieldRef<List<(float, float)>> cardHeights = Static<List<(float, float)>>("lastBillHeight");

    // The queue's drag, for the bill groups
    public static bool CanDrag => dragging != null && draggedIndex != null && cardHeights != null;
    public static bool IsDragging() => dragging();
    public static int DraggedIndex() => draggedIndex();
    // Top and height of each card as last drawn
    public static List<(float, float)> CardHeights() => cardHeights();

    public static bool Ready => background != null && Minus != null && Plus != null && PlusMinusSound != null;

    // The Expansion puts a hide button at the right end of each recipe row
    public static bool ExpansionActive => SideBySide != null;

    public static void Background(
        Rect rect,
        Color color,
        TabBillsDrawer.BillStatus status
    ) => ((Action<Rect, Color, TabBillsDrawer.BillStatus>)background)(rect, color, status);

    public static void RecipeClick(
        Rect rect,
        RecipeHolder holder
    ) => ((Action<Rect, RecipeHolder>)recipeClick)?.Invoke(rect, holder);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Delegate MakeBackground() => Delegate<Action<Rect, Color, TabBillsDrawer.BillStatus>>("DrawStatusedBillBackground");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Delegate MakeRecipeClick() => Delegate<Action<Rect, RecipeHolder>>("HandleRecipeClick");

    private static T Delegate<T>(
        string method
    ) where T : Delegate
    {
        var info = Tab == null ? null : AccessTools.Method(Tab, method);
        try
        {
            return info == null ? null : (T)System.Delegate.CreateDelegate(typeof(T), info);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static Texture2D Texture(
        string field,
        Texture2D fallback
    ) => (Assets == null ? null : AccessTools.Field(Assets, field)?.GetValue(null) as Texture2D) ?? fallback;

    private static AccessTools.FieldRef<T> Static<T>(
        string field
    )
    {
        var info = Tab == null ? null : AccessTools.Field(Tab, field);
        return info?.FieldType == typeof(T) ? AccessTools.StaticFieldRefAccess<T>(info) : null;
    }

    public static void SetTree(
        CategoryTreeNode root
    ) => treeRoot?.SetValue(null, root);

    public static bool HasTree => treeRoot != null;

    // The category view keeps its tree until told otherwise. RefreshTree would also make the Expansion forget its order.
    public static void ForgetTree() => treeRoot?.SetValue(null, null);

    // The Expansion draws the queue in a column of its own
    public static bool SideBySideOn => sideBySideOn?.Invoke(null, null) is true;

    public static void ScrollQueueTo(
        float y
    )
    {
        var field = SideBySideOn ? expansionScroll : ownScroll;
        field?.SetValue(null, new Vector2(0f, Mathf.Max(0f, y - 6f)));
    }
}
