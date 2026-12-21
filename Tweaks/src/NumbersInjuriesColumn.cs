using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// A column for Numbers (<c>Ordo_Numbers_Injuries</c>, in <c>Defs/NumbersInjuries.xml</c>) that lays out a pawn's missing
/// parts and untended injuries in the cell, one chip after another like Numbers' Equipment column, so the whole colony
/// can be read without hovering each pawn's hediff icon. A red chip is a missing part (the highest one missing, so
/// "Left arm" rather than each finger); an orange chip is a body part with injuries that can be tended now, with the
/// count when there are several. Either gets the game's bleeding icon while it bleeds. Hovering a chip lists what's on
/// that part. Clicking one opens a menu: the pawn's health tab, then every surgery the game offers on that part (as the
/// health tab's "Add bill" builds them, through <c>HealthCardUtility.GenerateSurgeryOption</c>, so confirmations,
/// Royalty implant checks and missing ingredients behave the same). Unlike the health tab, a part install whose part
/// isn't on the map is listed, greyed out with what's missing, after the ones that can be ordered, so you can see what
/// would fix it. With MultiFloors, ingredients on any level of the base count. A surgery already queued on the part shows as its icon at the end of the chip, and in the tooltip.
/// Numbers' Health menu is a fixed list (<c>MainTabWindow_Numbers.HealthStats</c>, a private getter), so a postfix adds
/// the column to it. Nothing references Numbers' types: the worker derives from the game's own column worker.
/// </summary>
[StaticConstructorOnStartup]
public static class NumbersInjuriesColumn
{
    public static readonly bool Active = ModsConfig.IsActive("Mehni.Numbers");

    static NumbersInjuriesColumn()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(NumbersInjuriesColumn).Namespace);
        harmony.TryPatch(
            AccessTools.PropertyGetter(AccessTools.TypeByName("Numbers.MainTabWindow_Numbers"), "HealthStats"),
            "Numbers.MainTabWindow_Numbers.HealthStats",
            "the injuries column isn't offered in Numbers' Health menu",
            postfix: new HarmonyMethod(typeof(NumbersInjuriesColumn), nameof(Postfix_HealthStats))
        );
    }

    public static IEnumerable<PawnColumnDef> Postfix_HealthStats(IEnumerable<PawnColumnDef> result)
    {
        var column = TweaksSettings.NumbersInjuriesColumn
            ? DefDatabase<PawnColumnDef>.GetNamedSilentFail("Ordo_Numbers_Injuries")
            : null;
        return column == null ? result : result.Append(column);
    }
}

public class PawnColumnWorker_Injuries : PawnColumnWorker
{
    private const float ChipHeight = 22f;
    private const float ChipGap = 3f;
    private const float ChipPadding = 5f;
    private const float IconSize = 14f;
    private const float MinWidth = 120f;
    // Tending can't happen faster than this matters, and the cell is drawn every frame for every pawn
    private const float RefreshSeconds = 0.5f;

    private static readonly Texture2D BleedingIcon = ContentFinder<Texture2D>.Get("UI/Icons/Medical/Bleeding");
    private static readonly Color MissingColor = new(0.55f, 0.15f, 0.15f);
    private static readonly Color UntendedColor = new(0.7f, 0.4f, 0.1f);

    // The health tab's own builder of a surgery menu option; null if its signature changed, and then only the health
    // tab is offered
    private delegate FloatMenuOption SurgeryOptionMaker(Pawn pawn, Thing thingForMedBills, RecipeDef recipe,
        IEnumerable<ThingDef> missingIngredients, AcceptanceReport report, int index, BodyPartRecord part);

    private static readonly SurgeryOptionMaker GenerateSurgeryOption = MakeSurgeryOptionMaker();

    private static SurgeryOptionMaker MakeSurgeryOptionMaker()
    {
        var method = AccessTools.Method(typeof(HealthCardUtility), "GenerateSurgeryOption",
            [typeof(Pawn), typeof(Thing), typeof(RecipeDef), typeof(IEnumerable<ThingDef>), typeof(AcceptanceReport), typeof(int), typeof(BodyPartRecord)]);
        if (method == null)
        {
            Log.Warning("[Tweaks] Couldn't find HealthCardUtility.GenerateSurgeryOption, so the Numbers injuries column won't offer surgeries.");
            return null;
        }

        return AccessTools.MethodDelegate<SurgeryOptionMaker>(method);
    }

