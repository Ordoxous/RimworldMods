using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Marks a building that Tweaks' patches make minifiable: it does nothing in its box (see <see cref="BoxedBuildings"/>).
/// </summary>
public class IdleWhileBoxed : DefModExtension;

/// <summary>
/// The buildings Tweaks makes minifiable do nothing until they're placed again. The game ticks what's in a minified thing, and
/// their mods never expected that: many find their comps only when they're spawned, so one loaded in its box threw on every tick,
/// and a power comp keeps its "on" in the box, so others went on working, burning fuel or looking for a map.
///
/// The box's container has a switch for that, which is set as the box ticks, just before its contents would. It's saved, so
/// those already boxed stay idle with the settings off.
/// </summary>
[StaticConstructorOnStartup]
public static class BoxedBuildings
{
    private static readonly HashSet<ThingDef> Idle = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.HasModExtension<IdleWhileBoxed>()).ToHashSet();

    static BoxedBuildings()
    {
        if (Idle.Count == 0)
            return;

        new Harmony(typeof(BoxedBuildings).Namespace).TryPatch(
            AccessTools.Method(typeof(MinifiedThing), "Tick"),
            "MinifiedThing.Tick",
            "minified buildings from other mods can throw errors or go on working",
            prefix: new HarmonyMethod(typeof(BoxedBuildings), nameof(Prefix_Tick)));
    }

    public static void Prefix_Tick(MinifiedThing __instance)
    {
        var container = __instance.GetDirectlyHeldThings();
        if (!container.dontTickContents && __instance.InnerThing is { } building && Idle.Contains(building.def))
            container.dontTickContents = true;
    }
}
