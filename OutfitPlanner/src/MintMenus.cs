using System.Runtime.CompilerServices;
using DubsMintMenus;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// Dubs Mint Menus, an optional mod: an outfit exports as one of its bench templates, listed in its bill menu's Clones
// tab, where pasting it onto the selected benches adds the bills each can make. Its types are only touched from the
// NoInlining methods below, reached only when it's active.
[StaticConstructorOnStartup]
public static class MintMenus
{
    public const string PackageId = "Dubwise.DubsMintMenus";

    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    private static readonly Texture2D ButtonIcon = ContentFinder<Texture2D>.Get("Things/Item/Equipment/Apparel/ApparelBox", reportFailure: false)
        ?? ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter", reportFailure: false)
        ?? BaseContent.BadTex;

    static MintMenus()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(MintMenus).Namespace);
        harmony.TryPatch(
            AccessTools.Method("DubsMintMenus.DubGUI:InputField"),
            "DubGUI.InputField",
            "the bill menu has no button to open the outfit planner",
            prefix: new HarmonyMethod(typeof(MintMenus), nameof(InputFieldPrefix)));
    }

    // The bill menu's bench search box is narrowed by a button's width, and the button drawn in the gap, ahead of
    // the box's clear button
    private static void InputFieldPrefix(
        string name,
        ref Rect rect
    )
    {
        if (name != "BenchSearch")
        {
            return;
        }

        rect.width -= rect.height + 2f;
        var button = new Rect(rect.xMax + 2f, rect.y, rect.height, rect.height);
        if (Widgets.ButtonImageFitted(button, ButtonIcon))
        {
            Dialog_OutfitPlanner.Toggle();
        }

        TooltipHandler.TipRegion(button, "Ordo.OutfitPlanner.OpenTip".Translate());
    }


    // Adds or replaces the template named after the outfit. Returns how many bills it holds.
    public static int Export(
        Outfit outfit
    ) => Active ? ExportToMint(outfit) : 0;

    public static bool HasTemplate(
        string name
    ) => Active && IndexOfTemplate(name) >= 0;

    // Keeps an exported template with its outfit when the outfit is renamed
    public static void RenameTemplate(
        string from,
        string to
    )
    {
        if (Active && from != to)
        {
            RenameMintTemplate(from, to);
        }
    }

    public static void RemoveTemplate(
        string name
    )
    {
        if (Active)
        {
            RemoveMintTemplate(name);
        }
    }

    // Loops, not lambdas, over Mint's types: a lambda that captures nothing is cached in a static field of a delegate
    // type naming FBenchTemplate, which dev mode reads even when Mint isn't loaded.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ExportToMint(
        Outfit outfit
    )
    {
        var bench = OutfitBills.MainBench(outfit);
        var bills = OutfitBills.MakeAll(outfit);
        if (bench == null || bills.Count == 0)
        {
            return 0;
        }

        RemoveMintTemplate(outfit.name, write: false);

        // Mint gives a template's bills negative load IDs, so they never collide with a game's. Its own are small
        // (-11, -21, from the template and bill counts), so these start a million below zero, or below the lowest
        // already taken, and every template keeps IDs of its own.
        var templates = DubsMintMenus.Settings.fbenchTemplates;
        var lowest = -1_000_000;
        foreach (var existing in templates)
        {
            foreach (var bill in existing.FBills)
            {
                if (bill.loadID < lowest)
                {
                    lowest = bill.loadID;
                }
            }
        }

        var template = new FBenchTemplate { Name = outfit.name, BenchDef = bench.defName };
        for (var i = 0; i < bills.Count; i++)
        {
            bills[i].loadID = lowest - 1 - i;
            template.FBills.Add(bills[i]);
        }

        templates.Add(template);
        DubsMintMenusMod.Settings.Write();
        return bills.Count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int IndexOfTemplate(
        string name
    )
    {
        var templates = DubsMintMenus.Settings.fbenchTemplates;
        for (var i = 0; i < templates.Count; i++)
        {
            if (templates[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RenameMintTemplate(
        string from,
        string to
    )
    {
        var index = IndexOfTemplate(from);
        if (index < 0)
        {
            return;
        }

        DubsMintMenus.Settings.fbenchTemplates[index].Name = to;
        DubsMintMenusMod.Settings.Write();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RemoveMintTemplate(
        string name,
        bool write = true
    )
    {
        var templates = DubsMintMenus.Settings.fbenchTemplates;
        for (var i = templates.Count - 1; i >= 0; i--)
        {
            if (templates[i].Name == name)
            {
                templates.RemoveAt(i);
            }
        }

        if (write)
        {
            DubsMintMenusMod.Settings.Write();
        }
    }
}
