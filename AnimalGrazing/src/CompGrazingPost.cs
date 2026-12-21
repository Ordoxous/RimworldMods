using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

public class CompProperties_GrazingPost : CompProperties
{
    public int defaultCapacity = 6;

    public CompProperties_GrazingPost()
    {
        compClass = typeof(CompGrazingPost);
    }
}

/// <summary>
/// A grazing post: whether it's grazing or recalled, how many animals it takes and which. A
/// <see cref="CompHitchingSpot" />, so the game's own rope code keeps its list of tied animals,
/// draws the hitch pin and unties them when the post goes.
/// </summary>
[StaticConstructorOnStartup]
public class CompGrazingPost : CompHitchingSpot
{
    public const int MaxCapacity = 30;

    private static readonly Texture2D GrazeIcon = ContentFinder<Texture2D>.Get("UI/Icons/CanGraze");

    private bool grazing = true;
    private RecallReason autoRecalled;
    private int capacity = -1;
    private ThingFilter animalFilter = new();
    private bool filterInitialized;

    private GrazingReport report;
    private int reportTick = int.MinValue;

    public CompProperties_GrazingPost Props => (CompProperties_GrazingPost)props;

    /// <summary>Whether the post is grazing. Setting it, as the player does, forgets any automatic recall.</summary>
    public bool Grazing
    {
        get => grazing;
        set
        {
            grazing = value;
            autoRecalled = RecallReason.None;
        }
    }

    /// <summary>Why the post recalled its animals by itself, or None if it didn't.</summary>
    public RecallReason AutoRecalled => autoRecalled;

    public void AutoRecall(RecallReason reason)
    {
        grazing = false;
        autoRecalled = reason;
    }

    public void ResumeGrazing()
    {
        grazing = true;
        autoRecalled = RecallReason.None;
    }

    /// <summary>The food report, worked out again at most once per <see cref="GrazingMapComponent.CheckInterval" />.</summary>
    public GrazingReport Report =>
        report != null && Find.TickManager.TicksGame - reportTick < GrazingMapComponent.CheckInterval ? report : RefreshReport();

    public GrazingReport RefreshReport()
    {
        report = GrazingReport.For(this);
        reportTick = Find.TickManager.TicksGame;
        return report;
    }

    public int Capacity
    {
        get => capacity < 0 ? Props.defaultCapacity : capacity;
        set => capacity = Mathf.Clamp(value, 1, MaxCapacity);
    }

    public ThingFilter AnimalFilter => animalFilter;

    /// <summary>The animals tied to this post, in the order they were tied.</summary>
    public List<Pawn> TiedAnimals => ropedPawns;

    public bool Accepts(Pawn animal) => animalFilter.Allows(animal) && AnimalPenUtility.GetFixedAnimalFilter().Allows(animal);

    /// <summary>
    /// Whether the post keeps this tied animal: it's grazing, the animal passes the filter, and the
    /// animal is among the first <see cref="Capacity" /> held. Animals the post doesn't keep are left
    /// to the game's own roping, which leads them back to a pen.
    /// </summary>
    public bool Keeps(Pawn animal)
    {
        if (!grazing || !Accepts(animal))
            return false;
        var held = 0;
        foreach (var tied in ropedPawns)
        {
            if (tied == animal)
                return held < Capacity;
            if (Accepts(tied))
                held++;
        }
        return false;
    }

