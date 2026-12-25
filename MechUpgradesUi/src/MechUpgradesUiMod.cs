using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Verse;

namespace Ordo.MechUpgradesUi;

public class MechUpgradesUiSettings : ModSettings
{
    private const bool DefaultUseDefaultPolicyForUnassigned = false;
    private const bool DefaultShowDialogOnManualInsert = true;
    private const float DefaultPolicyCheckIntervalHours = 3f;
    private const bool DefaultShowNotInStockAlert = true;
    private const bool DefaultShowBlockedAlert = true;

    public bool UseDefaultPolicyForUnassigned = DefaultUseDefaultPolicyForUnassigned;
    public bool ShowDialogOnManualInsert = DefaultShowDialogOnManualInsert;
    public float PolicyCheckIntervalHours = DefaultPolicyCheckIntervalHours;
    public bool ShowNotInStockAlert = DefaultShowNotInStockAlert;
    public bool ShowBlockedAlert = DefaultShowBlockedAlert;
    public bool StartWithLibrary = true;

    /// <summary>The policy library: one policy per entry, as <see cref="PolicySharing.ExportOne"/> writes it.</summary>
    public List<string> Library = [];

    public override void ExposeData()
    {
        Scribe_Values.Look(ref StartWithLibrary, nameof(StartWithLibrary), true);
        Scribe_Collections.Look(ref Library, nameof(Library), LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            Library ??= [];

        // Kept explicit so it follows the constant if that changes
        // ReSharper disable once RedundantArgumentDefaultValue
        Scribe_Values.Look(ref UseDefaultPolicyForUnassigned, nameof(UseDefaultPolicyForUnassigned), DefaultUseDefaultPolicyForUnassigned);
        Scribe_Values.Look(ref ShowDialogOnManualInsert, nameof(ShowDialogOnManualInsert), DefaultShowDialogOnManualInsert);
        Scribe_Values.Look(ref PolicyCheckIntervalHours, nameof(PolicyCheckIntervalHours), DefaultPolicyCheckIntervalHours);
        Scribe_Values.Look(ref ShowNotInStockAlert, nameof(ShowNotInStockAlert), DefaultShowNotInStockAlert);
        Scribe_Values.Look(ref ShowBlockedAlert, nameof(ShowBlockedAlert), DefaultShowBlockedAlert);
        base.ExposeData();
    }
}

public class MechUpgradesUiMod : Mod
{
    public static MechUpgradesUiSettings Settings { get; private set; }

    public static MechUpgradesUiMod Instance { get; private set; }

    private Vector2 _libraryScroll;

    public MechUpgradesUiMod(ModContentPack content) : base(content)
    {
        Instance = this;
        Settings = GetSettings<MechUpgradesUiSettings>();
    }

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);

