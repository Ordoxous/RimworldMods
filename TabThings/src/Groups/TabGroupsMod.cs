using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.TabGroups;

// Keeps the namespace and class name it had in Tab Groups, which its settings file has
public class TabGroupsSettings : ModSettings
{
    // Off, every button is on the bar. What the player moved is kept.
    public bool groups = true;

    // Buttons the player moved, by defName: the group's defName, or "" for on the bar. Buttons not here use the defaults.
    public Dictionary<string, string> assignments = new();

    public override void ExposeData()
    {
        Scribe_Values.Look(ref groups, "groups", true);
        Scribe_Collections.Look(ref assignments, "assignments", LookMode.Value, LookMode.Value);
        assignments ??= new Dictionary<string, string>();
    }
}

// The mod's one settings entry: only the groups have settings. The Survey tab's choices are saved with the game.
public class TabGroupsMod : Mod
{
    public const string HarmonyId = "Ordo.TabThings";

    public static TabGroupsSettings Settings;
    private Vector2 scroll;

    public TabGroupsMod(
        ModContentPack content
    ) : base(content)
    {
        OldSettings.Bring(content, "TabGroups", nameof(TabGroupsMod));
        Settings = GetSettings<TabGroupsSettings>();
    }

    public override string SettingsCategory() => "Tab Things";

    public static void SetGroups(
        bool on
    )
    {
        Settings.groups = on;
        Settings.Write();
        TabGroups.Rebuild();
    }

    // Moves a button into a group, or onto the bar with null. Choosing its default forgets the choice. Saved at once,
    // rather than only when the settings window closes, so a crash or a quit with it open doesn't lose it.
    public static void Assign(
        MainButtonDef button,
        MainButtonDef group
    )
    {
        if (TabGroups.DefaultGroupOf(button) == group)
            Settings.assignments.Remove(button.defName);
        else
            Settings.assignments[button.defName] = group?.defName ?? "";
        Settings.Write();
        TabGroups.Rebuild();
    }

    // A layout as text, to move it between profiles or players: a prefix, then the moved buttons as defName=group,
    // ";"-separated, with an empty group for one moved onto the bar. Only the changes from the defaults, as saved.
    private const string LayoutPrefix = "TabGroups1:";

    public static string ExportLayout() =>
        LayoutPrefix + string.Join(";", Settings.assignments.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"));

    // Reads a layout made by ExportLayout, with whitespace around it allowed. Buttons and groups that aren't loaded are
    // kept, as the saved settings keep them, so a layout made with more mods still applies to the ones there are.
    public static bool TryParseLayout(
        string text,
        out Dictionary<string, string> assignments
    )
    {
        assignments = null;
        text = text?.Trim();
        if (text == null || !text.StartsWith(LayoutPrefix))
            return false;

        var parsed = new Dictionary<string, string>();
        var body = text.Substring(LayoutPrefix.Length);
        foreach (var entry in body.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split('=');
            if (parts.Length != 2 || parts[0].Trim().Length == 0)
                return false;
            parsed[parts[0].Trim()] = parts[1].Trim();
        }

        assignments = parsed;
        return true;
    }

    // Replaces the layout with the pasted one, saved at once
    public static bool ImportLayout(
        string text
    )
    {
        if (!TryParseLayout(text, out var assignments))
            return false;
        Settings.assignments = assignments;
        Settings.Write();
        TabGroups.Rebuild();
        return true;
    }

    public override void DoSettingsWindowContents(
        Rect inRect
    )
    {
        var top = new Listing_Standard();
        top.Begin(inRect);
        var on = Settings.groups;
        top.CheckboxLabeled("Ordo_TabGroups_Groups".Translate(), ref on, "Ordo_TabGroups_GroupsTip".Translate());
        if (on != Settings.groups)
            SetGroups(on);
        if (!on)
        {
            top.End();
            return;
        }

        top.Gap();
        top.Label("Ordo_TabGroups_Assignments".Translate());
        var buttonRow = top.GetRect(30f);
        var buttonWidth = (buttonRow.width - 20f) / 3f;
        if (Widgets.ButtonText(new Rect(buttonRow.x, buttonRow.y, buttonWidth, buttonRow.height), "Ordo_TabGroups_Reset".Translate()))
        {
            Settings.assignments.Clear();
            Settings.Write();
            TabGroups.Rebuild();
        }
        if (Widgets.ButtonText(new Rect(buttonRow.x + buttonWidth + 10f, buttonRow.y, buttonWidth, buttonRow.height), "Ordo_TabGroups_CopyLayout".Translate()))
        {
            GUIUtility.systemCopyBuffer = ExportLayout();
            Messages.Message("Ordo_TabGroups_Copied".Translate(Settings.assignments.Count), MessageTypeDefOf.NeutralEvent, false);
        }
        if (Widgets.ButtonText(new Rect(buttonRow.x + 2f * (buttonWidth + 10f), buttonRow.y, buttonWidth, buttonRow.height), "Ordo_TabGroups_PasteLayout".Translate()))
        {
            if (ImportLayout(GUIUtility.systemCopyBuffer))
                Messages.Message("Ordo_TabGroups_Pasted".Translate(Settings.assignments.Count), MessageTypeDefOf.NeutralEvent, false);
            else
                Messages.Message("Ordo_TabGroups_PasteFailed".Translate(), MessageTypeDefOf.RejectInput, false);
        }
        top.Gap(6f);
        var used = top.CurHeight;
        top.End();

        const float rowHeight = 30f;
        var buttons = TabGroups.Groupable.ToList();
        var outRect = new Rect(inRect.x, inRect.y + used, inRect.width, inRect.height - used);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, buttons.Count * rowHeight);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        for (var i = 0; i < buttons.Count; i++)
        {
            var button = buttons[i];
            var row = new Rect(0f, i * rowHeight, viewRect.width, rowHeight);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);
            if (button.Icon != null)
                GUI.DrawTexture(new Rect(row.x + 2f, row.y + 3f, 24f, 24f), button.Icon);

            Text.Anchor = TextAnchor.MiddleLeft;
            var source = button.modContentPack?.Name ?? "";
            Widgets.Label(new Rect(row.x + 32f, row.y, row.width * 0.6f - 32f, row.height),
                $"{button.LabelCap} <color=#999999>({button.defName}, {source})</color>");
            Text.Anchor = TextAnchor.UpperLeft;

            var group = TabGroups.GroupFor(button);
            var choice = group?.LabelCap.ToString() ?? "Ordo_TabGroups_None".Translate().ToString();
            if (Settings.assignments.ContainsKey(button.defName))
                choice += $" ({"Ordo_TabGroups_Changed".Translate()})";
            if (Widgets.ButtonText(new Rect(row.x + row.width * 0.6f, row.y + 2f, row.width * 0.4f, rowHeight - 4f), choice))
            {
                var options = new List<FloatMenuOption> { new("Ordo_TabGroups_None".Translate(), () => Assign(button, null)) };
                options.AddRange(TabGroups.Groups.Select(g => new FloatMenuOption(g.LabelCap, () => Assign(button, g))));
                Find.WindowStack.Add(new FloatMenu(options));
            }
        }
        Widgets.EndScrollView();
    }
}
