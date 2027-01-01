using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// The planner, a main tab that fills the screen above the bottom bar: outfits on the left, the apparel the colony can make in the middle (MainTabWindow_OutfitPlanner.Catalog.cs),
// and the chosen outfit on the right (MainTabWindow_OutfitPlanner.Outfit.cs) as a grid of body part groups by layer, its items
// with their bill settings and status, and its totals. Picking an item that clashes with the outfit swaps it in for what
// it clashes with.
public partial class MainTabWindow_OutfitPlanner : MainTabWindow
{
    private const float OutfitsWidth = 190f;
    // The catalog takes a share of the width, as its rows carry the comparison while upgrading
    private const float CatalogShare = 0.3f;
    private const float CatalogMinWidth = 320f;
    private const float CatalogMaxWidth = 560f;
    private const float Gap = 10f;
    private const float RowHeight = 28f;

    private static readonly Color ClashColor = new(1f, 1f, 1f, 0.45f);

    // Kept between openings, as an index so a deleted outfit can't linger
    private static int selectedIndex = -1;

    private Vector2 outfitsScroll;

    // The last change to an outfit's items that a click made (a pick, a swap, a removal), to undo it
    private Outfit undoOutfit;
    private List<OutfitItem> undoItems;

    // Saves a second or so after anything changes, so quitting with the window open loses nothing. Changes come from
    // many places (float menus, the count fields), so it compares what would be saved instead of tracking each one.
    private string savedFingerprint;
    private float checkedAt;

    // The whole screen above the bottom bar, as the research tab does
    public override Vector2 RequestedTabSize => new(UI.screenWidth, UI.screenHeight - 35f);

    private static OutfitPlannerSettings Settings => OutfitPlannerMod.Settings;

    private static Outfit Selected =>
        selectedIndex >= 0 && selectedIndex < Settings.outfits.Count ? Settings.outfits[selectedIndex] : null;

    public MainTabWindow_OutfitPlanner()
    {
        doCloseX = true;
        forcePause = false;
        closeOnClickedOutside = false;

        // Enter in the search box would close it
        closeOnAccept = false;
    }

    // Opens or closes the tab, as its main button does, from the bill tab's button and Mint's
    public static void Toggle()
    {
        if (DefDatabase<MainButtonDef>.GetNamedSilentFail("Ordo_OutfitPlanner") is { } def)
        {
            Find.MainTabsRoot.ToggleTab(def);
        }
    }

    public override void PostOpen()
    {
        base.PostOpen();
        if (Selected == null && Settings.outfits.Count > 0)
        {
            Select(0);
        }

        savedFingerprint = Settings.Fingerprint();
    }

    public override void PostClose()
    {
        base.PostClose();
        Settings.Write();
    }

    public override void WindowUpdate()
    {
        base.WindowUpdate();
        if (Time.realtimeSinceStartup - checkedAt < 1f)
        {
            return;
        }

        checkedAt = Time.realtimeSinceStartup;
        var fingerprint = Settings.Fingerprint();
        if (fingerprint != savedFingerprint)
        {
            savedFingerprint = fingerprint;
            Settings.Write();
        }
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        hovered = null;
        Text.Font = GameFont.Medium;
        Widgets.Label(inRect.TopPartPixels(34f), "Ordo.OutfitPlanner.Title".Translate());
        Text.Font = GameFont.Small;
        inRect.yMin += 40f;

        var outfits = inRect.LeftPartPixels(OutfitsWidth);
        var catalogWidth = Mathf.Clamp(inRect.width * CatalogShare, CatalogMinWidth, CatalogMaxWidth);
        var catalogRect = new Rect(outfits.xMax + Gap, inRect.y, catalogWidth, inRect.height);
        var outfitRect = new Rect(catalogRect.xMax + Gap, inRect.y, inRect.xMax - catalogRect.xMax - Gap, inRect.height);

        DoOutfits(outfits);
        DoCatalog(catalogRect);
        DoOutfit(outfitRect);

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    // ---- Outfits ----

    private void DoOutfits(
        Rect rect
    )
    {
        var buttons = rect.BottomPartPixels(RowHeight * 3f + 8f);
        var list = new Rect(rect.x, rect.y, rect.width, rect.height - buttons.height - 6f);
        Widgets.DrawMenuSection(list);

        var view = new Rect(0f, 0f, list.width - 16f, Settings.outfits.Count * RowHeight);
        Widgets.BeginScrollView(list.ContractedBy(2f), ref outfitsScroll, view);
        for (var i = 0; i < Settings.outfits.Count; i++)
        {
            var outfit = Settings.outfits[i];
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight);
            if (i == selectedIndex)
            {
                Widgets.DrawHighlightSelected(row);
            }
            else
            {
                Widgets.DrawHighlightIfMouseover(row);
            }

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(row.ContractedBy(4f, 0f), outfit.name);
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = Color.gray;
            Widgets.Label(row.ContractedBy(4f, 0f), outfit.items.Count.ToString());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(row))
            {
                Select(i);
            }
        }

        Widgets.EndScrollView();

