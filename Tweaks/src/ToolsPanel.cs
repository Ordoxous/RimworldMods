using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SimpleSidearms.rimworld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

// A panel for a colonist's tools beside Simple Sidearms' panel of weapons, which no longer shows them. With ToolsSeparateLimits.
public static class ToolsPanel
{
    // Called by reflection: their signatures name Unity's own assembly, which the mod isn't built against
    internal static MethodInfo DrawWeapon, DrawMemory, DrawLabel;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Patch(Harmony harmony)
    {
        var type = typeof(Gizmo_SidearmsList);
        DrawWeapon = AccessTools.Method(type, "DrawIconForWeapon");
        DrawMemory = AccessTools.Method(type, "DrawIconForWeaponMemory");
        DrawLabel = AccessTools.Method(type, "DrawGizmoLabel");
        var ready = DrawWeapon != null && DrawMemory != null && DrawLabel != null;
        harmony.TryPatch(ready ? AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos)) : null, "Pawn.GetGizmos, or how Simple Sidearms' panel draws", "tools show among the weapons in Simple Sidearms' panel",
            postfix: new HarmonyMethod(typeof(ToolsPanel), nameof(Postfix_GetGizmos)) { priority = Priority.Last, after = new[] { "PeteTimesSix.SimpleSidearms" } });
    }

    // Returns the result rather than taking it by ref: Simple Sidearms' postfix does, and Harmony runs those after all the others
    public static IEnumerable<Gizmo> Postfix_GetGizmos(IEnumerable<Gizmo> __result, Pawn __instance) =>
        ToolLimits.AppliesTo(__instance) ? WithToolsPanel(__instance, __result) : __result;

    private static IEnumerable<Gizmo> WithToolsPanel(Pawn pawn, IEnumerable<Gizmo> gizmos)
    {
        foreach (var gizmo in gizmos)
        {
            var tools = TakeTools(pawn, gizmo);
            yield return gizmo;
            if (tools != null)
            {
                yield return tools;
            }
        }
    }

    // Takes the tools out of Simple Sidearms' panel, and returns one for them; null for any other gizmo or with no tools
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Gizmo TakeTools(Pawn pawn, Gizmo gizmo)
    {
        if (gizmo is not Gizmo_SidearmsList weapons)
        {
            return null;
        }

        var tools = weapons.carriedWeapons.Where(weapon => ToolLimits.IsWorkTool(pawn, weapon)).ToList();
        // Remembered, whether carried or missing
        var remembered = new List<ThingDefStuffDefPair>();
        foreach (var kind in weapons.weaponMemories)
        {
            if (ToolLimits.IsWorkTool(pawn, kind.thing, kind.stuff))
            {
                remembered.Add(kind);
            }
        }

        if (tools.Count == 0 && remembered.Count == 0)
        {
            return null;
        }

        // Only the lists it draws from: weaponMemories is the pawn's own memory
        weapons.carriedRangedWeapons.RemoveAll(tools.Contains);
        weapons.carriedMeleeWeapons.RemoveAll(tools.Contains);
        weapons.rangedWeaponMemories.RemoveAll(remembered.Contains);
        weapons.meleeWeaponMemories.RemoveAll(remembered.Contains);
        return new Gizmo_Tools(new Gizmo_SidearmsList(pawn, tools, remembered, CompSidearmMemory.GetMemoryCompForPawn(pawn)));
    }
}

// Draws with a Simple Sidearms panel that holds only the tools, and hands it the clicks, so its buttons do what they always did
public class Gizmo_Tools : Command
{
    private const float PanelHeight = 75f;
    private const float Padding = 2f;
    private const float Step = Gizmo_SidearmsList.IconSize + Gizmo_SidearmsList.IconGap;

    // A Gizmo_SidearmsList, not named in the field so this type loads without Simple Sidearms
    private readonly Command list;
    private readonly int columns;

    public Gizmo_Tools(Command list)
    {
        this.list = list;
        defaultLabel = "Ordo_Tweaks_ToolsPanel".Translate();
        // Two rows, and room for the label
        columns = Mathf.Max(2, Mathf.CeilToInt(Count() / 2f));
    }

    public override float GetWidth(float maxWidth) => Mathf.Max(PanelHeight, Padding * 2f + columns * Step);

    // The tools in the order drawn, for tests
    public List<ThingWithComps> Tools => Carried();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<ThingWithComps> Carried()
    {
        var sidearms = (Gizmo_SidearmsList)list;
        return sidearms.carriedWeapons.OrderByDescending(tool => tool == sidearms.parent.equipment.Primary).ThenByDescending(tool => tool.MarketValue).ToList();
    }

    // Icons: each carried tool, then each kind remembered but not carried
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Count()
    {
        var sidearms = (Gizmo_SidearmsList)list;
        var missing = sidearms.weaponMemories.ToList();
        foreach (var tool in sidearms.carriedWeapons)
        {
            missing.Remove(new ThingDefStuffDefPair(tool.def, tool.Stuff));
        }

        return sidearms.carriedWeapons.Count + missing.Distinct().Count();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
    {
        var sidearms = (Gizmo_SidearmsList)list;
        var pawn = sidearms.parent;
        var memory = CompSidearmMemory.GetMemoryCompForPawn(pawn);
        var rect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), PanelHeight);
        Widgets.DrawWindowBackground(rect);
        var content = rect.ContractedBy(Padding);

        var missing = sidearms.weaponMemories.ToList();
        var drawn = new HashSet<ThingDefStuffDefPair>();
        var index = 0;
        foreach (var tool in Carried())
        {
            // Takes the tool's kind out of missing
            var duplicate = !drawn.Add(new ThingDefStuffDefPair(tool.def, tool.Stuff));
            ToolsPanel.DrawWeapon.Invoke(sidearms, new object[] { pawn, memory, tool, missing, duplicate, content, Offset(index++) });
        }

        while (missing.Count > 0)
        {
            var kind = missing[0];
            var before = missing.Count;
            missing.RemoveAll(kind.Equals);
            ToolsPanel.DrawMemory.Invoke(sidearms, new object[] { pawn, memory, kind, before - missing.Count, drawn.Contains(kind), content, Offset(index++) });
        }

        GUI.color = Color.white;
        ToolsPanel.DrawLabel.Invoke(sidearms, new object[] { defaultLabel, rect });
        return sidearms.interactedWith != Gizmo_SidearmsList.SidearmsListInteraction.None
            ? new GizmoResult(GizmoState.Interacted, Event.current)
            : new GizmoResult(GizmoState.Clear);
    }

    private Vector2 Offset(int index) => new(index % columns * Step, index / columns * Step);

    public override void ProcessInput(Event ev) => list.ProcessInput(ev);
}
