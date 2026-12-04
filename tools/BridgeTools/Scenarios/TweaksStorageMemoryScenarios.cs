using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// StorageMemoryBookcaseSave: a bookcase holding Storage Memory's cached books is saved and loaded whole, in Tweaks' format
// and in Storage Memory's own (both values under "cachedBooks"), which lost the bookcase on load before; one with nothing
// cached loads too. The bookcase is saved by itself, unspawned, to a temporary file.
public static partial class TweaksScenarios
{
    private const string StorageMemoryId = "Karshou.StorageMemory";

    private static Task StorageMemoryBookcaseSaves(
        ScenarioContext context
    )
    {
        var def = DefDatabase<ThingDef>.AllDefs.FirstOrDefault(d => d.thingClass == typeof(Building_Bookcase)
            && d.comps.Any(c => c.compClass?.FullName == "StorageMemory.BuildingBookcase.CompBookcaseMemory"));
        if (def == null)
        {
            context.Fail("No bookcase with Storage Memory's CompBookcaseMemory");
            return Task.CompletedTask;
        }

        RoundTrip(context, def, cached: true, oldFormat: false);
        RoundTrip(context, def, cached: true, oldFormat: true);
        RoundTrip(context, def, cached: false, oldFormat: true);
        return Task.CompletedTask;
    }

    private static void RoundTrip(
        ScenarioContext context,
        ThingDef def,
        bool cached,
        bool oldFormat
    )
    {
        var what = $"{(cached ? "with cached books" : "with nothing cached")}, {(oldFormat ? "Storage Memory's format" : "Tweaks' format")}";
        var bookcase = (Thing)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        var comp = ((ThingWithComps)bookcase).AllComps.First(c => c.GetType().FullName == "StorageMemory.BuildingBookcase.CompBookcaseMemory");
        var books = Traverse.Create(comp).Field<List<Thing>>("_cachedBooks");
        if (cached)
        {
            Traverse.Create(comp).Field<bool>("_useCachedBooks").Value = true;
            books.Value.Add(ThingMaker.MakeThing(ThingDefOf.Novel));
            books.Value.Add(ThingMaker.MakeThing(ThingDefOf.TextBook));
        }

        var path = Path.Combine(Path.GetTempPath(), "ordo_storagememory_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref bookcase, "thing");
            Scribe.saver.FinalizeSaving();
            var text = File.ReadAllText(path);
            if (oldFormat)
            {
                // Storage Memory writes the flag only when it's on, then the list, both as cachedBooks
                text = text.Replace("ordo_cachedBooks", "cachedBooks");
                File.WriteAllText(path, text);
            }
            else
            {
                context.Check($"{what}: the books are saved under their own label", text.Contains("<ordo_cachedBooks>"));
            }

            Thing loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "thing");
            Scribe.loader.FinalizeLoading();
            var loadedComp = (loaded as ThingWithComps)?.AllComps.FirstOrDefault(c => c.GetType() == comp.GetType());
            var loadedBooks = loadedComp == null ? null : Traverse.Create(loadedComp).Field<List<Thing>>("_cachedBooks").Value;
            var loadedUse = loadedComp != null && Traverse.Create(loadedComp).Field<bool>("_useCachedBooks").Value;
            context.Check($"{what}: the bookcase loads", loaded != null && loaded.def == def);
            context.Check($"{what}: flag {loadedUse}, {loadedBooks?.Count} books ({string.Join(", ", loadedBooks?.Select(b => b.def.defName) ?? Enumerable.Empty<string>())})",
                loadedUse == cached && loadedBooks != null && loadedBooks.Count == (cached ? 2 : 0));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
