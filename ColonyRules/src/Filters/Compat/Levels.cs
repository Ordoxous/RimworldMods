using System.Runtime.CompilerServices;
using MultiFloors;
using Verse;

namespace Ordo.AllowedThings.Compat;

/// <summary>What MultiFloors calls a level: its stockpiles have the same names as those of the others.</summary>
public static class Levels
{
    // Null without other levels
    public static string NameOf(
        Map map
    ) => MultiFloorsStack.Active ? NameOfInt(map) : null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string NameOfInt(
        Map map
    )
    {
        if (!map.TryGetLevelControllerOnCurrentTile(out var controller) || controller.SortedLevels.Count < 2)
            return null;
        foreach (var (level, levelMap) in controller.SortedLevels)
        {
            if (levelMap == map)
                return LevelUtility.CurrentLevelString(level);
        }

        return null;
    }
}