    private class Chip
    {
        public string label;
        public string tip;
        public bool missing;
        public bool bleeding;
        public BodyPartRecord part;
        // The icon of the first surgery queued on the part, or null
        public ThingDef queued;
        public float width;
    }

    private class Entry
    {
        public float time = float.MinValue;
        public readonly List<Chip> chips = [];
        public int missing;
        public int untended;
        public float bleedRate;
    }

    private readonly Dictionary<Pawn, Entry> cache = new();

    public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
    {
        var entry = EntryFor(pawn);
        if (entry.chips.Count == 0)
        {
            return;
        }

        Widgets.BeginGroup(rect);
        var font = Text.Font;
        var anchor = Text.Anchor;
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        var x = 0f;
        var y = Mathf.Round((rect.height - ChipHeight) / 2f);
        foreach (var chip in entry.chips)
        {
            var chipRect = new Rect(x, y, chip.width, ChipHeight);
            DrawChip(chipRect, chip);
            TooltipHandler.TipRegion(chipRect, chip.tip);
            if (Widgets.ButtonInvisible(chipRect))
            {
                OpenMenu(pawn, chip);
            }

            x += chip.width + ChipGap;
        }

        Text.Font = font;
        Text.Anchor = anchor;
        Widgets.EndGroup();
    }

    private static void DrawChip(Rect rect, Chip chip)
    {
        var color = chip.missing ? MissingColor : UntendedColor;
        Widgets.DrawBoxSolid(rect, color with { a = 0.45f });
        Widgets.DrawBoxSolidWithOutline(rect, Color.clear, color);
        if (Mouse.IsOver(rect))
        {
            Widgets.DrawHighlight(rect);
        }

        var x = rect.x + ChipPadding;
        if (chip.bleeding)
        {
            GUI.DrawTexture(new Rect(x, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize), BleedingIcon);
            x += IconSize + 2f;
        }

        var labelEnd = rect.xMax;
        if (chip.queued != null)
        {
            labelEnd -= IconSize + 2f;
            Widgets.DefIcon(new Rect(labelEnd, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize), chip.queued);
        }

        Widgets.Label(new Rect(x, rect.y, labelEnd - x, rect.height), chip.label);
    }

    private static void OpenMenu(Pawn pawn, Chip chip)
    {
        var options = new List<FloatMenuOption>
        {
            new("Ordo_Tweaks_NumbersInjuries_OpenHealthTab".Translate(), () => OpenHealthTab(pawn)),
        };
        if (chip.part != null && GenerateSurgeryOption != null && AllowsOperations(pawn))
        {
            var surgeries = SurgeryOptions(pawn, chip.part);
            options.AddRange(surgeries.Count > 0
                ? surgeries
                : [new FloatMenuOption("Ordo_Tweaks_NumbersInjuries_NoSurgery".Translate(), null)]);
        }

        Find.WindowStack.Add(new FloatMenu(options, chip.part?.LabelCap));
    }

    // The surgeries the health tab's "Add bill" lists for this part, with part installs whose part is missing from the map
    // too (the tab hides those), and ones that can be ordered first
    private static List<FloatMenuOption> SurgeryOptions(Pawn pawn, BodyPartRecord part)
    {
        var available = new List<FloatMenuOption>();
        var unavailable = new List<FloatMenuOption>();
        var index = 0;
        var map = pawn.MapHeld;
        List<Map> levels = map == null ? [null] : ToolsLevels.Stack(map);
        foreach (var recipe in pawn.def.AllRecipes)
        {
            if (!recipe.targetsBodyPart || !recipe.AvailableNow)
                continue;

            var report = recipe.Worker.AvailableReport(pawn);
            if (!report.Accepted && report.Reason.NullOrEmpty())
                continue;

            var target = TargetFor(pawn, recipe, part);
            if (target == null)
                continue;

            var missing = MissingIngredients(recipe, levels);
            if (missing.Any(def => def.IsDrug) || (missing.Count > 0 && recipe.dontShowIfAnyIngredientMissing && !missing.Any(def => def.isTechHediff)))
                continue;

            var option = GenerateSurgeryOption(pawn, pawn, recipe, missing, report, index++, target);
            (option.Disabled ? unavailable : available).Add(option);
        }

        available.AddRange(unavailable);
        return available;
    }

