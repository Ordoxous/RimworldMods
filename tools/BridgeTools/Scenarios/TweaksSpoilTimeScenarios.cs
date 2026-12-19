using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// SpoilTimeFilterReload: Perishable Spoil Time Filter's CopyAllowancesFrom postfix no longer throws on the half-cleared world
// that loading a save from inside a game leaves while the new game is constructed. MemoryUtility.ClearAllMapsAndWorld nulls
// the old world's reference fields, its component list among them; this does only that part, by nulling the component list
// for the length of one CopyAllowancesFrom call, so the test map survives. The mod's types are reached by reflection, so
// BridgeTools still loads without it.
public static partial class TweaksScenarios
{
    private const string SpoilTimeId = "SimplePhysics.PerishableSpoilTimeFilter";

    private const string SpoilTimeKey = "SpoilTimeFilterReload";

    // With it on, copying a filter on a half-cleared world doesn't throw, and on a whole world the spoil-time range is still
    // copied; with it off, the copy throws, as it did before the fix
    private static Task SpoilTimeFilterReloadScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(SpoilTimeKey, on ? "true" : "false", () =>
        {
            var postfix = AccessTools.Method("PerishableSpoilTimeFilter.HarmonyPatches:CopyAllowancesFrom_Postfix");
            var patched = postfix != null && Harmony.GetPatchInfo(postfix)?.Prefixes.Any(patch => patch.owner == ModId) == true;
            context.Check($"Tweaks patched the mod's CopyAllowancesFrom postfix ({postfix != null}, {patched})", patched);

            var componentType = AccessTools.TypeByName("PerishableSpoilTimeFilter.MyWorldComponent");
            var component = componentType == null ? null : Find.World.GetComponent(componentType);
            var spoilTimes = component == null ? null : AccessTools.Field(componentType, "filterSpoilTimes")?.GetValue(component) as IDictionary;
            var wrappedType = AccessTools.TypeByName("PerishableSpoilTimeFilter.WrappedIntRange");
            var valueField = wrappedType == null ? null : AccessTools.Field(wrappedType, "value");
            if (spoilTimes == null || valueField == null)
            {
                context.Fail($"the spoil-time component ({component != null}), its table ({spoilTimes != null}) or WrappedIntRange.value ({valueField != null}) is missing");
                return Task.CompletedTask;
            }

            var source = new ThingFilter();
            source.SetAllowAll(null);
            var copy = new ThingFilter();
            var range = new IntRange(3, 12);
            var wrapped = Activator.CreateInstance(wrappedType, range.min, range.max);
            spoilTimes[source] = wrapped;

            try
            {
                // A whole world: the range is copied, with the setting on or off
                copy.CopyAllowancesFrom(source);
                var copied = spoilTimes.Contains(copy) ? (IntRange)valueField.GetValue(spoilTimes[copy]) : default;
                context.Check($"on a whole world, the spoil-time range is copied ({copied})", copied == range);

                // The world as a reload leaves it while the new game is constructed
                var world = Find.World;
                var components = world.components;
                Exception thrown = null;
                world.components = null;
                try
                {
                    new ThingFilter().CopyAllowancesFrom(source);
                }
                catch (Exception e)
                {
                    thrown = e;
                }
                finally
                {
                    world.components = components;
                }

                context.Check(on
                        ? $"on a half-cleared world, copying a filter doesn't throw ({thrown?.GetType().Name ?? "nothing"})"
                        : $"on a half-cleared world, copying a filter throws with the setting off ({thrown?.GetType().Name ?? "nothing"})",
                    (thrown == null) == on);
                context.Check("the world's components are back", Find.World.components != null && Find.World.GetComponent(componentType) == component);
            }
            finally
            {
                spoilTimes.Remove(source);
                spoilTimes.Remove(copy);
            }

            return Task.CompletedTask;
        });
}
