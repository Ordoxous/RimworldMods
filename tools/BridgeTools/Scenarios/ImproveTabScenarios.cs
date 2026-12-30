using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.ImproveTab;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// The survey and Simple Improve's marking are the tab's logic; the window only draws their results, which is checked by eye
// in a windowed profile. Counts are compared within groups of a stuff no test map has buildings of, so what's already on
// the map doesn't matter.
public static class ImproveTabScenarios
{
    // Suites: "setup" for the button def, "survey" for the groups, "mark" for Improve and Cancel
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, "Ordo.ImproveTab")),
        new("setup_main_button", "setup", MainButton),
        new("survey_groups_by_kind_and_material", "survey", GroupsByKindAndMaterial),
        new("survey_art_is_view_only", "survey", ArtIsViewOnly),
        new("survey_only_below", "survey", OnlyBelow),
        new("mark_to_a_target_and_cancel", "mark", MarkToTargetAndCancel),
        new("mark_any_improvement_skips_legendary", "mark", MarkAnySkipsLegendary),
    };

    private static readonly FurnitureFilter All_ = new() { includeArt = true };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static Thing PlaceWithQuality(
        ScenarioContext context,
        string defName,
        string stuff,
        int x,
        QualityCategory quality
    )
    {
        var thing = context.Place(Def(defName), x, 0, Def(stuff));
        thing.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
        return thing;
    }

    private static FurnitureGroup Group(
        ScenarioContext context,
        string defName,
        string stuff,
        FurnitureFilter filter
    ) => FurnitureSurvey.Build(context.Map, filter).FirstOrDefault(g => g.def == Def(defName) && g.stuff == Def(stuff));

    private static bool HasDesignation(
        ScenarioContext context,
        Thing thing
    ) => context.Map.designationManager.AllDesignationsOn(thing).Any(d => d.def.defName == "Designation_Improve");

    private static Task MainButton(
        ScenarioContext context
    )
    {
        var def = DefDatabase<MainButtonDef>.GetNamedSilentFail("Ordo_Improve");
        context.Check("the Ordo_Improve main button loaded", def != null);
        context.Check($"it opens the Improve window: {def?.tabWindowClass}", def?.tabWindowClass == typeof(MainTabWindow_Improve));
        context.Check("the window is made", def?.TabWindow is MainTabWindow_Improve);
        context.Check("Simple Improve is active", ModsConfig.IsActive("Zei33.SimpleImprove"));
        return Task.CompletedTask;
    }

    private static Task GroupsByKindAndMaterial(
        ScenarioContext context
    )
    {
        PlaceWithQuality(context, "DiningChair", "Silver", 0, QualityCategory.Awful);
        PlaceWithQuality(context, "DiningChair", "Silver", 1, QualityCategory.Good);
        PlaceWithQuality(context, "DiningChair", "Gold", 2, QualityCategory.Normal);

        var silver = Group(context, "DiningChair", "Silver", All_);
        var gold = Group(context, "DiningChair", "Gold", All_);
        context.Check($"silver chairs are one group of two: {silver?.Count}", silver?.Count == 2);
        context.Check($"gold chairs are a group of their own: {gold?.Count}", gold?.Count == 1);
        context.Check($"it counts each quality: awful {silver?.CountOf(QualityCategory.Awful)}, good {silver?.CountOf(QualityCategory.Good)}",
            silver?.CountOf(QualityCategory.Awful) == 1 && silver.CountOf(QualityCategory.Good) == 1);
        context.Check($"the lowest is awful: {silver?.Lowest}", silver?.Lowest == QualityCategory.Awful);
        context.Check("chairs can be improved", silver?.canImprove == true && !silver.isArt);
        context.Check($"the label names the material: {silver?.label}", silver?.label.ToLower().Contains("silver") == true);
        context.Check("beauty and value are summed", silver != null && silver.Value > 0f
            && System.Math.Abs(silver.Value - silver.items.Sum(i => i.thing.MarketValue)) < 0.01f);
        return Task.CompletedTask;
    }

    private static Task ArtIsViewOnly(
        ScenarioContext context
    )
    {
        var sculpture = PlaceWithQuality(context, "SculptureSmall", "Silver", 0, QualityCategory.Normal);
        var group = Group(context, "SculptureSmall", "Silver", All_);
        context.Check("a sculpture is listed with Art on", group?.Count == 1);
        context.Check("it's art, and can't be improved", group is { isArt: true, canImprove: false });
        context.Check("it has no blueprint, which is why", sculpture.def.blueprintDef == null);
        context.Check("with Art off it isn't listed", Group(context, "SculptureSmall", "Silver", new FurnitureFilter()) == null);
        context.Check("Mark leaves it alone", SimpleImproveAdapter.Mark(new[] { sculpture }, null) == 0 && !HasDesignation(context, sculpture));
        return Task.CompletedTask;
    }

    private static Task OnlyBelow(
        ScenarioContext context
    )
    {
        PlaceWithQuality(context, "DiningChair", "Silver", 0, QualityCategory.Excellent);
        PlaceWithQuality(context, "DiningChair", "Gold", 1, QualityCategory.Poor);
        var belowGood = new FurnitureFilter { includeArt = true, onlyBelow = QualityCategory.Good };
        context.Check("an excellent-only kind is hidden below good", Group(context, "DiningChair", "Silver", belowGood) == null);
        context.Check("a kind with a poor piece is listed", Group(context, "DiningChair", "Gold", belowGood)?.Count == 1);
        return Task.CompletedTask;
    }

    private static Task MarkToTargetAndCancel(
        ScenarioContext context
    )
    {
        var awful = PlaceWithQuality(context, "DiningChair", "Silver", 0, QualityCategory.Awful);
        var normal = PlaceWithQuality(context, "DiningChair", "Silver", 1, QualityCategory.Normal);
        var excellent = PlaceWithQuality(context, "DiningChair", "Silver", 2, QualityCategory.Excellent);
        var group = Group(context, "DiningChair", "Silver", All_);
        context.Check($"two would rise to good: {group?.Improvable(QualityCategory.Good)}", group?.Improvable(QualityCategory.Good) == 2);

        int marked = SimpleImproveAdapter.Mark(new[] { awful, normal, excellent }, QualityCategory.Good);
        context.Check($"marking to good marks the two below it: {marked}", marked == 2);
        // Simple Improve gave a building its comp when it was first selected; since December 2026 the def declares it
        int comps = ((ThingWithComps)awful).AllComps.Count(c => c.GetType().Name == "SimpleImproveComp");
        context.Check($"a chair never selected has Simple Improve's comp, once: {comps}", comps == 1);
        context.Check("they carry Simple Improve's designation", HasDesignation(context, awful) && HasDesignation(context, normal));
        context.Check("the excellent one is left alone", !HasDesignation(context, excellent) && !SimpleImproveAdapter.IsMarked(excellent));
        context.Check($"their target is good: {SimpleImproveAdapter.Target(awful)}",
            SimpleImproveAdapter.Target(awful) == QualityCategory.Good && SimpleImproveAdapter.Target(normal) == QualityCategory.Good);

        group = Group(context, "DiningChair", "Silver", All_);
        context.Check($"the survey sees two marked: {group?.Marked}", group?.Marked == 2);
        context.Check("and nothing more to mark for good", group?.Improvable(QualityCategory.Good) == 0);

        // A new target replaces the old one
        SimpleImproveAdapter.Mark(new[] { awful }, QualityCategory.Masterwork);
        context.Check($"marking again changes the target: {SimpleImproveAdapter.Target(awful)}",
            SimpleImproveAdapter.Target(awful) == QualityCategory.Masterwork);

        int cancelled = SimpleImproveAdapter.Cancel(new[] { awful, normal, excellent });
        context.Check($"cancel unmarks the two: {cancelled}", cancelled == 2);
        context.Check("and removes the designations", !HasDesignation(context, awful) && !HasDesignation(context, normal));
        context.Check("and the targets", SimpleImproveAdapter.Target(awful) == null);
        return Task.CompletedTask;
    }

    private static Task MarkAnySkipsLegendary(
        ScenarioContext context
    )
    {
        var good = PlaceWithQuality(context, "DiningChair", "Silver", 0, QualityCategory.Good);
        var legendary = PlaceWithQuality(context, "DiningChair", "Silver", 1, QualityCategory.Legendary);
        int marked = SimpleImproveAdapter.Mark(new[] { good, legendary }, null);
        context.Check($"any improvement marks only the good one: {marked}", marked == 1);
        context.Check("it's marked with no target", SimpleImproveAdapter.IsMarked(good) && SimpleImproveAdapter.Target(good) == null);
        context.Check("the legendary one can't rise, so isn't", !SimpleImproveAdapter.IsMarked(legendary));
        SimpleImproveAdapter.Cancel(new[] { good });
        return Task.CompletedTask;
    }
}
