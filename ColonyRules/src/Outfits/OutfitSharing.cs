using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// Outfits as one line of text, to share with someone or keep outside the game. Defs are named by defName, so an outfit
// reads the same in any game with the same mods; items whose apparel isn't loaded are skipped on paste.
// The text is "OutfitPlanner1:" then each outfit as "name|children|requirement|items", separated by "#", with items as
// "thing,recipe,stuff,mode,count,quality,hp,worn" separated by ";".
public static class OutfitSharing
{
    public const string Prefix = "OutfitPlanner1:";

    public static string Export(
        IEnumerable<Outfit> outfits
    ) => Prefix + string.Join("#", outfits.Select(ExportOne));

    private static string ExportOne(
        Outfit outfit
    ) => string.Join("|",
        Clean(outfit.name),
        outfit.forChildren ? "1" : "0",
        outfit.requirementFor ?? "",
        string.Join(";", outfit.items.Select(i => string.Join(",",
            i.thingDef,
            i.recipeDef ?? "",
            i.stuffDef ?? "",
            i.repeatModeDef ?? "",
            i.count.ToString(CultureInfo.InvariantCulture),
            ((int)i.minQuality).ToString(CultureInfo.InvariantCulture),
            i.minHp.ToString("0.###", CultureInfo.InvariantCulture),
            i.countWorn ? "1" : "0"))));

    // The separators can't appear in a name, and neither can a line break, so the text stays one line
    private static string Clean(
        string name
    ) => new string((name ?? "").Where(c => c != '|' && c != '#' && c != ';' && c != ',' && !char.IsControl(c)).ToArray()).Trim();

    // Reads outfits from text, counting the items skipped because their apparel isn't loaded. False if it isn't
    // outfit text at all.
    public static bool TryParse(
        string text,
        out List<Outfit> outfits,
        out int skipped
    )
    {
        outfits = new List<Outfit>();
        skipped = 0;
        text = text?.Trim();
        if (text == null || !text.StartsWith(Prefix))
        {
            return false;
        }

        foreach (var part in text.Substring(Prefix.Length).Split('#'))
        {
            var fields = part.Split('|');
            if (fields.Length < 4)
            {
                continue;
            }

            var outfit = new Outfit
            {
                name = fields[0],
                forChildren = fields[1] == "1",
                requirementFor = fields[2].NullOrEmpty() ? null : fields[2],
            };
            foreach (var entry in fields[3].Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var f = entry.Split(',');
                if (f.Length < 8 || DefDatabase<ThingDef>.GetNamedSilentFail(f[0]) == null)
                {
                    skipped++;
                    continue;
                }

                int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count);
                int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var quality);
                float.TryParse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var hp);
                outfit.items.Add(new OutfitItem
                {
                    thingDef = f[0],
                    recipeDef = f[1].NullOrEmpty() ? null : f[1],
                    stuffDef = f[2].NullOrEmpty() ? null : f[2],
                    repeatModeDef = f[3].NullOrEmpty() ? null : f[3],
                    count = count,
                    minQuality = (QualityCategory)Mathf.Clamp(quality, 0, (int)QualityCategory.Legendary),
                    minHp = Mathf.Clamp01(hp),
                    countWorn = f[7] == "1",
                });
            }

            outfits.Add(outfit);
        }

        return outfits.Count > 0;
    }

    public static void CopyToClipboard(
        IEnumerable<Outfit> outfits
    )
    {
        GUIUtility.systemCopyBuffer = Export(outfits);
        Messages.Message("Ordo.OutfitPlanner.CopiedText".Translate(), MessageTypeDefOf.TaskCompletion, historical: false);
    }

    // Adds the outfits in the clipboard under free names, and returns how many it added
    public static int PasteFromClipboard(
        OutfitPlannerSettings settings
    )
    {
        if (!TryParse(GUIUtility.systemCopyBuffer, out var outfits, out var skipped))
        {
            Messages.Message("Ordo.OutfitPlanner.NoOutfitText".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return 0;
        }

        foreach (var outfit in outfits)
        {
            outfit.name = settings.UniqueName(outfit.name.NullOrEmpty() ? "Ordo.OutfitPlanner.DefaultName".Translate().ToString() : outfit.name);
            settings.outfits.Add(outfit);
        }

        Messages.Message(
            skipped > 0 ? "Ordo.OutfitPlanner.PastedSkipped".Translate(outfits.Count, skipped) : "Ordo.OutfitPlanner.Pasted".Translate(outfits.Count),
            MessageTypeDefOf.TaskCompletion,
            historical: false);
        return outfits.Count;
    }
}
