using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.AnimalGrazing;

/// <summary>
/// Recalls a map's grazing posts by themselves, and sends them back out:
/// <list type="bullet">
/// <item>Dangers: a threat near the post (or anywhere, as set), a temperature its herd can't stand, or harmful weather. The post
/// grazes again once the danger has been gone for <see cref="ResumeDelayTicks" />.</item>
/// <item>Grazed out: the food in reach is about to run out. With the setting on, it grazes again once the grass has grown
/// back enough for the herd it had.</item>
/// </list>
/// </summary>
public class GrazingMapComponent : MapComponent
{
    public const int CheckInterval = 250;

    /// <summary>How long a danger must have been gone before a post recalled for it grazes again: an hour.</summary>
    public const int ResumeDelayTicks = GenDate.TicksPerHour;

    /// <summary>
    /// A threat this much further than the threat distance still keeps a recalled post recalled, so one pacing at the edge
    /// doesn't switch it back and forth.
    /// </summary>
    public const int ThreatMargin = 10;

    private static readonly List<CompGrazingPost> TmpPosts = new();
    private static readonly List<IntVec3> TmpThreats = new();

    public GrazingMapComponent(Map map)
        : base(map)
    {
    }

    public override void MapComponentTick()
    {
        if ((Find.TickManager.TicksGame + map.uniqueID) % CheckInterval == 0)
            Check();
    }