        var half = (buttons.width - 4f) / 2f;
        Rect Cell(
            int row,
            int column
        ) => new(buttons.x + column * (half + 4f), buttons.y + row * (RowHeight + 4f), half, RowHeight);

        var selected = Selected;
        if (Widgets.ButtonText(Cell(0, 0), "Ordo.OutfitPlanner.New".Translate()))
        {
            Add(new Outfit { name = Settings.UniqueName("Ordo.OutfitPlanner.DefaultName".Translate()) });
        }

        if (Widgets.ButtonText(Cell(0, 1), "Ordo.OutfitPlanner.Copy".Translate(), active: selected != null) && selected != null)
        {
            Add(selected.Copy(Settings.UniqueName(selected.name)));
        }

        if (Widgets.ButtonText(Cell(1, 0), "Ordo.OutfitPlanner.Rename".Translate(), active: selected != null) && selected != null)
        {
            Find.WindowStack.Add(new Dialog_RenameOutfit(selected));
        }

        if (Widgets.ButtonText(Cell(1, 1), "Ordo.OutfitPlanner.Delete".Translate(), active: selected != null) && selected != null)
        {
            ConfirmDelete(selected);
        }

        // Sharing as text: the selected outfit out, any outfits in
        var copyText = Cell(2, 0);
        if (Widgets.ButtonText(copyText, "Ordo.OutfitPlanner.CopyText".Translate(), active: selected != null) && selected != null)
        {
            OutfitSharing.CopyToClipboard(new[] { selected });
        }

        TooltipHandler.TipRegion(copyText, "Ordo.OutfitPlanner.CopyTextTip".Translate());

        var pasteText = Cell(2, 1);
        if (Widgets.ButtonText(pasteText, "Ordo.OutfitPlanner.PasteText".Translate()) && OutfitSharing.PasteFromClipboard(Settings) > 0)
        {
            Select(Settings.outfits.Count - 1);
            Settings.Write();
        }

        TooltipHandler.TipRegion(pasteText, "Ordo.OutfitPlanner.PasteTextTip".Translate());
    }

    private void ConfirmDelete(
        Outfit selected
    )
    {
        void Delete(
            bool clone
        )
        {
            Settings.outfits.Remove(selected);
            Select(Mathf.Min(selectedIndex, Settings.outfits.Count - 1));
            Settings.Write();
            if (clone)
            {
                MintMenus.RemoveTemplate(selected.name);
            }
        }

        // With an exported clone, ask whether it goes too
        Find.WindowStack.Add(MintMenus.HasTemplate(selected.name)
            ? new Dialog_MessageBox(
                "Ordo.OutfitPlanner.ConfirmDeleteWithClone".Translate(selected.name),
                "Ordo.OutfitPlanner.DeleteBoth".Translate(),
                () => Delete(clone: true),
                "Ordo.OutfitPlanner.KeepClone".Translate(),
                () => Delete(clone: false),
                buttonADestructive: true)
            {
                buttonCText = "Cancel".Translate(),
                buttonCClose = true,
            }
            : Dialog_MessageBox.CreateConfirmation(
                "Ordo.OutfitPlanner.ConfirmDelete".Translate(selected.name),
                () => Delete(clone: false),
                destructive: true));
    }

    private void Select(
        int index
    )
    {
        selectedIndex = index;
        filterGroup = null;
        filterLayer = null;
        countBuffers.Clear();
    }

    private void Add(
        Outfit outfit
    )
    {
        Settings.outfits.Add(outfit);
        Select(Settings.outfits.Count - 1);
        Settings.Write();
    }

    // Keeps the outfit's items as they are, before a click changes them
    private void RememberForUndo(
        Outfit outfit
    )
    {
        undoOutfit = outfit;
        undoItems = outfit.items.Select(i => i.Copy()).ToList();
    }

    private bool CanUndo(
        Outfit outfit
    ) => undoOutfit == outfit && undoItems != null;

    private void Undo()
    {
        undoOutfit.items = undoItems;
        undoOutfit = null;
        undoItems = null;
        countBuffers.Clear();
    }
}

public class Dialog_RenameOutfit : Dialog_Rename<Outfit>
{
    private readonly string oldName;

    public Dialog_RenameOutfit(
        Outfit renaming
    ) : base(renaming)
    {
        oldName = renaming.name;
    }

    // Names stay unique: an exported Mint clone is found by its outfit's name. Public only because the game assembly is
    // publicized for compiling; the runtime allows widening an override.
    public override AcceptanceReport NameIsValid(
        string name
    )
    {
        var result = base.NameIsValid(name);
        if (!result.Accepted)
        {
            return result;
        }

        return OutfitPlannerMod.Settings.outfits.Any(o => o != renaming && o.name == name) ? "NameIsInUse".Translate() : true;
    }

    // The exported clone takes the new name too
    public override void OnRenamed(
        string name
    )
    {
        base.OnRenamed(name);
        MintMenus.RenameTemplate(oldName, name);
        OutfitPlannerMod.Settings.Write();
    }
}
