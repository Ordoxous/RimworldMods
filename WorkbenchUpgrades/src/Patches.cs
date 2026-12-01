using HarmonyLib;
using Verse;

namespace Ordo.WorkbenchUpgrades;

[StaticConstructorOnStartup]
public static class Patches
{
    public static readonly Harmony Harmony = new(typeof(Patches).Namespace);

    static Patches()
    {
        // Patches are added here as the effects that need them are built; see README.md, "Implementation notes"
    }
}
