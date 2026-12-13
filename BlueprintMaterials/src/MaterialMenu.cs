using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BlueprintMaterials;

// One entry of the Select Material menu: its name, the material it uses, how much of that the selected blueprints need
// between them, and what choosing it does
public sealed class MaterialChoice
{
    public string Name;
    public ThingDef Material;
    public int Need;
    public bool Current;
    public Texture2D Icon;
    public Color IconColor;
    public Action Choose;
}

// Builds the menu from the choices: each with the stock on the map and what the selection needs, such as
// "Granite blocks (340, need 120)", the stock in red when short; and above them, once there are two or more materials to
// change to, quick picks for the one most in stock and the cheapest the colony has enough of
public static class MaterialMenu
{
    public static List<FloatMenuOption> Options(
        List<MaterialChoice> choices,
        Map map
    )
    {
        var stock = new Dictionary<ThingDef, int>();
        foreach (var choice in choices)
        {
            if (!stock.ContainsKey(choice.Material))
            {
                stock[choice.Material] = Stock(choice.Material, map);
            }
        }

        var options = choices
            .Select(choice => Option(choice, $"{choice.Name} {StockText(stock[choice.Material], choice.Need)}", MenuOptionPriority.Default))
            .ToList();

        var alternatives = choices.Where(choice => !choice.Current).ToList();
        if (alternatives.Count < 2)
        {
            return options;
        }

        // Floors that differ only by colour, such as carpets, share a material, so neither pick could choose between them
        MaterialChoice OnlyOneWith(MaterialChoice choice) =>
            choice != null && choices.Count(other => other.Material == choice.Material) == 1 ? choice : null;

        var mostInStock = OnlyOneWith(alternatives
            .Where(choice => stock[choice.Material] > 0)
            .OrderByDescending(choice => stock[choice.Material])
            .FirstOrDefault());
        var cheapest = OnlyOneWith(alternatives
            .Where(choice => stock[choice.Material] >= choice.Need)
            .OrderBy(choice => choice.Need * choice.Material.BaseMarketValue)
            .FirstOrDefault());

        if (mostInStock != null && mostInStock == cheapest)
        {
            options.Add(Option(mostInStock, "Ordo_BlueprintMaterials_MostInStockAndCheapest".Translate(mostInStock.Name), MenuOptionPriority.High));
            return options;
        }

        if (mostInStock != null)
        {
            options.Add(Option(mostInStock, "Ordo_BlueprintMaterials_MostInStock".Translate(mostInStock.Name), MenuOptionPriority.High));
        }

        if (cheapest != null)
        {
            options.Add(Option(cheapest, "Ordo_BlueprintMaterials_Cheapest".Translate(cheapest.Name), MenuOptionPriority.High));
        }

        return options;
    }

    // What colonists could bring: unforbidden stacks on the map and, with MultiFloors, on the other levels of its stack
    public static int Stock(
        ThingDef material,
        Map map
    )
    {
        var count = 0;
        foreach (var thing in map.listerThings.ThingsOfDef(material))
        {
            if (!thing.IsForbidden(Faction.OfPlayer))
            {
                count += thing.stackCount;
            }
        }

        return count + MultiFloorsLevels.CountOnOtherLevels(material, map);
    }

    // How much of the material it takes to build def from stuff (null for a floor)
    public static int CostOf(
        BuildableDef def,
        ThingDef stuff,
        ThingDef material
    )
    {
        foreach (var cost in def.CostListAdjusted(stuff, false))
        {
            if (cost.thingDef == material)
            {
                return cost.count;
            }
        }

        return 0;
    }

    // Resolved, since turning a TaggedString into a string strips its tags, and with them the red
    private static string StockText(
        int stock,
        int need
    )
    {
        var stockText = stock.ToString();
        return "Ordo_BlueprintMaterials_StockNeed".Translate(stock < need ? stockText.Colorize(ColorLibrary.RedReadable) : stockText, need).Resolve();
    }

    private static FloatMenuOption Option(
        MaterialChoice choice,
        string label,
        MenuOptionPriority priority
    ) => new(label, choice.Choose, choice.Icon, choice.IconColor, priority);
}
