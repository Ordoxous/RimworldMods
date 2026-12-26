using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>Names a new preset, or renames one. A new one with a name in use replaces that preset, and the button says so.</summary>
public sealed class Dialog_PresetName : Window
{
    private const string FieldName = "Ordo_AllowedThings_PresetName";
    private const int MaxLength = 40;

    private readonly FilterPreset renamed;
    private readonly Action<string> onAccept;
    private string name;
    private bool focused;
    private string countedFor;
    private int followers;

    public override Vector2 InitialSize => new(340f, 175f);

    public Dialog_PresetName(
        FilterPreset renamed,
        string name,
        Action<string> onAccept
    )
    {
        this.renamed = renamed;
        this.name = name;
        this.onAccept = onAccept;
        doCloseX = true;
        closeOnAccept = false;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = true;
    }

    public override void DoWindowContents(
        Rect inRect
    )
    {
        var accept = Event.current.type == EventType.keyDown && Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
        if (accept)
            Event.current.Use();

        using (new TextBlock(GameFont.Medium))
            Widgets.Label(inRect.TopPartPixels(35f), (renamed == null ? "Ordo_AllowedThings_SavePreset" : "Ordo_AllowedThings_RenamePreset").Translate());

        GUI.SetNextControlName(FieldName);
        var typed = Widgets.TextField(new Rect(0f, 45f, inRect.width, 32f), name);
        if (typed.Length <= MaxLength)
            name = typed;
        if (!focused)
        {
            UI.FocusControl(FieldName, this);
            focused = true;
        }

        var trimmed = name.Trim();
        var taken = Presets.Named(trimmed) is { } other && other != renamed;
        var usable = trimmed.Length > 0 && !(taken && renamed != null);
        string label = (taken ? "Ordo_AllowedThings_ReplacePreset" : "OK").Translate();
        if (taken && renamed == null && Followers(trimmed) is var followers && followers > 0)
            label = "Ordo_AllowedThings_ReplaceFollowed".Translate(followers);
        var button = inRect.BottomPartPixels(35f);
        if (taken && renamed != null)
        {
            using (new TextBlock(TextAnchor.MiddleCenter, ColorLibrary.RedReadable))
                Widgets.Label(button, "Ordo_AllowedThings_NameTaken".Translate());
            return;
        }

        if (!(Widgets.ButtonText(button, label, true, true, usable ? Color.white : Color.gray, usable) || accept) || !usable)
            return;
        onAccept(trimmed);
        Close();
    }

    private int Followers(
        string preset
    )
    {
        if (countedFor != preset)
        {
            countedFor = preset;
            followers = Following.Followers(Presets.Named(preset)).Count;
        }

        return followers;
    }
}
