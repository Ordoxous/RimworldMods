using System;
using System.Linq;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools;

// Lists the buildings a player can build, for audits such as which ones can't be minified. Works from the main menu
public sealed class BuildingDefTools
{
    [Tool("ordo/building_defs", Description = "List player-buildable building ThingDefs (those with a designationCategory) with their mod, architect category, size, whether they're minifiable and their thing categories. Filter by minifiable, mod name or packageId, architect category, or defName/label text.")]
    public static object BuildingDefs(
        [ToolParameter(Description = "true or false to keep only minifiable or non-minifiable ones")] string minifiable = null,
        [ToolParameter(Description = "Only defs from mods whose name or packageId contains this (case-insensitive)")] string mod = null,
        [ToolParameter(Description = "Only this architect category defName, e.g. Power, Production, Furniture")] string designationCategory = null,
        [ToolParameter(Description = "Only defs whose defName or label contains this (case-insensitive)")] string filter = null
    )
    {
        bool? wantMinifiable = string.IsNullOrEmpty(minifiable) ? null : bool.Parse(minifiable);
        var rows = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.category == ThingCategory.Building && def.designationCategory != null && def.BuildableByPlayer)
            .Where(def => wantMinifiable == null || def.Minifiable == wantMinifiable)
            .Where(def => designationCategory == null || def.designationCategory.defName.Equals(designationCategory, StringComparison.OrdinalIgnoreCase))
            .Where(def => mod == null || Contains(def.modContentPack?.Name, mod) || Contains(def.modContentPack?.PackageId, mod))
            .Where(def => filter == null || Contains(def.defName, filter) || Contains(def.label, filter))
            .OrderBy(def => def.modContentPack?.Name ?? "", StringComparer.Ordinal)
            .ThenBy(def => def.designationCategory.defName, StringComparer.Ordinal)
            .ThenBy(def => def.defName, StringComparer.Ordinal)
            .Select(def => new
            {
                def.defName,
                def.label,
                mod = def.modContentPack?.Name,
                packageId = def.modContentPack?.PackageId,
                category = def.designationCategory.defName,
                size = $"{def.size.x}x{def.size.z}",
                minifiable = def.Minifiable,
                thingCategories = def.thingCategories?.Select(c => c.defName).ToList(),
                mass = def.statBases?.FirstOrDefault(s => s.stat == StatDefOf.Mass)?.value,
                thingClass = def.thingClass?.Name,
                edifice = def.building?.isEdifice,
                linked = def.graphicData?.Linked,
                door = def.IsDoor,
                conduit = def.EverTransmitsPower && def.building?.isEdifice == false
            })
            .ToList();
        return new { success = true, count = rows.Count, buildings = rows };
    }

    private static bool Contains(string text, string part) =>
        text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
}
