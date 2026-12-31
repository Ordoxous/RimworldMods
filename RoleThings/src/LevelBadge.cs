using UnityEngine;
using Verse;

namespace Ordo.RoleThings;

// A skill level as a coloured number on a dark plate, framed in gold on the best candidate
public static class LevelBadge
{
    private static readonly Color Plate = new(0.08f, 0.08f, 0.08f, 0.85f);
    private static readonly Color Gold = new(1f, 0.82f, 0.3f);
    private static readonly Color Low = new(0.95f, 0.45f, 0.4f);
    private static readonly Color Middle = new(0.95f, 0.85f, 0.45f);
    private static readonly Color High = new(0.45f, 0.95f, 0.5f);

    // Red at 0, yellow at 8, green from 14 up
    public static Color ColorOf(
        int level
    ) => level < 8 ? Color.Lerp(Low, Middle, level / 8f) : Color.Lerp(Middle, High, (level - 8) / 6f);

    public static void Draw(
        Rect rect,
        RoleRating rating
    ) => Draw(rect, rating.Skill.TotallyDisabled ? null : rating.Level, rating.Best);

    // Without a level, for someone incapable of the skill, it's a dash
    public static void Draw(
        Rect rect,
        int? level,
        bool best
    )
    {
        Widgets.DrawBoxSolid(rect, Plate);
        if (best)
        {
            GUI.color = Gold;
            Widgets.DrawBox(rect);
            GUI.color = Color.white;
        }

        using (new TextBlock(rect.height < 20f ? GameFont.Tiny : GameFont.Small, TextAnchor.MiddleCenter, level is { } known ? ColorOf(known) : Color.gray))
            Widgets.Label(rect, level?.ToString() ?? "-");
    }
}
