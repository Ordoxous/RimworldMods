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
    private static readonly Texture2D ReachIcon = ContentFinder<Texture2D>.Get("UI/Overlays/Rope");

    private bool grazing = true;
    private RecallReason autoRecalled;
    private int lastHazardTick = -1;
    private FloatRange recallSafeRange;
    private float grazedOutEatenPerDay;
    private int capacity = -1;
    private float reach = -1f;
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

    /// <summary>Whether the post recalled itself for a danger it grazes again after: a threat, the temperature or the weather.</summary>
    public bool RecalledForHazard => autoRecalled is RecallReason.Threat or RecallReason.Temperature or RecallReason.Weather;

    /// <summary>The last tick a danger was at or near the post; it grazes again a while after.</summary>
    public int LastHazardTick
    {
        get => lastHazardTick;
        set => lastHazardTick = value;
    }

    /// <summary>The temperatures the herd could stand when the post recalled for a danger. Empty if it had no herd.</summary>
    public FloatRange RecallSafeRange
    {
        get => recallSafeRange;
        set => recallSafeRange = value;
    }

    /// <summary>
    /// Whether the temperature isn't yet well inside what the herd could stand, whatever danger the post recalled for.
    /// </summary>
    public bool TooColdOrHotToResume =>
        AnimalGrazingMod.Settings.recallInBadTemperature
        && (autoRecalled == RecallReason.Temperature || recallSafeRange.max > recallSafeRange.min)
        && GrazingHazards.Outside(recallSafeRange, GrazingHazards.TemperatureAt(parent), GrazingHazards.TemperatureResumeMargin);

    /// <summary>What the herd ate per day when the post recalled as grazed out, to know when the grass has grown back for it.</summary>
    public float GrazedOutEatenPerDay
    {
        get => grazedOutEatenPerDay;
        set => grazedOutEatenPerDay = value;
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

    /// <summary>How far a tied animal may go from the post to eat, wander or flee. New posts take the default from the settings.</summary>
    public float Reach
    {
        get => reach < 0f ? AnimalGrazingMod.Settings.defaultReach : reach;
        set
        {
            reach = Mathf.Clamp(Mathf.Round(value), RopeReach.Min, RopeReach.Max);
            if (parent.Spawned)
                RefreshReport();
        }
    }

    public ThingFilter AnimalFilter => animalFilter;

    /// <summary>The animals tied to this post, in the order they were tied.</summary>
    public List<Pawn> TiedAnimals => ropedPawns;

    /// <summary>
    /// Takes animals no longer tied here off the list. When a tied animal can't reach its post, behind a closed door say, the
    /// game drops the rope but leaves the animal listed: it would count as grazing, so no handler would fetch it.
    /// </summary>
    public void ForgetUntied()
    {
        for (var i = ropedPawns.Count - 1; i >= 0; i--)
        {
            var animal = ropedPawns[i];
            if (animal?.roping == null || animal.roping.RopedToHitchingSpot != parent)
                ropedPawns.RemoveAt(i);
            else if (!animal.roping.IsRopedToSpot)
                animal.roping.TryUnropeFromHitchingSpot();
        }
    }

    public bool Accepts(Pawn animal) => animalFilter.Allows(animal) && AnimalPenUtility.GetFixedAnimalFilter().Allows(animal);

    /// <summary>Whether the post takes and keeps this animal: it passes the filter and isn't recalled for being sick or wounded.</summary>
    public bool Takes(Pawn animal) => Accepts(animal) && !GrazingHazards.RecalledSick(animal);

    /// <summary>
    /// Whether the post keeps this tied animal: it's grazing, the animal passes the filter and isn't sick or wounded, and the
    /// animal is among the first <see cref="Capacity" /> held. Animals the post doesn't keep are left
    /// to the game's own roping, which leads them back to a pen.
    /// </summary>
    public bool Keeps(Pawn animal)
    {
        if (!grazing || !Takes(animal))
            return false;
        var held = 0;
        foreach (var tied in ropedPawns)
        {
            if (tied == animal)
                return held < Capacity;
            if (Takes(tied))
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
            if (tied != except && Takes(tied))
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
        if (reach < 0f)
            reach = AnimalGrazingMod.Settings.defaultReach;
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

        // One button for all the selected posts, whatever their values (groupKeyIgnoreContent), setting every one of them.
        // Without that, posts with different values showed one button each, and a click set only that one post.
        yield return new Command_Action
        {
            defaultLabel = "Ordo_AnimalGrazing_Capacity".Translate(Capacity),
            defaultDesc = "Ordo_AnimalGrazing_CapacityDesc".Translate(),
            icon = parent.def.uiIcon,
            groupKeyIgnoreContent = CapacityGroupKey,
            alsoClickIfOtherInGroupClicked = false,
            action = () => Find.WindowStack.Add(new Dialog_Slider(
                count => "Ordo_AnimalGrazing_CapacitySlider".Translate(count),
                1,
                MaxCapacity,
                value => SetOnSelected(post => post.Capacity = value),
                Capacity
            ))
        };

        yield return new Command_Action
        {
            defaultLabel = "Ordo_AnimalGrazing_Reach".Translate(Reach.ToString("0")),
            defaultDesc = "Ordo_AnimalGrazing_ReachDesc".Translate(),
            icon = ReachIcon,
            groupKeyIgnoreContent = ReachGroupKey,
            alsoClickIfOtherInGroupClicked = false,
            action = () => Find.WindowStack.Add(new Dialog_Slider(
                cells => "Ordo_AnimalGrazing_ReachSlider".Translate(cells),
                (int)RopeReach.Min,
                (int)RopeReach.Max,
                value => SetOnSelected(post => post.Reach = value),
                (int)Reach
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

    private const int CapacityGroupKey = 0x6A2A01;
    private const int ReachGroupKey = 0x6A2A02;

    /// <summary>Applies a change to every selected grazing post, or to this one if it isn't selected.</summary>
    private void SetOnSelected(System.Action<CompGrazingPost> change)
    {
        var any = false;
        foreach (var selected in Find.Selector.SelectedObjectsListForReading)
        {
            if (selected is ThingWithComps thing && thing.GetComp<CompGrazingPost>() is { } post)
            {
                change(post);
                any = true;
            }
        }
        if (!any)
            change(this);
    }

    public override void PostDrawExtraSelectionOverlays()
    {
        base.PostDrawExtraSelectionOverlays();
        GenDraw.DrawRadiusRing(parent.Position, Reach);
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
            var sick = 0;
            foreach (var tied in ropedPawns)
                if (Accepts(tied) && GrazingHazards.RecalledSick(tied))
                    sick++;
            if (sick > 0)
                lines.Add("Ordo_AnimalGrazing_InspectSick".Translate(sick));
        }
        else
        {
            lines.Add(autoRecalled switch
            {
                RecallReason.Threat => "Ordo_AnimalGrazing_InspectRecalledThreat".Translate(),
                RecallReason.Temperature => "Ordo_AnimalGrazing_InspectRecalledTemperature".Translate(TemperatureLabel()),
                RecallReason.Weather => "Ordo_AnimalGrazing_InspectRecalledWeather".Translate(GrazingHazards.HarmfulConditionAt(parent)?.label ?? "Ordo_AnimalGrazing_HarmfulWeather".Translate().Resolve()),
                RecallReason.GrazedOut when AnimalGrazingMod.Settings.resumeAfterRegrowth => "Ordo_AnimalGrazing_InspectRecalledGrazedOutResumes".Translate(),
                RecallReason.Launch => "Ordo_AnimalGrazing_InspectRecalledLaunch".Translate(),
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

    // "too cold" or "too hot", from which side of the range the temperature is on
    private string TemperatureLabel() =>
        (GrazingHazards.TemperatureAt(parent) < recallSafeRange.Average ? "Ordo_AnimalGrazing_TooCold" : "Ordo_AnimalGrazing_TooHot").Translate();

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref grazing, "grazing", true);
        Scribe_Values.Look(ref autoRecalled, "autoRecalled");
        Scribe_Values.Look(ref lastHazardTick, "lastHazardTick", -1);
        Scribe_Values.Look(ref recallSafeRange, "recallSafeRange");
        Scribe_Values.Look(ref grazedOutEatenPerDay, "grazedOutEatenPerDay");
        Scribe_Values.Look(ref capacity, "capacity", -1);
        Scribe_Values.Look(ref reach, "reach", -1f);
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
    GrazedOut,
    Launch,
    Temperature,
    Weather
}
