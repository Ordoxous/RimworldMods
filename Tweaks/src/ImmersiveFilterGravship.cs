using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Immersive Filter draws its colour filter every frame as a full-screen quad (<c>OgImmersiveFilter.SubmitFilter</c>:
/// <c>Graphics.DrawMesh</c> on layer 0 with no camera), which samples what's already on screen. With no camera given,
/// every camera draws it, including the GravshipMask camera that <c>GravshipCapturer</c> fits to the ship (and to the
/// landing site) for the gravship cutscene. The quad then covers the whole capture with a filtered copy of the main view,
/// so the cutscene flies a picture of the map instead of the ship, and the landing site's curtain shows the wrong ground.
/// Waylith's capture pass (<c>CameraCaptureFeature</c>) picks draws by layer only, so naming the main camera wouldn't help.
/// This skips the filter's draw while a capture is in progress (<c>GravshipCapturer.IsGravshipRenderInProgress</c>,
/// which is set from the start of a capture until it has rendered), a frame or two in screenshot mode.
/// </summary>
[StaticConstructorOnStartup]
public static class ImmersiveFilterGravship
{
    public static readonly bool Active = ModsConfig.IsActive("Og.Immersive.Filter");

    static ImmersiveFilterGravship()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(ImmersiveFilterGravship).Namespace);
        harmony.TryPatch(
            AccessTools.Method(AccessTools.TypeByName("Og_ImmersiveFilter.OgImmersiveFilter"), "SubmitFilter"),
            "Og_ImmersiveFilter.OgImmersiveFilter.SubmitFilter",
            "gravship cutscenes still show a filtered picture of the map instead of the ship with Immersive Filter",
            prefix: new HarmonyMethod(typeof(ImmersiveFilterGravship), nameof(Prefix_SubmitFilter))
        );
    }

    public static bool Prefix_SubmitFilter() =>
        !(GravshipCapturer.IsGravshipRenderInProgress && TweaksSettings.ImmersiveFilterGravship);
}
