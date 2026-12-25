using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

// Editing one of a policy's values on the manage window's Settings page, with the bill window's own widgets.
// Returns true when the value changed, for the caller to give it to the policy's bills.
public static class PolicyEditors
{
    public static bool Draw(
        Rect rect,
        CraftingPolicy policy,
        PolicyField field,
        Dictionary<PolicyField, string> buffers
    )
    {
        var settings = policy.settings;
        var id = Gen.HashCombineInt(policy.id, 7919 + (int)field);
        switch (field)
        {
            case PolicyField.RepeatMode:
                return Menu(rect, settings.Describe(field), () => DefDatabase<BillRepeatModeDef>.AllDefsListForReading
                    .OrderBy(mode => mode.listOrder)
                    .Select(mode => new FloatMenuOption(mode.LabelCap, () => Set(policy, field, () => settings.repeatMode = mode))));
            case PolicyField.RepeatCount:
                return Number(rect, ref settings.repeatCount, field, buffers);
            case PolicyField.TargetCount:
                return Number(rect, ref settings.targetCount, field, buffers);
            case PolicyField.UnpauseWhenYouHave:
                return Number(rect, ref settings.unpauseWhenYouHave, field, buffers);
            case PolicyField.PersonCounter:
                return Counter(rect, policy);
            case PolicyField.PauseWhenSatisfied:
                return Check(rect, ref settings.pauseWhenSatisfied);
            case PolicyField.CountEquipped:
                return Check(rect, ref settings.includeEquipped);
            case PolicyField.CountTainted:
                return Check(rect, ref settings.includeTainted);
            case PolicyField.CountAway:
                return Check(rect, ref settings.countAway);
            case PolicyField.HitPoints:
                {
                    var before = settings.hpRange;
                    Widgets.FloatRange(rect, id, ref settings.hpRange, 0f, 1f, null, ToStringStyle.PercentZero);
                    return before != settings.hpRange;
                }
            case PolicyField.Quality:
                {
                    var before = settings.qualityRange;
                    Widgets.QualityRange(rect, id, ref settings.qualityRange);
                    return before != settings.qualityRange;
                }
            case PolicyField.SkillRange:
                {
                    var before = settings.allowedSkillRange;
                    Widgets.IntRange(rect, id, ref settings.allowedSkillRange, 0, 20);
                    return before != settings.allowedSkillRange;
                }
            case PolicyField.IngredientRadius:
                {
                    var before = settings.ingredientSearchRadius;
                    var value = Mathf.Min(before, 100f);
                    Widgets.HorizontalSlider(rect, ref value, new FloatRange(3f, 100f), settings.Describe(field), 1f);
                    settings.ingredientSearchRadius = value >= 100f ? Bill.MaxIngredientSearchRadius : value;
                    return before != settings.ingredientSearchRadius;
                }
            case PolicyField.LookIn:
                return Menu(rect, settings.Describe(field), () =>
                    new[] { new FloatMenuOption("IncludeFromAll".Translate(), () => Set(policy, field, () => settings.includeGroup = null)) }
                        .Concat(SlotGroups.AllOnPlayerMaps().Select(group => new FloatMenuOption(
                            "IncludeSpecific".Translate(SlotGroups.Label(group)), () => Set(policy, field, () => settings.includeGroup = group)))));
            case PolicyField.StoreMode:
                return Menu(rect, settings.Describe(field), () => StoreOptions(policy));
            case PolicyField.Worker:
                return Menu(rect, settings.Describe(field), () => WorkerOptions(policy));
            default:
                using (new TextBlock(TextAnchor.MiddleLeft))
                    Widgets.Label(rect, settings.Describe(field));
                return false;
        }
    }

    // A menu's choice lands on a later frame, so it gives the policy's bills the new value itself
    private static void Set(
        CraftingPolicy policy,
        PolicyField field,
        System.Action change
    )
    {
        change();
        CraftingPolicies.Instance?.SetValue(policy, field);
    }

