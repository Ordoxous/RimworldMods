using System;
using System.Collections.Generic;
using System.Linq;
using NiceBillTab;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

// Prosthetics, shells and the like often share one picture. A recipe whose picture another product at the same bench
// has too gets the word that sets its name apart written over it: LEG and ARM for "prosthetic leg" and "prosthetic arm".
public static class IconBadges
{
    private static readonly Dictionary<ThingDef, Dictionary<RecipeDef, string>> byBench = new();

    public static string Of(
        ThingDef bench,
        RecipeDef recipe
    )
    {
        if (!byBench.TryGetValue(bench, out var badges))
            byBench[bench] = badges = Make(bench);
        return badges.GetValueOrDefault(recipe);
    }

    public static void Draw(
        Rect icon,
        RecipeDef recipe
    )
    {
        if (!BillThingsMod.Settings.iconBadges || TabBillsDrawer.LastSelTable == null || Event.current.type != EventType.Repaint)
            return;
        var badge = Of(TabBillsDrawer.LastSelTable.def, recipe);
        if (badge == null)
            return;
        using (new TextBlock(GameFont.Tiny, TextAnchor.LowerCenter, false))
        {
            var letters = Mathf.Min(badge.Length, icon.width > 40f ? 7 : 3);
            var strip = new Rect(icon.x, icon.yMax - 11f, icon.width, 11f);
            Widgets.DrawBoxSolid(strip, new Color(0.05f, 0.05f, 0.06f, 0.8f));
            GUI.color = new Color(0.95f, 0.88f, 0.65f);
            Widgets.Label(new Rect(icon.x - 4f, icon.yMax - 18f, icon.width + 8f, 21f), badge.Substring(0, letters));
            GUI.color = Color.white;
        }
    }

    private static Dictionary<RecipeDef, string> Make(
        ThingDef bench
    )
    {
        var badges = new Dictionary<RecipeDef, string>();
        foreach (var picture in bench.AllRecipes.Distinct().GroupBy(recipe => TabBillsDrawer.GetIcon(recipe, null)))
        {
            // Batch sizes of one product aren't told apart by its name
            var names = picture.Select(Name).Distinct().ToList();
            if (names.Count < 2)
                continue;
            var uses = names.SelectMany(name => Words(name).Distinct()).GroupBy(word => word).ToDictionary(group => group.Key, group => group.Count());
            foreach (var recipe in picture)
            {
                var words = Words(Name(recipe));
                if (words.Count > 0)
                    badges[recipe] = words.Last(word => uses[word] == words.Min(other => uses[other])).ToUpper();
            }
        }

        return badges;
    }

    private static string Name(
        RecipeDef recipe
    ) => recipe.ProducedThingDef?.label ?? recipe.label ?? recipe.defName;

    private static List<string> Words(
        string name
    ) => name.ToLower().Split([' ', '-', '(', ')', ',', '/'], StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length > 1).ToList();
}
