using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Tweaks' settings live in XML Extensions' menu, so this class adds no settings window. It exists for patches that must be
/// in place before defs are generated, which a <see cref="StaticConstructorOnStartup"/> class is too late for.
/// </summary>
public class TweaksMod : Mod
{
    /// <summary>State kept for the player in Tweaks' own settings file, such as the trade dialogs' sort (<see cref="TradeSortMemory"/>).</summary>
    public static TweaksModSettings Settings { get; private set; }

    public TweaksMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<TweaksModSettings>();
        SurgeryOperationsSplit.PatchEarly(new Harmony(typeof(TweaksMod).Namespace));
    }
}
