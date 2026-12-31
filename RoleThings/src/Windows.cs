using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

// Opens from the Social tab's button and the role change ritual's
public class Window_Roles : Window
{
    public readonly RolesPanel Panel;

    public Window_Roles(
        Pawn openedFor,
        Dialog_BeginRitual dialog = null
    )
    {
        Panel = new RolesPanel(this, openedFor, dialog);
        doCloseX = true;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = true;
        forcePause = true;
        draggable = true;
    }

    public override Vector2 InitialSize => new(Mathf.Min(960f, UI.screenWidth), Mathf.Min(680f, UI.screenHeight));

    public override void DoWindowContents(
        Rect inRect
    ) => Panel.Draw(inRect);
}

// The Roles tab on the bottom bar. The game keeps one window per tab, so each opening makes a new panel
public class MainTabWindow_Roles : MainTabWindow
{
    public RolesPanel Panel { get; private set; }

    public override Vector2 RequestedTabSize => new(960f, 680f);

    public override void PreOpen()
    {
        var selected = Find.Selector.SingleSelectedThing as Pawn;
        var last = Panel?.Selected;
        Panel = new RolesPanel(this, selected is { IsFreeNonSlaveColonist: true, Ideo: not null } ? selected : null);
        if (selected == null)
            Panel.SelectAgain(last);
        base.PreOpen();
    }

    public override void DoWindowContents(
        Rect inRect
    ) => Panel.Draw(inRect);
}

public class MainButtonWorker_Roles : MainButtonWorker_ToggleTab
{
    private static readonly ResearchProjectDef TribalsCulture = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("VFET_Culture");

    // Hidden while there's no role to give, and before the culture research of VFE Tribals, which hides the Social tab's button
    public override bool Visible => base.Visible
        && RoleThingsMod.Settings.rolesTab
        && TribalsCulture is not { IsFinished: false }
        && Faction.OfPlayerSilentFail?.ideos is { } ideos
        && ideos.AllIdeos.Any(ideo => ideo.RolesListForReading.Count > 0);
}