    private static bool Menu(
        Rect rect,
        string label,
        System.Func<IEnumerable<FloatMenuOption>> options
    )
    {
        if (Widgets.ButtonText(rect, label))
            Find.WindowStack.Add(new FloatMenu(options().ToList()));
        return false;
    }

    private static bool Number(
        Rect rect,
        ref int value,
        PolicyField field,
        Dictionary<PolicyField, string> buffers
    )
    {
        var before = value;
        buffers.TryGetValue(field, out var buffer);
        Widgets.TextFieldNumeric(new Rect(rect.x, rect.y + 1f, Mathf.Min(rect.width, 90f), rect.height - 2f), ref value, ref buffer, 0f, 999999f);
        buffers[field] = buffer;
        return before != value;
    }

    private static bool Check(
        Rect rect,
        ref bool value
    )
    {
        var before = value;
        Widgets.Checkbox(new Vector2(rect.x, rect.y + (rect.height - 24f) / 2f), ref value);
        return before != value;
    }

    private static bool Counter(
        Rect rect,
        CraftingPolicy policy
    )
    {
        var label = policy.settings.Describe(PolicyField.PersonCounter);
        var editable = policy.settings.personCounter != null || policy.bills.Any(CraftingPolicies.IsLive);
        if (!editable)
        {
            using (new TextBlock(TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
                Widgets.Label(rect, label);
            TooltipHandler.TipRegion(rect, "Ordo_BillPolicies_CounterNeedsBill".Translate());
            return false;
        }

        if (Widgets.ButtonText(rect, label + "..."))
            CraftingPolicies.Instance?.EditCounter(policy);
        TooltipHandler.TipRegion(rect, "Ordo_BillPolicies_CounterEditTip".Translate());
        return false;
    }

    private static IEnumerable<FloatMenuOption> StoreOptions(
        CraftingPolicy policy
    )
    {
        var settings = policy.settings;
        foreach (var mode in DefDatabase<BillStoreModeDef>.AllDefsListForReading.OrderBy(mode => mode.listOrder))
        {
            if (mode == BillStoreModeDefOf.SpecificStockpile)
                continue;
            yield return new FloatMenuOption(mode.LabelCap, () => Set(policy, PolicyField.StoreMode, () =>
            {
                settings.storeMode = mode;
                settings.storeGroup = null;
            }));
        }

        foreach (var group in SlotGroups.AllOnPlayerMaps())
        {
            yield return new FloatMenuOption(string.Format(BillStoreModeDefOf.SpecificStockpile.LabelCap, SlotGroups.Label(group)), () => Set(policy, PolicyField.StoreMode, () =>
            {
                settings.storeMode = BillStoreModeDefOf.SpecificStockpile;
                settings.storeGroup = group;
            }));
        }
    }

    private static IEnumerable<FloatMenuOption> WorkerOptions(
        CraftingPolicy policy
    )
    {
        var settings = policy.settings;
        FloatMenuOption Option(string label, WorkerKind kind, Pawn pawn = null) => new(label, () => Set(policy, PolicyField.Worker, () =>
        {
            settings.worker = kind;
            settings.pawn = pawn;
        }));

        yield return Option("AnyWorker".Translate(), WorkerKind.Anyone);
        if (ModsConfig.IdeologyActive)
            yield return Option("AnySlave".Translate(), WorkerKind.Slaves);
        if (ModsConfig.BiotechActive)
        {
            yield return Option("AnyMech".Translate(), WorkerKind.Mechs);
            yield return Option("AnyNonMech".Translate(), WorkerKind.NonMechs);
        }

        foreach (var pawn in PawnsFinder.AllMaps_FreeColonists.OrderBy(pawn => pawn.LabelShort))
            yield return Option(pawn.LabelShortCap, WorkerKind.Pawn, pawn);
    }
}