    /// <summary>Runs the checks now; the scenarios call this rather than wait for the interval.</summary>
    public void Check()
    {
        TmpPosts.Clear();
        foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost))
            if (building.GetComp<CompGrazingPost>() is { } post)
                TmpPosts.Add(post);
        if (TmpPosts.Count == 0)
            return;
        foreach (var post in TmpPosts)
            post.ForgetUntied();

        var settings = AnimalGrazingMod.Settings;
        var now = Find.TickManager.TicksGame;
        CollectThreats(settings.threatRecall);
        var recalled = new Dictionary<RecallReason, List<Thing>>();
        var resumed = new List<Thing>();
        foreach (var post in TmpPosts)
        {
            var hazard = HazardAt(post, settings, settings.threatRadius, GrazingHazards.TemperatureMargin);
            if (hazard != RecallReason.None)
            {
                if (post.Grazing || post.RecalledForHazard)
                {
                    if (post.Grazing)
                    {
                        Add(recalled, hazard, post.parent);
                        // Kept while the herd is away, so it isn't sent back into a temperature it can't stand
                        post.RecallSafeRange = GrazingHazards.HerdSafeRange(post) ?? default;
                    }
                    post.AutoRecall(hazard);
                    post.LastHazardTick = now;
                }
                continue;
            }

            if (post.RecalledForHazard)
            {
                // Still near: a threat just beyond the distance, or a temperature not yet well inside the range
                if (HazardNear(post, settings))
                    post.LastHazardTick = now;
                else if (post.TooColdOrHotToResume)
                {
                    // Also after another danger that came later or hid it: the temperature is now what keeps the post recalled
                    post.AutoRecall(RecallReason.Temperature);
                    post.LastHazardTick = now;
                }
                else if (settings.resumeAfterThreat && now - post.LastHazardTick >= ResumeDelayTicks)
                {
                    post.ResumeGrazing();
                    resumed.Add(post.parent);
                }
                continue;
            }

            if (post.AutoRecalled == RecallReason.GrazedOut)
            {
                if (settings.resumeAfterRegrowth && GrownBack(post, settings))
                {
                    post.ResumeGrazing();
                    Messages.Message("Ordo_AnimalGrazing_ResumedRegrown".Translate(), post.parent, MessageTypeDefOf.PositiveEvent);
                }
                continue;
            }

            if (settings.recallWhenGrazedOut && post.Grazing)
            {
                var report = post.RefreshReport();
                if (report.Herd > 0 && !report.Sustainable && report.Days < settings.grazedOutDays)
                {
                    post.GrazedOutEatenPerDay = report.EatenPerDay;
                    post.AutoRecall(RecallReason.GrazedOut);
                    Messages.Message("Ordo_AnimalGrazing_RecalledGrazedOut".Translate(), post.parent, MessageTypeDefOf.CautionInput);
                }
            }
        }

        foreach (var (reason, posts) in recalled)
            Messages.Message(("Ordo_AnimalGrazing_Recalled" + reason).Translate(), new LookTargets(posts), MessageTypeDefOf.ThreatSmall);
        if (resumed.Count > 0)
            Messages.Message("Ordo_AnimalGrazing_ResumedAfterDanger".Translate(), new LookTargets(resumed), MessageTypeDefOf.PositiveEvent);
        TmpPosts.Clear();
        TmpThreats.Clear();
    }

    private static void Add(
        Dictionary<RecallReason, List<Thing>> byReason,
        RecallReason reason,
        Thing post
    )
    {
        if (!byReason.TryGetValue(reason, out var list))
            byReason[reason] = list = new List<Thing>();
        list.Add(post);
    }

    /// <summary>The danger at a post now, if any: a threat, harmful weather, or a temperature its herd can't stand.</summary>
    private static RecallReason HazardAt(
        CompGrazingPost post,
        AnimalGrazingSettings settings,
        int threatRadius,
        float temperatureMargin
    )
    {
        if (Threatened(post, settings, threatRadius))
            return RecallReason.Threat;
        if (settings.recallInBadWeather && GrazingHazards.HarmfulConditionAt(post.parent) != null)
            return RecallReason.Weather;
        if (settings.recallInBadTemperature && post.Grazing && GrazingHazards.HerdSafeRange(post) is { } range
            && GrazingHazards.Outside(range, GrazingHazards.TemperatureAt(post.parent), temperatureMargin))
            return RecallReason.Temperature;
        return RecallReason.None;
    }

    // A recalled post's threat or weather hasn't gone far enough to graze again
    private static bool HazardNear(
        CompGrazingPost post,
        AnimalGrazingSettings settings
    )
    {
        if (Threatened(post, settings, settings.threatRadius + ThreatMargin))
            return true;
        return settings.recallInBadWeather && GrazingHazards.HarmfulConditionAt(post.parent) != null;
    }

    // The grass has grown back enough to feed the herd the post had for twice the grazed-out threshold, and at least a day
    private static bool GrownBack(
        CompGrazingPost post,
        AnimalGrazingSettings settings
    )
    {
        var report = post.RefreshReport();
        var minDays = System.Math.Max(1f, settings.grazedOutDays * 2f);
        return report.CanFeed(post.GrazedOutEatenPerDay, minDays);
    }

    /// <summary>
    /// Where the threats to the player's animals are: what <c>GenHostility.AnyHostileActiveThreatToPlayer</c> counts, and wild
    /// predators hunting one of the player's animals, which aren't hostile to the colony.
    /// </summary>
    private void CollectThreats(ThreatRecall mode)
    {
        TmpThreats.Clear();
        if (mode == ThreatRecall.Off)
            return;
        foreach (IAttackTarget target in map.attackTargetsCache.TargetsHostileToFaction(Faction.OfPlayer))
            if (GenHostility.IsActiveThreatToPlayer(target))
                TmpThreats.Add(target.Thing.Position);
        foreach (var pawn in map.mapPawns.AllPawnsSpawned)
            if (IsHuntingPlayerAnimal(pawn))
                TmpThreats.Add(pawn.Position);
    }

    public static bool IsHuntingPlayerAnimal(Pawn pawn) =>
        pawn.Faction == null && pawn.CurJob is { } job && job.def == JobDefOf.PredatorHunt
        && job.targetA.Thing is Pawn { Faction: { IsPlayer: true } } prey && prey.IsAnimal;

    private static bool Threatened(
        CompGrazingPost post,
        AnimalGrazingSettings settings,
        int radius
    )
    {
        if (TmpThreats.Count == 0)
            return false;
        if (settings.threatRecall == ThreatRecall.AnywhereOnMap)
            return true;
        var radiusSquared = radius * radius;
        var position = post.parent.Position;
        foreach (var threat in TmpThreats)
            if ((threat - position).LengthHorizontalSquared <= radiusSquared)
                return true;
        return false;
    }

    public static GrazingMapComponent For(Map map) => map?.GetComponent<GrazingMapComponent>();
}
