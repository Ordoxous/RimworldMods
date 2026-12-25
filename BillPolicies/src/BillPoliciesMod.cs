using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

// A policy kept in the mod's settings, shared by every save: its settings without stockpiles or pawns, which belong
// to one game, and which new bills it's given to. addToNewGames puts it in every new game.
public class LibraryEntry : IExposable
{
    public string label;
    public BillSettings settings = new();
    public List<PolicyField> perBill = new(CraftingPolicy.DefaultPerBill);
    public List<string> newBills = new();
    public bool addToNewGames;

    public static LibraryEntry From(
        CraftingPolicy policy
    )
    {
        var entry = new LibraryEntry
        {
            label = policy.label,
            perBill = policy.perBill.ToList(),
            newBills = policy.newBills.ToList(),
        };
        entry.settings.CopyFrom(policy.settings);
        entry.settings.StripReferences();
        return entry;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref label, "label");
        Scribe_Deep.Look(ref settings, "settings");
        Scribe_Collections.Look(ref perBill, "perBill", LookMode.Value);
        Scribe_Collections.Look(ref newBills, "newBills", LookMode.Value);
        Scribe_Values.Look(ref addToNewGames, "addToNewGames");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            settings ??= new BillSettings();
            perBill ??= new List<PolicyField>(CraftingPolicy.DefaultPerBill);
            newBills ??= new List<string>();
        }
    }
}

public class BillPoliciesSettings : ModSettings
{
    public List<LibraryEntry> library = new();

    // Saves policy to the library, replacing an entry of the same name but keeping its "add to new games"
    public void Save(
        CraftingPolicy policy
    )
    {
        var entry = LibraryEntry.From(policy);
        var index = library.FindIndex(old => old.label == policy.label);
        if (index >= 0)
        {
            entry.addToNewGames = library[index].addToNewGames;
            library[index] = entry;
        }
        else
            library.Add(entry);

        Write();
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref library, "library", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            library ??= new List<LibraryEntry>();
            library.RemoveAll(entry => entry == null);
        }
    }
}

public class BillPoliciesMod : Mod
{
    public static BillPoliciesSettings Settings;
    private Vector2 scroll;

    public BillPoliciesMod(
        ModContentPack content
    ) : base(content)
    {
        Settings = GetSettings<BillPoliciesSettings>();
    }

    public override string SettingsCategory() => "Ordo_BillPolicies_SettingsCategory".Translate();

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var y = inRect.y;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 50f), "Ordo_BillPolicies_LibraryIntro".Translate());
        y += 54f;
        var library = Settings.library;
        var outRect = new Rect(inRect.x, y, inRect.width, inRect.yMax - y);
        if (library.Count == 0)
        {
            using (new TextBlock(TextAnchor.UpperCenter, ColoredText.SubtleGrayColor))
                Widgets.Label(outRect, "Ordo_BillPolicies_LibraryEmpty".Translate());
            return;
        }

        const float rowHeight = 30f;
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, library.Count * rowHeight);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        LibraryEntry deleted = null;
        for (var i = 0; i < library.Count; i++)
        {
            var entry = library[i];
            var row = new Rect(0f, i * rowHeight, viewRect.width, rowHeight);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);
            var deleteRect = new Rect(row.xMax - 28f, row.y + 3f, 24f, 24f);
            var newGamesRect = new Rect(row.xMax - 260f, row.y, 220f, rowHeight);
            using (new TextBlock(TextAnchor.MiddleLeft))
            {
                Widgets.LabelEllipses(new Rect(row.x + 6f, row.y, newGamesRect.x - row.x - 12f, rowHeight),
                    entry.label + "  " + Summary(entry).Colorize(ColoredText.SubtleGrayColor));
            }

            var before = entry.addToNewGames;
            Widgets.CheckboxLabeled(newGamesRect, "Ordo_BillPolicies_AddToNewGames".Translate(), ref entry.addToNewGames);
            if (before != entry.addToNewGames)
                Settings.Write();
            if (Widgets.ButtonImage(deleteRect, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
                deleted = entry;
            TooltipHandler.TipRegion(deleteRect, "Ordo_BillPolicies_LibraryDeleteTip".Translate());
        }

        Widgets.EndScrollView();
        if (deleted != null)
        {
            library.Remove(deleted);
            Settings.Write();
        }
    }

    private static string Summary(
        LibraryEntry entry
    ) => entry.settings.Describe(PolicyField.RepeatMode) + ", " + entry.settings.Describe(PolicyField.Quality)
         + (entry.newBills.Count == 0 ? "" : ", " + "Ordo_BillPolicies_LibraryNewBills".Translate(string.Join(", ", entry.newBills.Select(NewBillScope.Label))));
}