    // The ingredients the recipe lacks: with MultiFloors, each level of the base is its own map and doctors fetch from
    // any of them, so only what no level has is missing
    private static List<ThingDef> MissingIngredients(RecipeDef recipe, List<Map> levels)
    {
        var missing = recipe.PotentiallyMissingIngredients(null, levels[0]).ToList();
        for (var i = 1; i < levels.Count && missing.Count > 0; i++)
        {
            var onLevel = recipe.PotentiallyMissingIngredients(null, levels[i]).ToHashSet();
            missing.RemoveAll(def => !onLevel.Contains(def));
        }

        return missing;
    }

    // The part a surgery would be done on for this chip: the part itself, or for a replacement part (one adding a
    // Hediff_AddedPart, which replaces everything below it) the nearest part above it it installs on, since arms and legs
    // are replaced at the shoulder and the leg, not at the arm or hand. Null if the recipe can't help this part
    private static BodyPartRecord TargetFor(Pawn pawn, RecipeDef recipe, BodyPartRecord part)
    {
        var parts = recipe.Worker.GetPartsToApplyOn(pawn, recipe).ToList();
        if (parts.Contains(part))
            return recipe.AvailableOnNow(pawn, part) ? part : null;

        if (!IsReplacement(recipe))
            return null;

        // Not up to the body's root (the torso), which no replacement part installs on
        for (var ancestor = part.parent; ancestor?.parent != null; ancestor = ancestor.parent)
        {
            if (parts.Contains(ancestor))
                return recipe.AvailableOnNow(pawn, ancestor) ? ancestor : null;
        }

        return null;
    }

    private static bool IsReplacement(RecipeDef recipe) =>
        recipe.addsHediff != null && typeof(Hediff_AddedPart).IsAssignableFrom(recipe.addsHediff.hediffClass);

    // Whether a bill's surgery is done on this part, or replaces it from a part above
    private static bool BillCovers(Bill_Medical bill, BodyPartRecord part)
    {
        if (bill.Part == null)
            return false;
        if (bill.Part == part)
            return true;
        if (!IsReplacement(bill.recipe))
            return false;
        for (var ancestor = part.parent; ancestor != null; ancestor = ancestor.parent)
        {
            if (ancestor == bill.Part)
                return true;
        }

        return false;
    }

