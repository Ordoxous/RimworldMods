using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>
/// Recalls a map's grazing posts by themselves: all of them while there's a threat, back to grazing
/// once it's over, and any post whose food in reach is about to run out.
/// </summary>
public class GrazingMapComponent : MapComponent
{
    public const int CheckInterval = 250;

    private static readonly List<CompGrazingPost> TmpPosts = new();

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

        var settings = AnimalGrazingMod.Settings;
        var threat = settings.recallOnThreat && GenHostility.AnyHostileActiveThreatToPlayer(map);
        var recalled = 0;
        var resumed = 0;
        foreach (var post in TmpPosts)
        {
            if (threat)
            {
                if (post.Grazing)
                {
                    post.AutoRecall(RecallReason.Threat);
                    recalled++;
                }
                continue;
            }

            if (post.AutoRecalled == RecallReason.Threat)
            {
                post.ResumeGrazing();
                resumed++;
                continue;
            }

            if (settings.recallWhenGrazedOut && post.Grazing)
            {
                var report = post.RefreshReport();
                if (report.Herd > 0 && !report.Sustainable && report.Days < settings.grazedOutDays)
                {
                    post.AutoRecall(RecallReason.GrazedOut);
                    Messages.Message("Ordo_AnimalGrazing_RecalledGrazedOut".Translate(), post.parent, MessageTypeDefOf.CautionInput);
                }
            }
        }

        if (recalled > 0)
            Messages.Message("Ordo_AnimalGrazing_RecalledThreat".Translate(), new LookTargets(TmpPosts.ConvertAll(post => (Thing)post.parent)), MessageTypeDefOf.ThreatSmall);
        if (resumed > 0)
            Messages.Message("Ordo_AnimalGrazing_ResumedAfterThreat".Translate(), new LookTargets(TmpPosts.ConvertAll(post => (Thing)post.parent)), MessageTypeDefOf.PositiveEvent);
        TmpPosts.Clear();
    }

    public static GrazingMapComponent For(Map map) => map?.GetComponent<GrazingMapComponent>();
}
