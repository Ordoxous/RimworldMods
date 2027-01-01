using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// SpeakUp schedules a reply whenever the text of a social log entry that can have one is made, which is also when the
/// Social tab first shows it. Its "same region restriction" then looks for both pawns' rooms on the speaker's map, and throws
/// for pawns without one, such as a caravan's: the tab's log is cut off, and since the text is never kept, that repeats every
/// frame. Replies are only for pawns who are on a map, so none is scheduled for the others.
/// </summary>
[StaticConstructorOnStartup]
public static class SpeakUpOffMap
{
    public static readonly bool Active = ModsConfig.IsActive("JPT.speakup");

    private static readonly AccessTools.FieldRef<Pawn> Initiator;
    private static readonly AccessTools.FieldRef<Pawn> Recipient;

    static SpeakUpOffMap()
    {
        if (!Active)
            return;

        const string lost = "a caravan's Social tab throws errors with SpeakUp";
        var initiator = AccessTools.Field("SpeakUp.DialogManager:Initiator");
        var recipient = AccessTools.Field("SpeakUp.DialogManager:Recipient");
        if (initiator == null || recipient == null)
        {
            Log.Warning($"[Tweaks] SpeakUp's DialogManager has changed, so {lost}.");
            return;
        }

        Initiator = AccessTools.StaticFieldRefAccess<Pawn>(initiator);
        Recipient = AccessTools.StaticFieldRefAccess<Pawn>(recipient);
        new Harmony(typeof(SpeakUpOffMap).Namespace).TryPatch(AccessTools.Method("SpeakUp.DialogManager:Ensue"), "SpeakUp.DialogManager.Ensue", lost,
            prefix: new HarmonyMethod(typeof(SpeakUpOffMap), nameof(Prefix_Ensue)));
    }

    public static bool Prefix_Ensue() =>
        (Initiator()?.Map != null && Recipient()?.Map != null) || !TweaksSettings.SpeakUpOffMap;
}