    // As ITab_Pawn_Health.ShouldAllowOperations, for a pawn rather than the selected thing
    private static bool AllowsOperations(Pawn pawn)
    {
        if (pawn.Dead || pawn.BillStack == null || !pawn.def.AllRecipes.Any(recipe => recipe.AvailableNow && recipe.AvailableOnNow(pawn)))
            return false;
        if (pawn.IsMutant && !pawn.mutant.Def.entitledToMedicalCare)
            return false;
        if (pawn.Faction == Faction.OfPlayer)
            return true;
        if (pawn.IsPrisonerOfColony || (pawn.HostFaction == Faction.OfPlayer && !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving)))
            return true;
        if (pawn.RaceProps.IsFlesh && pawn.Faction != null && pawn.Faction.HostileTo(Faction.OfPlayer))
            return false;
        return !pawn.RaceProps.Humanlike && pawn.Downed;
    }

    private static void OpenHealthTab(Pawn pawn)
    {
        CameraJumper.TryJumpAndSelect(pawn);
        if (Find.Selector.IsSelected(pawn))
        {
            InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Health));
        }
    }

    private Entry EntryFor(Pawn pawn)
    {
        if (!cache.TryGetValue(pawn, out var entry))
        {
            cache[pawn] = entry = new Entry();
        }

        if (Time.realtimeSinceStartup - entry.time >= RefreshSeconds)
        {
            Rebuild(pawn, entry);
            entry.time = Time.realtimeSinceStartup;
        }

        return entry;
    }

    private static void Rebuild(Pawn pawn, Entry entry)
    {
        entry.chips.Clear();
        entry.missing = 0;
        entry.untended = 0;
        entry.bleedRate = 0f;
        var hediffSet = pawn.health?.hediffSet;
        if (hediffSet == null)
        {
            return;
        }

        var font = Text.Font;
        Text.Font = GameFont.Tiny;

        foreach (var missing in hediffSet.GetMissingPartsCommonAncestors().OrderByDescending(h => ListPriority(h.Part)))
        {
            var untended = missing.TendableNow(ignoreTimer: true);
            var bleeding = missing.Bleeding;
            var tip = new StringBuilder("Ordo_Tweaks_NumbersInjuries_Missing".Translate(missing.Part.LabelCap));
            if (untended)
            {
                tip.Append("\n").Append("Ordo_Tweaks_NumbersInjuries_NeedsTending".Translate());
            }

            AddBleedRate(tip, missing.BleedRate);
            entry.chips.Add(MakeChip(pawn, missing.Part, missing.Part.LabelCap, tip, missing: true, bleeding));
            entry.missing++;
            entry.bleedRate += missing.BleedRate;
        }

        var injuries = hediffSet.hediffs
            .Where(h => h is Hediff_Injury && h.TendableNow(ignoreTimer: true))
            .GroupBy(h => h.Part)
            .OrderByDescending(group => ListPriority(group.Key));
        foreach (var group in injuries)
        {
            var count = group.Count();
            var bleedRate = group.Sum(h => h.BleedRate);
            var partLabel = group.Key?.LabelCap ?? "WholeBody".Translate().CapitalizeFirst().ToString();
            var tip = new StringBuilder("Ordo_Tweaks_NumbersInjuries_Untended".Translate(partLabel));
            foreach (var kind in group.GroupBy(h => h.UIGroupKey))
            {
                var kindCount = kind.Count();
                tip.Append("\n  ").Append(kind.First().LabelCap);
                if (kindCount > 1)
                {
                    tip.Append(" x").Append(kindCount);
                }
            }

            AddBleedRate(tip, bleedRate);
            var label = count > 1 ? $"{partLabel} ×{count}" : partLabel;
            entry.chips.Add(MakeChip(pawn, group.Key, label, tip, missing: false, bleedRate > 0f));
            entry.untended += count;
            entry.bleedRate += bleedRate;
        }

        Text.Font = font;
    }

    private static void AddBleedRate(StringBuilder tip, float bleedRate)
    {
        if (bleedRate > 0f)
        {
            tip.Append("\n").Append("BleedingRate".Translate()).Append(": ").Append(bleedRate.ToStringPercent()).Append("/")
                .Append("LetterDay".Translate());
        }
    }

    private static Chip MakeChip(Pawn pawn, BodyPartRecord part, string label, StringBuilder tip, bool missing, bool bleeding)
    {
        ThingDef queued = null;
        if (part != null && pawn.BillStack != null)
        {
            foreach (var bill in pawn.BillStack.Bills)
            {
                if (bill is Bill_Medical medical && BillCovers(medical, part))
                {
                    tip.Append("\n").Append("Ordo_Tweaks_NumbersInjuries_Queued".Translate(bill.LabelCap));
                    queued ??= bill.recipe.UIIconThing ?? ThingDefOf.MedicineIndustrial;
                }
            }
        }

        tip.Append("\n\n").Append("Ordo_Tweaks_NumbersInjuries_ClickTip".Translate());
        return new Chip
        {
            label = label,
            tip = tip.ToString(),
            missing = missing,
            bleeding = bleeding,
            part = part,
            queued = queued,
            width = Mathf.Ceil(Text.CalcSize(label).x) + ChipPadding * 2f + (bleeding ? IconSize + 2f : 0f) + (queued != null ? IconSize + 2f : 0f),
        };
    }

    // The order the game's health tab lists parts in: outside before inside, bigger before smaller
    private static float ListPriority(BodyPartRecord part) =>
        part == null ? 9999999f : (int)part.height * 10000 + part.coverageAbsWithChildren;

    private float WidthFor(Pawn pawn)
    {
        var chips = EntryFor(pawn).chips;
        return chips.Count == 0 ? 0f : chips.Sum(chip => chip.width) + ChipGap * (chips.Count - 1);
    }

    public override int GetMinWidth(PawnTable table)
    {
        var widest = table.PawnsListForReading.Count == 0 ? 0f : table.PawnsListForReading.Max(WidthFor);
        return Mathf.Max(base.GetMinWidth(table), Mathf.CeilToInt(Mathf.Max(widest, MinWidth)) + 4);
    }

    public override int GetOptimalWidth(PawnTable table) => GetMinWidth(table);

    public override int Compare(Pawn a, Pawn b)
    {
        var ea = EntryFor(a);
        var eb = EntryFor(b);
        var result = ea.bleedRate.CompareTo(eb.bleedRate);
        if (result == 0)
            result = ea.untended.CompareTo(eb.untended);
        if (result == 0)
            result = ea.missing.CompareTo(eb.missing);
        return result;
    }
}