        // Turning this on can strip upgrades from every mech without a policy, so it asks first
        var useDefault = Settings.UseDefaultPolicyForUnassigned;
        listing.CheckboxLabeled(
            "MU_Upgrades_Ui_Settings_UseDefault".Translate(),
            ref useDefault,
            "MU_Upgrades_Ui_Settings_UseDefault_Tip".Translate()
        );
        if (useDefault && !Settings.UseDefaultPolicyForUnassigned)
        {
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                UseDefaultConfirmation(),
                () => Settings.UseDefaultPolicyForUnassigned = true,
                destructive: true
            ));
        }
        else
        {
            Settings.UseDefaultPolicyForUnassigned = useDefault;
        }

        listing.CheckboxLabeled(
            "MU_Upgrades_Ui_Settings_ManualDialog".Translate(),
            ref Settings.ShowDialogOnManualInsert,
            "MU_Upgrades_Ui_Settings_ManualDialog_Tip".Translate()
        );

        listing.Gap();
        Settings.PolicyCheckIntervalHours = listing.SliderLabeled(
            "MU_Upgrades_Ui_Settings_Interval".Translate(Settings.PolicyCheckIntervalHours.ToString("0.#", CultureInfo.CurrentCulture)),
            Settings.PolicyCheckIntervalHours,
            1f,
            24f,
            tooltip: "MU_Upgrades_Ui_Settings_Interval_Tip".Translate()
        );
        Settings.PolicyCheckIntervalHours = GenMath.RoundTo(Settings.PolicyCheckIntervalHours, 0.5f);

        listing.Gap();
        listing.CheckboxLabeled(
            "MU_Upgrades_Ui_Settings_NotInStockAlert".Translate(),
            ref Settings.ShowNotInStockAlert,
            "MU_Upgrades_Ui_Settings_NotInStockAlert_Tip".Translate()
        );
        listing.CheckboxLabeled(
            "MU_Upgrades_Ui_Settings_BlockedAlert".Translate(),
            ref Settings.ShowBlockedAlert,
            "MU_Upgrades_Ui_Settings_BlockedAlert_Tip".Translate()
        );

        listing.GapLine();
        listing.Label("MU_Upgrades_Ui_Library_Heading".Translate(PolicyLibrary.Count), tooltip: "MU_Upgrades_Ui_Library_Heading_Tip".Translate());
        listing.CheckboxLabeled(
            "MU_Upgrades_Ui_Settings_StartWithLibrary".Translate(),
            ref Settings.StartWithLibrary,
            "MU_Upgrades_Ui_Settings_StartWithLibrary_Tip".Translate()
        );
        var listTop = listing.CurHeight;
        listing.End();

        DoLibraryList(inRect with { yMin = inRect.y + listTop + 4f });

        base.DoSettingsWindowContents(inRect);
    }

    // The library's entries in order, each with its type defaults, up and down buttons and a delete button
    private void DoLibraryList(Rect rect)
    {
        const float rowHeight = 28f;
        var entries = PolicyLibrary.Entries;
        if (entries.Count == 0)
        {
            using (new TextBlock(GameFont.Small, TextAnchor.UpperLeft, Color.gray))
            {
                Widgets.Label(rect, "MU_Upgrades_Ui_Library_Empty".Translate());
            }

            return;
        }

        var view = new Rect(0f, 0f, rect.width - 16f, entries.Count * rowHeight);
        Widgets.BeginScrollView(rect, ref _libraryScroll, view);
        for (var i = 0; i < entries.Count; i++)
        {
            var row = new Rect(0f, i * rowHeight, view.width, rowHeight);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            var label = PolicySharing.LabelOf(entries[i]);
            var policy = PolicySharing.TryParseOne(entries[i], null);
            var text = i == 0 ? "MU_Upgrades_Ui_Library_First".Translate(label).ToString() : label;
            if (policy is { DefaultFor.Count: > 0 })
                text += "  " + "MU_Upgrades_Ui_Policy_TypeDefaultFor".Translate(policy.DefaultFor.Select(d => d.LabelCap.ToString()).ToCommaList()).Colorize(Color.gray);

            var buttons = row with { xMin = row.xMax - 3 * (rowHeight + 2f) };
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft))
            {
                Widgets.LabelEllipses(row with { xMin = row.x + 4f, xMax = buttons.x - 4f }, text);
            }

            var up = new Rect(buttons.x, row.y + 2f, 24f, 24f);
            var down = up with { x = up.xMax + 6f };
            var delete = down with { x = down.xMax + 6f };
            if (i > 0 && Widgets.ButtonImage(up, TexButton.ReorderUp))
                PolicyLibrary.Move(i, -1);
            if (i < entries.Count - 1 && Widgets.ButtonImage(down, TexButton.ReorderDown))
                PolicyLibrary.Move(i, 1);
            if (Widgets.ButtonImage(delete, TexButton.Delete))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "MU_Upgrades_Ui_Library_Remove_Confirm".Translate(label),
                    () => PolicyLibrary.Remove(label),
                    destructive: true
                ));
            }

            TooltipHandler.TipRegionByKey(delete, "MU_Upgrades_Ui_Library_Remove");
        }

        Widgets.EndScrollView();
    }

    /// <summary>The warning before mechs without a policy start following the default one, with what it would cost in a game.</summary>
    public static string UseDefaultConfirmation()
    {
        string text = "MU_Upgrades_Ui_Settings_UseDefault_Confirm".Translate();
        if (Current.ProgramState != ProgramState.Playing)
            return text;

        // Mechs with a type default don't follow the default policy
        var database = Find.World.GetComponent<WorldComponent_UpgradeDatabase>();
        var policy = database.DefaultPolicy();
        var losing = LosingUpgrades(
            policy,
            CompUpgradableMechWithPolicy.PlayerMechs().Where(c => c.CurrentUpgradePolicy == null && database.TypeDefault(c.Mech.def) == null)
        );
        return losing.Count == 0
            ? $"{text}\n\n{"MU_Upgrades_Ui_Settings_UseDefault_Confirm_None".Translate(policy.label)}"
            : $"{text}\n\n{"MU_Upgrades_Ui_Settings_UseDefault_Confirm_Losing".Translate(policy.label, losing.ToCommaList())}";
    }

    /// <summary>The names of the mechs that have upgrades a policy doesn't allow, which following it would remove.</summary>
    public static List<string> LosingUpgrades(UpgradePolicy policy, IEnumerable<CompUpgradableMechWithPolicy> mechs) =>
        mechs
            .Where(c => c.EffectiveUpgradePolicy != policy && c.upgrades.Any(u => !policy.Filter.Allows(u.def.linkedThingDef)))
            .Select(c => c.Mech.LabelShort)
            .ToList();

    public override string SettingsCategory() => "Mech Upgrade Policies";
}
