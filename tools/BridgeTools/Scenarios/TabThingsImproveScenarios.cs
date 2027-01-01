using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.ImproveTab;
using Ordo.NatureTab;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// The survey and Simple Improve's marking are the tab's logic; the window only draws their results, which is checked by eye
// in a windowed profile. Counts are compared within groups of a stuff no test map has buildings of, so what's already on
// the map doesn't matter.
public static class TabThingsImproveScenarios
{
    // Suites: "setup" for the button def, "survey" for the groups, "mark" for Improve and Cancel
    public static readonly List<Scenario> All = new()
    {
        new("improve_page", "improve setup", PageThere, requiresMod: SimpleImproveId),
        new("improve_saved_with_the_game", "improve save", SavedWithTheGame, requiresMod: SimpleImproveId),
        new("improve_survey_groups_by_kind_and_material", "improve survey", GroupsByKindAndMaterial, requiresMod: SimpleImproveId),
        new("improve_survey_art_is_view_only", "improve survey", ArtIsViewOnly, requiresMod: SimpleImproveId),
        new("improve_survey_only_below", "improve survey", OnlyBelow, requiresMod: SimpleImproveId),
        new("improve_mark_to_a_target_and_cancel", "improve mark", MarkToTargetAndCancel, requiresMod: SimpleImproveId),
        new("improve_mark_any_improvement_skips_legendary", "improve mark", MarkAnySkipsLegendary, requiresMod: SimpleImproveId),
    };

    private const string SimpleImproveId = "Zei33.SimpleImprove";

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

    // The page opens, lists the colony's furniture, and a kind opens to its pieces
    private static Task PageThere(
        ScenarioContext context
    )
    {
        PlaceWithQuality(context, "DiningChair", "Silver", 0, QualityCategory.Awful);
        PlaceWithQuality(context, "DiningChair", "Silver", 1, QualityCategory.Good);
        var tabs = Find.MainTabsRoot;
        tabs.EscapeCurrentTab(false);
        var page = ImprovePage.Instance;
        try
        {
            MainTabWindow_Nature.OpenOn(page.LabelKey);
            context.Check($"the window opens on the Improve page: {MainTabWindow_Nature.Page.LabelKey}", MainTabWindow_Nature.Page == page);
            context.Check("there's no separate Improve button", DefDatabase<MainButtonDef>.GetNamedSilentFail("Ordo_Improve") == null);
            page.OpenAll(false);
            var closed = page.Height;
            var chairs = Group(context, "DiningChair", "Silver", All_);
            page.OpenAll(true);
            context.Check("Open all opens the silver chairs", page.IsOpen(chairs));
            context.Check($"and the page has room for the pieces: {closed} to {page.Height}", page.Height >= closed);
            page.SetOpen(chairs, false);
            context.Check("one kind closes by itself", !page.IsOpen(chairs));
        }
        finally
        {
            page.OpenAll(false);
            ((MainTabWindow_Nature)DefDatabase<MainButtonDef>.GetNamed("Ordo_Nature").TabWindow).SwitchTo(0);
            tabs.EscapeCurrentTab(false);
        }
        return Task.CompletedTask;
    }

    // Saves from Improve Tab have the choices in this component, written the same way
    private static Task SavedWithTheGame(
        ScenarioContext context
    )
    {
        var page = ImprovePage.Instance;
        var filterField = AccessTools.Field(typeof(ImprovePage), "filter");
        context.Check("the game has the component", Current.Game.GetComponent<GameComponent_ImproveTab>() != null);
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ordo_improvetab_save_test.xml");
        try
        {
            Load("<includeArt>False</includeArt><onlyBelow>Good</onlyBelow><sortBy>Ordo_ImproveTab_Value</sortBy><sortDescending>True</sortDescending>");
            var filter = (FurnitureFilter)filterField.GetValue(page);
            context.Check($"an old save's toggles load: art {filter.includeArt}, below {filter.onlyBelow}", !filter.includeArt && filter.onlyBelow == QualityCategory.Good);
            var sort = (Column<FurnitureGroup>)AccessTools.Field(typeof(TablePage<FurnitureGroup>), "sortBy").GetValue(page);
            context.Check($"and its sort: {sort?.labelKey}", sort?.labelKey == "Ordo_ImproveTab_Value");
            _ = new GameComponent_NatureTab(Current.Game);
            context.Check("the other pages' reset leaves them alone", !((FurnitureFilter)filterField.GetValue(page)).includeArt);
            _ = new GameComponent_ImproveTab(Current.Game);
            filter = (FurnitureFilter)filterField.GetValue(page);
            context.Check("a new game starts from the defaults", filter.includeArt && filter.onlyBelow == null);
        }
        finally
        {
            page.ResetChoices();
            System.IO.File.Delete(path);
        }
        return Task.CompletedTask;

        void Load(
            string nodes
        )
        {
            System.IO.File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<test>" + nodes + "</test>");
            Scribe.loader.InitLoading(path);
            Current.Game.GetComponent<GameComponent_ImproveTab>().ExposeData();
            Scribe.loader.FinalizeLoading();
        }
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