    /// <summary>The tied animals the post keeps, other than <paramref name="except" />.</summary>
    public int KeptCount(Pawn except = null)
    {
        if (!grazing)
            return 0;
        var held = 0;
        foreach (var tied in ropedPawns)
            if (tied != except && Accepts(tied))
                held++;
        return Mathf.Min(held, Capacity);
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (!filterInitialized)
        {
            animalFilter.CopyAllowancesFrom(AnimalPenUtility.GetFixedAnimalFilter());
            filterInitialized = true;
        }
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        // Not the hitching spot's own gizmos: a grazing post doesn't form caravans
        if (parent.Faction != Faction.OfPlayer)
            yield break;

        yield return new Command_Toggle
        {
            defaultLabel = "Ordo_AnimalGrazing_Graze".Translate(),
            defaultDesc = "Ordo_AnimalGrazing_GrazeDesc".Translate(),
            icon = GrazeIcon,
            isActive = () => grazing,
            toggleAction = () => Grazing = !grazing
        };

        yield return new Command_Action
        {
            defaultLabel = "Ordo_AnimalGrazing_Capacity".Translate(Capacity),
            defaultDesc = "Ordo_AnimalGrazing_CapacityDesc".Translate(),
            icon = parent.def.uiIcon,
            action = () => Find.WindowStack.Add(new Dialog_Slider(
                count => "Ordo_AnimalGrazing_CapacitySlider".Translate(count),
                1,
                MaxCapacity,
                value => Capacity = value,
                Capacity
            ))
        };

        yield return new Command_Action
        {
            defaultLabel = "Ordo_AnimalGrazing_RecallAll".Translate(),
            defaultDesc = "Ordo_AnimalGrazing_RecallAllDesc".Translate(),
            icon = DefDatabase<ThingDef>.GetNamedSilentFail("PenMarker")?.uiIcon ?? BaseContent.BadTex,
            action = () =>
            {
                GrazingUtility.RecallAll(parent.Map);
                Messages.Message("Ordo_AnimalGrazing_RecalledAll".Translate(), MessageTypeDefOf.SilentInput, historical: false);
            }
        };
    }

    public override void PostDrawExtraSelectionOverlays()
    {
        base.PostDrawExtraSelectionOverlays();
        GenDraw.DrawRadiusRing(parent.Position, GrazingReport.Reach);
    }

    public override string CompInspectStringExtra()
    {
        if (!parent.Spawned)
            return null;
        var lines = new List<string>();
        if (grazing)
        {
            var line = "Ordo_AnimalGrazing_InspectGrazing".Translate(KeptCount(), Capacity).Resolve();
            var leading = GrazingUtility.CountBeingLedTo(parent, null);
            if (leading > 0)
                line += " (" + "Ordo_AnimalGrazing_InspectLeading".Translate(leading) + ")";
            lines.Add(line);
        }
        else
        {
            lines.Add(autoRecalled switch
            {
                RecallReason.Threat => "Ordo_AnimalGrazing_InspectRecalledThreat".Translate(),
                RecallReason.GrazedOut => "Ordo_AnimalGrazing_InspectRecalledGrazedOut".Translate(),
                _ => "Ordo_AnimalGrazing_InspectRecalled".Translate()
            });
        }

        var food = Report;
        if (!food.HasFood)
        {
            lines.Add("Ordo_AnimalGrazing_InspectNoFood".Translate().Colorize(ColorLibrary.RedReadable));
            return string.Join("\n", lines);
        }
        lines.Add("Ordo_AnimalGrazing_InspectFood".Translate(
            PenFoodCalculator.NutritionToString(food.StandingNutrition, false),
            PenFoodCalculator.NutritionPerDayToString(food.RegrowthPerDay, false)
        ));
        if (food.Herd > 0)
        {
            var eaten = PenFoodCalculator.NutritionPerDayToString(food.EatenPerDay, false);
            lines.Add(food.Sustainable
                ? "Ordo_AnimalGrazing_InspectSustainable".Translate(food.Herd, eaten)
                : "Ordo_AnimalGrazing_InspectLasts".Translate(food.Herd, eaten, food.Days.ToString("0.#")));
        }
        return string.Join("\n", lines);
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref grazing, "grazing", true);
        Scribe_Values.Look(ref autoRecalled, "autoRecalled");
        Scribe_Values.Look(ref capacity, "capacity", -1);
        Scribe_Deep.Look(ref animalFilter, "animalFilter");
        Scribe_Values.Look(ref filterInitialized, "filterInitialized");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && animalFilter == null)
        {
            animalFilter = new ThingFilter();
            filterInitialized = false;
        }
    }
}

public enum RecallReason
{
    None,
    Threat,
    GrazedOut
}
