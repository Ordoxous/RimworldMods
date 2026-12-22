using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Tweaks' settings live in XML Extensions' menu, so this class adds no settings window. It exists for patches that must be
/// in place before defs are generated, which a <see cref="StaticConstructorOnStartup"/> class is too late for.
/// </summary>
public class TweaksMod : Mod
{
    public TweaksMod(ModContentPack content) : base(content)
    {
        SurgeryOperationsSplit.PatchEarly(new Harmony(typeof(TweaksMod).Namespace));
    }
}
