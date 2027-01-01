using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// ReSplice's gene centrifuge and xenogerm duplicator do nothing while they're minified, which Tweaks lets them be (see
/// Patches/MinifiableRespliceBuildings.xml). What's in a minified building ticks, and they look for their power comp only when
/// spawned: one loaded in its box threw on every tick, and one boxed while it was working could go on, without a map.
/// It has no setting, since those already boxed need it whatever is switched off.
/// </summary>
[StaticConstructorOnStartup]
public static class ReSpliceBoxed
{
    static ReSpliceBoxed()
    {
        if (!ModsConfig.IsActive("ReSplice.XOTR.Core"))
            return;

        var harmony = new Harmony(typeof(ReSpliceBoxed).Namespace);
        foreach (var name in new[]
                 {
                     "ReSpliceCore.Building_GeneCentrifuge:Tick",
                     "ReSpliceCore.Building_XenogermDuplicator:Tick",
                     "ReSpliceCore.Building_Processor:TickInterval"
                 })
        {
            harmony.TryPatch(AccessTools.Method(name), name, "ReSplice's minified gene machines throw errors",
                prefix: new HarmonyMethod(typeof(ReSpliceBoxed), nameof(Prefix_Tick)));
        }
    }

    public static bool Prefix_Tick(Building __instance) => __instance.Spawned;
}
