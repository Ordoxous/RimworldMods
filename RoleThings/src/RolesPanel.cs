using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

// Every role on the left, and the colonists for the chosen one on the right, best first. Drawn by the Roles tab and by the
// window that opens from the Social tab and the role change ritual
public class RolesPanel
{
    private const float RolesWidth = 270f;
    private const float RoleHeight = 46f;
    private const float HeadingHeight = 28f;
    private const float RowHeight = 62f;
    private const float PortraitSize = 50f;
    private const float ButtonWidth = 110f;
    private const float SkillsWidth = 190f;
    private static readonly Color Gold = new(1f, 0.82f, 0.3f);
    private static readonly Color Faint = new(0.65f, 0.65f, 0.65f);

    // The window it's drawn in, which closes once a choice is made
    private readonly Window host;

    // The colonist it was opened for, or null: the tab opens with nobody selected too
    private readonly Pawn openedFor;

    // The role change ritual's window the choice goes back to, or null when not opened from one
    private readonly Dialog_BeginRitual dialog;
    private readonly List<Precept_Role> roles;
    private Vector2 rolesScroll;
    private Vector2 rowsScroll;

    public Precept_Role Selected { get; private set; }

    public RolesPanel(
        Window host,
        Pawn openedFor,
        Dialog_BeginRitual dialog = null
    )
    {
        this.host = host;
        this.openedFor = openedFor;
        this.dialog = dialog;
        roles = Roles(openedFor);
        Selected = dialog?.assignments.RoleChangeSelection is { } chosen && roles.Contains(chosen) ? chosen
            : openedFor?.Ideo?.GetRole(openedFor) is { } held && roles.Contains(held) ? held : BestRoleFor(openedFor) ?? roles.FirstOrDefault();
    }

    // The roles of every ideoligion the colonists follow, the opener's first. Only the primary one's leader leads
    public static List<Precept_Role> Roles(
        Pawn openedFor
    )
    {
        var ideos = Faction.OfPlayer.ideos;
        return ideos.AllIdeos
            .OrderByDescending(ideo => ideo == openedFor?.Ideo)
            .SelectMany(ideo => ideo.RolesListForReading
                .Where(role => !role.def.leaderRole || ideo == ideos.PrimaryIdeo)
                .OrderByDescending(role => role.def.displayOrderInImpact))
            .ToList();
    }

    // The role the colonist could take that they score highest in
    private Precept_Role BestRoleFor(
        Pawn pawn
    ) => roles.Where(role => role.Active)
        .Select(role => (role, rating: RoleRanking.For(role).Of(pawn)))
        .Where(pair => pair.rating is { CanAssign: true })
        .OrderByDescending(pair => pair.rating.Score)
        .Select(pair => pair.role).FirstOrDefault();

    // What Assign and "Remove current role" do
    public void Choose(
        Pawn pawn,
        Precept_Role role
    )
    {
        if (dialog == null)
            RoleChange.Begin(pawn, role, host);
        else if (RoleChange.Set(dialog, openedFor, pawn, role))
            host.Close(false);
    }

    // The role shown last time, if there still is one
    public void SelectAgain(
        Precept_Role role
    )
    {
        if (role != null && roles.Contains(role))
            Selected = role;
    }

    public void Select(
        Precept_Role role
    )
    {
        Selected = role;
        rowsScroll = Vector2.zero;
    }

