using System;
using HarmonyLib;
using Verse;

namespace Ordo;

// No Job Authors (optional) lets anyone the bill allows finish an item. It makes UnfinishedThing.Creator null and the
// creator's name "Everyone", so neither says who can finish it. Its members are internal, so they're looked up by name.
// A mod that lists doug.nojobauthors in its About.xml gets this compiled in (Directory.Build.targets, ModUsesNoJobAuthors).
internal static class SharedAuthors
{
    private static readonly Func<RecipeDef, bool> shared = Lookup();

    private static Func<RecipeDef, bool> Lookup()
    {
        if (!ModsConfig.IsActive("doug.nojobauthors"))
            return null;
        var method = AccessTools.Method("NoJobAuthors.NJA_Features:ShouldUseSharedAuthoring", [typeof(RecipeDef)]);
        if (method != null && method.IsStatic && method.ReturnType == typeof(bool))
            return method.CreateDelegate<Func<RecipeDef, bool>>();
        Log.Warning($"[{typeof(SharedAuthors).Assembly.GetName().Name}] No Job Authors has changed: unfinished items are treated as if only whoever started them can finish them.");
        return null;
    }

    // Its settings can leave out recipes for items with quality
    public static bool For(
        RecipeDef recipe
    ) => shared != null && shared(recipe);

    // By default nobody takes up an item no bill holds; with either of these settings anyone does
    public static bool TakeUpUnbound
    {
        get
        {
            var settings = AccessTools.Field("NoJobAuthors.Mod_NoJobAuthors:Settings")?.GetValue(null);
            return settings != null && (IsOn(settings, "forceFinishUnfinishedFirst") || IsOn(settings, "enableAchtungCompat"));
        }
    }

    private static bool IsOn(
        object settings,
        string name
    ) => AccessTools.Field(settings.GetType(), name)?.GetValue(settings) is true;
}
