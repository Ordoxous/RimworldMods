using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// A named set of apparel that's meant to be worn together, and how many of each to keep. Saved in the mod's settings,
// not the save, so the same outfits are there in every game. Defs are kept by name: settings load before defs do, and
// an outfit naming a def from a mod that's since been removed should keep the rest of its items.
public class Outfit : IExposable, IRenameable
{
    public string name = "";
    public bool forChildren;
    public List<OutfitItem> items = new();

    // A royal title ("title:<defName>") or Ideology role ("role:<defName>") whose apparel requirements the outfit is
    // checked against, or null
    public string requirementFor;

    // The recipes whose bills this outfit last put on benches, so updating its bills can offer to remove the bills of
    // items since taken out
    public List<string> billRecipes = new();

    public string RenamableLabel
    {
        get => name;
        set => name = value;
    }

    public string BaseLabel => name;
    public string InspectLabel => name;

    // The items a pawn this outfit is for could wear: their apparel still exists and fits adults or children. An
    // item that doesn't fit is kept, so switching back restores it, but it's left out of the grid, clashes and bills.
    public IEnumerable<OutfitItem> WearableItems => items.Where(i => i.Problem(this) is null or OutfitItem.NoRecipe);

    // The wearable items a recipe still makes: what bills, totals and the export use
    public IEnumerable<OutfitItem> UsableItems => items.Where(i => i.Problem(this) == null);

    public void ExposeData()
    {
        Scribe_Values.Look(ref name, "name", "");
        Scribe_Values.Look(ref forChildren, "forChildren");
        Scribe_Collections.Look(ref items, "items", LookMode.Deep);
        Scribe_Values.Look(ref requirementFor, "requirementFor");
        Scribe_Collections.Look(ref billRecipes, "billRecipes", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            items ??= new List<OutfitItem>();
            billRecipes ??= new List<string>();
            items.RemoveAll(i => i == null || i.thingDef.NullOrEmpty());
        }
    }

    public Outfit Copy(
        string newName
    ) => new()
    {
        name = newName,
        forChildren = forChildren,
        requirementFor = requirementFor,
        items = items.Select(i => i.Copy()).ToList(),
    };
}

// One piece of apparel in an outfit: what to make, what of, at which recipe, and the bill's repeat mode and count
public class OutfitItem : IExposable
{
    public string thingDef;
    public string recipeDef;

    // Null for any material the recipe allows
    public string stuffDef;

    public string repeatModeDef;

    // A "do X times" bill's X goes in repeatCount, every other mode's X in targetCount, Everybody Gets One's included
    public int count;

    // The bill's quality range starts here, and the stats and protection are shown for it
    public QualityCategory minQuality = QualityCategory.Awful;

    // What the bill counts towards X: pieces at or above this hit point fraction, so worn-out ones get replaced (vanilla
    // colonists mind tattered apparel below 50%), and whether worn ones count, which "one per person" needs
    public float minHp = 0.5f;
    public bool countWorn = true;

    public ThingDef Thing => DefDatabase<ThingDef>.GetNamedSilentFail(thingDef);

    public ThingDef Stuff => stuffDef.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(stuffDef);

    public BillRepeatModeDef RepeatMode =>
        (repeatModeDef.NullOrEmpty() ? null : DefDatabase<BillRepeatModeDef>.GetNamedSilentFail(repeatModeDef))
        ?? DefaultRepeatMode;

    // The chosen recipe if it still makes this, or the catalog's pick
    public RecipeDef Recipe
    {
        get
        {
            var recipe = recipeDef.NullOrEmpty() ? null : DefDatabase<RecipeDef>.GetNamedSilentFail(recipeDef);
            return recipe != null && ApparelCatalog.Produces(recipe) == Thing ? recipe : ApparelCatalog.DefaultRecipe(Thing);
        }
    }

    // The material the stats and costs are shown for: the chosen one, or what the game would pick by default
    public ThingDef StatStuff => Thing is { MadeFromStuff: true } thing ? Stuff ?? GenStuff.DefaultStuffFor(thing) : null;

    // Everybody Gets One's "One per person (+ X)" when it's loaded, so a new item keeps one for each colonist
    public static BillRepeatModeDef DefaultRepeatMode =>
        DefDatabase<BillRepeatModeDef>.GetNamedSilentFail("TD_PersonCount") ?? BillRepeatModeDefOf.TargetCount;

    // Everybody Gets One's "one per person, colonist or slave (+ X)" modes and Tweaks' "One per adult (+ X)" start at X = 0;
    // every other mode at 1
    public static int DefaultCount(
        BillRepeatModeDef mode
    ) => mode.defName is "TD_PersonCount" or "TD_ColonistCount" or "TD_SlaveCount" or "Ordo_OnePerAdult" ? 0 : 1;

    // Why an item can't be made for the outfit, as a translation key, or null when it can
    public const string Missing = "Ordo.OutfitPlanner.Problem.Missing";
    public const string WrongStage = "Ordo.OutfitPlanner.Problem.WrongStage";
    public const string NoRecipe = "Ordo.OutfitPlanner.Problem.NoRecipe";

    public string Problem(
        Outfit outfit
    )
    {
        var thing = Thing;
        if (thing == null)
        {
            return Missing;
        }

        if (!ApparelCatalog.FitsStage(thing, outfit.forChildren))
        {
            return WrongStage;
        }

        return Recipe == null ? NoRecipe : null;
    }

    public static OutfitItem For(
        ThingDef thing
    )
    {
        var mode = DefaultRepeatMode;
        return new OutfitItem
        {
            thingDef = thing.defName,
            recipeDef = ApparelCatalog.DefaultRecipe(thing)?.defName,
            repeatModeDef = mode.defName,
            count = DefaultCount(mode),
        };
    }

    public OutfitItem Copy() => (OutfitItem)MemberwiseClone();

    public void ExposeData()
    {
        Scribe_Values.Look(ref thingDef, "thing");
        Scribe_Values.Look(ref recipeDef, "recipe");
        Scribe_Values.Look(ref stuffDef, "stuff");
        Scribe_Values.Look(ref repeatModeDef, "repeatMode");
        Scribe_Values.Look(ref count, "count");
        Scribe_Values.Look(ref minQuality, "minQuality", QualityCategory.Awful);
        Scribe_Values.Look(ref minHp, "minHp", 0.5f);
        Scribe_Values.Look(ref countWorn, "countWorn", true);
    }
}
