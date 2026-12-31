using System.Runtime.CompilerServices;
using Defaults;
using Defaults.Defs;
using Verse;

namespace Ordo;

// 1trickPwnyta's Defaults (optional), which keeps the settings new games, buildings and colonists start with. A mod that lists
// defaults.1trickPwnyta in its About.xml gets this compiled in (Directory.Build.targets, ModUsesDefaults), and the reference.
// Its types may only be named in NoInlining methods that run while it's active, and never in a lambda or a static field: C#
// keeps such a lambda in a static field, which dev mode reads.
internal static class ModDefaults
{
    // The categories of its settings, each of which the player can switch off
    public const string Storage = "Storage";
    public const string Policies = "Policies";
    public const string WorkPriorities = "WorkPriorities";
    public const string Schedule = "Schedule";
    public const string Medicine = "Medicine";
    public const string Misc = "Misc";

    private static bool? active;

    public static bool Active => active ??= ModsConfig.IsActive("defaults.1trickPwnyta");

    public static bool On(
        string category
    ) => Active && Enabled(category);

    // The player can hide all of its "set as default" buttons, and all of its "reset to default" ones. Ours follow.
    public static bool CanSet(
        string category
    ) => On(category) && !SetHidden();

    public static bool CanLoad(
        string category
    ) => On(category) && !LoadHidden();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Enabled(
        string category
    ) => DefDatabase<DefaultSettingsCategoryDef>.GetNamedSilentFail(category) is { Enabled: true };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool SetHidden() => Settings.GetValue<bool>(Settings.HIDE_SETASDEFAULT);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool LoadHidden() => Settings.GetValue<bool>(Settings.HIDE_LOADDEFAULT);

    // Writes its whole settings file, about 2 MB in a large mod list
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Save() => DefaultsMod.SaveSettings();
}
