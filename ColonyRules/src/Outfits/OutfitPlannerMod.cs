using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// The outfits, kept in the mod's settings so every game shares them. There's no settings page: the planner window is
// where they're edited.
public class OutfitPlannerSettings : ModSettings
{
    public List<Outfit> outfits = new();
    public bool includeUnresearched;
    public bool hideClashing;

    // While upgrading, only pieces that take out nothing but the item being upgraded
    public bool replaceOnlyThis;
    public CatalogSort sort = CatalogSort.Name;

    // The stat the Offset sort is by, a defName
    public string sortStat;

    // The outfit's grid folded down to its header, to give the item list the room
    public bool gridCollapsed;

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref outfits, "outfits", LookMode.Deep);
        Scribe_Values.Look(ref includeUnresearched, "includeUnresearched");
        Scribe_Values.Look(ref hideClashing, "hideClashing");
        Scribe_Values.Look(ref replaceOnlyThis, "replaceOnlyThis");
        Scribe_Values.Look(ref sort, "sort", CatalogSort.Name);
        Scribe_Values.Look(ref sortStat, "sortStat");
        Scribe_Values.Look(ref gridCollapsed, "gridCollapsed");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            outfits ??= new List<Outfit>();
            outfits.RemoveAll(o => o == null);
        }
    }

    // Everything saved, as one string, to tell whether anything changed
    public string Fingerprint()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(includeUnresearched).Append(hideClashing).Append(replaceOnlyThis).Append(sort).Append(sortStat).Append(gridCollapsed);
        foreach (var outfit in outfits)
        {
            sb.Append('|').Append(outfit.name).Append(outfit.forChildren).Append(outfit.requirementFor)
                .Append(string.Join(",", outfit.billRecipes));
            foreach (var i in outfit.items)
            {
                sb.Append(';').Append(i.thingDef).Append(',').Append(i.recipeDef).Append(',').Append(i.stuffDef)
                    .Append(',').Append(i.repeatModeDef).Append(',').Append(i.count).Append(',').Append(i.minQuality)
                    .Append(',').Append(i.minHp).Append(',').Append(i.countWorn);
            }
        }

        return sb.ToString();
    }

    public string UniqueName(
        string wanted
    )
    {
        var name = wanted;
        for (var n = 2; outfits.Any(o => o.name == name); n++)
        {
            name = $"{wanted} {n}";
        }

        return name;
    }
}

public class OutfitPlannerMod : Mod
{
    public static OutfitPlannerSettings Settings { get; private set; }

    public OutfitPlannerMod(
        ModContentPack content
    ) : base(content)
    {
        Ordo.ColonyRules.ColonyRulesMod.BringSettings(content, "OutfitPlanner", nameof(OutfitPlannerMod));
        Settings = GetSettings<OutfitPlannerSettings>();
    }
}