    public void Draw(
        Rect inRect
    )
    {
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 40f, 34f), "Ordo_RoleThings_Title".Translate());

        var body = new Rect(inRect.x, inRect.y + 42f, inRect.width, inRect.height - 42f);
        if (Selected == null)
        {
            Widgets.Label(body, "Ordo_RoleThings_NoRoles".Translate());
            return;
        }

        DrawRoles(new Rect(body.x, body.y, RolesWidth, body.height));
        DrawCandidates(new Rect(body.x + RolesWidth + 16f, body.y, body.width - RolesWidth - 16f, body.height));
    }

    private void DrawRoles(
        Rect rect
    )
    {
        Widgets.DrawMenuSection(rect);
        var held = openedFor?.Ideo?.GetRole(openedFor);
        if (held != null)
        {
            var button = new Rect(rect.x + 6f, rect.yMax - 36f, rect.width - 12f, 30f);
            if (Widgets.ButtonText(button, $"{"RemoveCurrentRole".Translate()} ({openedFor.LabelShortCap})"))
                Choose(openedFor, null);
            rect.yMax -= 42f;
        }

        var outRect = rect.ContractedBy(4f);
        // Ideoligions have roles of the same kinds, so with more than one each gets a heading
        var ideos = roles.Select(role => role.ideo).Distinct().Count();
        var view = new Rect(0f, 0f, outRect.width - 16f, roles.Count * RoleHeight + (ideos > 1 ? ideos * HeadingHeight : 0f));
        Widgets.BeginScrollView(outRect, ref rolesScroll, view);
        var y = 0f;
        Ideo last = null;
        foreach (var role in roles)
        {
            if (ideos > 1 && role.ideo != last)
            {
                DrawIdeo(new Rect(0f, y, view.width, HeadingHeight), role.ideo);
                y += HeadingHeight;
                last = role.ideo;
            }
            DrawRole(new Rect(0f, y, view.width, RoleHeight), role);
            y += RoleHeight;
        }
        Widgets.EndScrollView();
    }

    private static void DrawIdeo(
        Rect row,
        Ideo ideo
    )
    {
        ideo.DrawIcon(new Rect(row.x + 4f, row.y + 4f, 20f, 20f));
        var label = new Rect(row.x + 30f, row.y, row.width - 30f, row.height);
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, Faint))
            Widgets.Label(label, ideo.name.Truncate(label.width));
        GUI.color = new Color(1f, 1f, 1f, 0.25f);
        Widgets.DrawLineHorizontal(row.x, row.yMax - 1f, row.width);
        GUI.color = Color.white;
    }

    private void DrawRole(
        Rect row,
        Precept_Role role
    )
    {
        if (role == Selected)
            Widgets.DrawHighlightSelected(row);
        else
            Widgets.DrawHighlightIfMouseover(row);

        GUI.color = role.Active ? role.ideo.Color : Color.gray;
        Widgets.DrawTextureFitted(new Rect(row.x + 4f, row.y + 7f, 32f, 32f), role.Icon, 1f);
        GUI.color = Color.white;

        var labelRect = new Rect(row.x + 42f, row.y + 3f, row.width - 42f - 34f, 22f);
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, role.Active ? Color.white : Color.gray))
            Widgets.Label(labelRect, Name(role).Truncate(labelRect.width));

        var holders = role.ChosenPawns().Where(pawn => pawn != null).ToList();
        using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, holders.Count > 0 ? Color.white : Faint))
        {
            var text = holders.Count > 0 ? holders.Select(pawn => pawn.LabelShortCap).ToCommaList() : "Ordo_RoleThings_NobodyHolds".Translate().ToString();
            if (HasOwnName(role))
                text = $"{role.def.LabelCap}: {text}";
            Widgets.Label(new Rect(labelRect.x, row.y + 23f, labelRect.width, 20f), text.Truncate(labelRect.width));
        }

        // How the colonist the window was opened for would do in each role
        var rating = openedFor == null ? null : RoleRanking.For(role).Of(openedFor);
        if (rating is { Blocked: null, Skill: not null })
        {
            var badge = new Rect(row.xMax - 32f, row.y + 12f, 28f, 22f);
            LevelBadge.Draw(badge, rating);
            TooltipHandler.TipRegion(badge, "Ordo_RoleThings_LevelTip".Translate(openedFor.LabelShortCap));
        }

        TooltipHandler.TipRegion(new Rect(row.x, row.y, row.width - 34f, row.height), () => role.GetTip(), role.GetHashCode() ^ 7301);
        if (Widgets.ButtonInvisible(row))
            Select(role);
    }

    // Ideoligions make up their own names for the kinds of role, and the game shows either: always the name first here, with
    // the kind beside it, so a role reads the same everywhere
    public static string Label(
        Precept_Role role
    ) => HasOwnName(role) ? $"{Name(role)} ({role.def.label})" : Name(role);

    private static string Name(
        Precept_Role role
    ) => HasOwnName(role) ? role.LabelCap.ToString() : role.def.LabelCap.ToString();

    private static bool HasOwnName(
        Precept_Role role
    ) => !role.ideo.classicMode && !role.LabelCap.ToString().Equals(role.def.label, System.StringComparison.OrdinalIgnoreCase);

    private void DrawCandidates(
        Rect rect
    )
    {
        var ranking = RoleRanking.For(Selected);
        using (new TextBlock(GameFont.Medium, TextAnchor.MiddleLeft))
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 30f), Label(Selected).Truncate(rect.width));

        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, Faint))
        {
            var ranked = ranking.Skills.Count == 0
                ? "Ordo_RoleThings_RankedByWork".Translate()
                : "Ordo_RoleThings_RankedBySkill".Translate(string.Join("Ordo_RoleThings_SkillOr".Translate(), ranking.Skills.Select(skill => skill.LabelCap)));
            Widgets.Label(new Rect(rect.x, rect.y + 30f, rect.width, 24f), ranked.ToString().Truncate(rect.width));
        }

        var top = 60f;
        if (!Selected.Active)
        {
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColorLibrary.RedReadable))
                Widgets.Label(new Rect(rect.x, rect.y + top, rect.width, 24f), InactiveReason(Selected).Truncate(rect.width));
            top += 28f;
        }

        var outRect = new Rect(rect.x, rect.y + top, rect.width, rect.height - top);
        var view = new Rect(0f, 0f, outRect.width - 16f, ranking.Ratings.Count * RowHeight);
        Widgets.BeginScrollView(outRect, ref rowsScroll, view);
        for (var i = 0; i < ranking.Ratings.Count; i++)
        {
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight);
            if (row.yMax >= rowsScroll.y && row.y <= rowsScroll.y + outRect.height)
                DrawCandidate(row, ranking, ranking.Ratings[i], i);
        }
        Widgets.EndScrollView();
    }

    private static string InactiveReason(
        Precept_Role role
    ) => "InactiveRoleRequiresMoreBelievers".Translate(role.def.activationBelieverCount, role.ideo.memberName, role.ideo.ColonistBelieverCountCached)
        .CapitalizeFirst();

    private void DrawCandidate(
        Rect row,
        RoleRanking ranking,
        RoleRating rating,
        int index
    )
    {
        if (index % 2 == 1)
            Widgets.DrawLightHighlight(row);
        if (rating.Pawn == openedFor)
            Widgets.DrawHighlight(row);
        if (rating.Best)
            Widgets.DrawBoxSolid(new Rect(row.x, row.y + 2f, 3f, row.height - 4f), Gold);

        var able = rating.Blocked == null;
        var portrait = new Rect(row.x + 8f, row.y + 6f, PortraitSize, PortraitSize);
        GUI.color = able ? Color.white : new Color(1f, 1f, 1f, 0.45f);
        GUI.DrawTexture(portrait, PortraitsCache.Get(rating.Pawn, new Vector2(100f, 100f), Rot4.South, new Vector3(0f, 0f, 0.1f), 1.5f));
        GUI.color = Color.white;

        var button = new Rect(row.xMax - ButtonWidth - 6f, row.y + 16f, ButtonWidth, 30f);
        var skills = new Rect(button.x - SkillsWidth - 8f, row.y, SkillsWidth, row.height);
        var text = new Rect(portrait.xMax + 8f, row.y + 5f, skills.x - portrait.xMax - 16f, row.height - 10f);

        using (new TextBlock(GameFont.Small, TextAnchor.UpperLeft, able ? Color.white : Color.gray))
        {
            var name = rating.Pawn.LabelShortCap;
            var width = Mathf.Min(Text.CalcSize(name).x, text.width - 40f);
            Widgets.Label(new Rect(text.x, text.y, width, 24f), name.Truncate(width));
            var mark = rating.Holds ? "Ordo_RoleThings_Holds" : rating.Best ? "Ordo_RoleThings_Best" : null;
            if (mark != null)
            {
                GUI.color = Gold;
                Widgets.Label(new Rect(text.x + width + 8f, text.y, text.width - width - 8f, 24f), mark.Translate());
            }
        }

        DrawDetail(new Rect(text.x, text.y + 22f, text.width, text.height - 22f), rating);
        DrawSkills(skills, ranking, rating);
        DrawAction(button, rating);
    }

    // Under the name: what's against giving them the role, the most serious first
    private static void DrawDetail(
        Rect rect,
        RoleRating rating
    )
    {
        var lines = new List<string>();
        if (rating.Blocked != null)
            lines.Add(rating.Blocked.Colorize(ColorLibrary.RedReadable));
        if (rating.Incapable != null)
            lines.Add("Ordo_RoleThings_Incapable".Translate(rating.Incapable).ToString().Colorize(ColorLibrary.RedReadable));
        if (rating.CurrentRole != null && !rating.Holds)
            lines.Add("Ordo_RoleThings_Now".Translate(Label(rating.CurrentRole)).ToString().Colorize(ColorLibrary.Yellow));
        if (rating.CanAssign && rating.Stops.Count > 0)
            lines.Add("Ordo_RoleThings_Stops".Translate(rating.Stops.Select(work => work.labelShort.ToString()).ToCommaList()).ToString().Colorize(Faint));
        else if (rating.CanAssign)
            lines.Add("Ordo_RoleThings_StopsNothing".Translate().ToString().Colorize(Faint));

        using (new TextBlock(GameFont.Tiny, TextAnchor.UpperLeft))
            Widgets.Label(rect, string.Join("\n", lines.Take(2)));
        if (lines.Count > 0)
            TooltipHandler.TipRegion(rect, string.Join("\n", lines));
    }

    private static void DrawSkills(
        Rect rect,
        RoleRanking ranking,
        RoleRating rating
    )
    {
        var shown = ranking.Skills.Take(2).ToList();
        var height = 24f;
        var y = rect.y + (rect.height - shown.Count * height) / 2f;
        foreach (var skill in shown)
        {
            var record = rating.Pawn.skills.GetSkill(skill);
            if (record == null)
                continue;

            var badge = new Rect(rect.x, y + 1f, 30f, 22f);
            LevelBadge.Draw(badge, record.TotallyDisabled ? null : record.Level, record == rating.Skill && rating.Best);
            if (Passions.Icon(record.passion) is { } icon)
                GUI.DrawTexture(new Rect(badge.xMax + 4f, y + 2f, 20f, 20f), icon);
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, record.TotallyDisabled ? Color.gray : Color.white))
                Widgets.Label(new Rect(badge.xMax + 28f, y, rect.width - 58f, height), skill.LabelCap);
            y += height;
        }
    }

    private void DrawAction(
        Rect button,
        RoleRating rating
    )
    {
        if (rating.Holds)
        {
            if (Widgets.ButtonText(button, "Ordo_RoleThings_Remove".Translate()))
                Choose(rating.Pawn, null);
        }
        else if (rating.CanAssign && Selected.Active && Widgets.ButtonText(button, "Ordo_RoleThings_Assign".Translate()))
        {
            Choose(rating.Pawn, Selected);
        }
    }
}
