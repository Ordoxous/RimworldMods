using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Ordo.Tweaks;

/// <summary>
/// Weapon policies, apart from apparel policies. Auto Arm adds a Weapons category to every apparel policy's filter and reads
/// the weapons a pawn may use from <c>pawn.outfits.CurrentApparelPolicy</c>. With the setting on, every Auto Arm method that
/// reads that property (scoring, the weapon cache, the pickup and enforcement jobs, its status window) is transpiled to read
/// the pawn's weapon policy instead, and Auto Arm's Weapons category is left out of the apparel policy dialog.
///
/// A weapon policy is a <see cref="WeaponPolicy"/>, a subclass of <see cref="ApparelPolicy"/>, so Auto Arm's code takes it
/// as it is. Its ids start at <see cref="GameComponent_WeaponPolicies.FirstId"/>, as Auto Arm caches filter answers by policy
/// id and an apparel policy's id must not hit a weapon policy's entries. The policies live in
/// <see cref="GameComponent_WeaponPolicies"/>; each pawn's is kept beside its outfit tracker and saved in it.
///
/// The first time the policies are needed (a save loaded or the setting turned on), each apparel policy gets a weapon policy
/// of the same name with its weapon allowances, quality and hit points, and each pawn the one copied from its apparel
/// policy, so nothing changes until the player changes it.
/// </summary>
[StaticConstructorOnStartup]
public static class WeaponPolicies
{
    public static readonly bool Active = AutoArmForced.Active;

    private const string AutoArmCellPatch = "AutoArm.Patches.PawnColumnWorker_Outfit_DoCell_Patch";

    private static readonly ConditionalWeakTable<Pawn_OutfitTracker, Assignment> Assignments = new();

    private static readonly MethodInfo CurrentApparelPolicyGetter =
        AccessTools.PropertyGetter(typeof(Pawn_OutfitTracker), nameof(Pawn_OutfitTracker.CurrentApparelPolicy));

    private static readonly Action<ApparelPolicy> OnOutfitFilterChanged;
    private static readonly Func<Pawn, bool> SomethingIsForced;
    private static readonly Action<Pawn> ClearForced;
    private static readonly Func<Pawn, ThingWithComps, bool> IsForced;

    private class Assignment
    {
        public WeaponPolicy policy;
    }

    static WeaponPolicies()
    {
        if (!Active)
        {
            return;
        }

        OnOutfitFilterChanged = Delegate<Action<ApparelPolicy>>("AutoArm.Caching.WeaponCache:OnOutfitFilterChanged");
        SomethingIsForced = Delegate<Func<Pawn, bool>>("AutoArm.ForcedWeapons:SomethingIsForced");
        ClearForced = Delegate<Action<Pawn>>("AutoArm.ForcedWeapons:ClearForced");
        IsForced = Delegate<Func<Pawn, ThingWithComps, bool>>("AutoArm.ForcedWeapons:IsForced");

        var harmony = new Harmony(typeof(WeaponPolicies).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(Pawn_OutfitTracker), nameof(Pawn_OutfitTracker.ExposeData)),
            "Pawn_OutfitTracker.ExposeData",
            "pawns' weapon policies aren't saved",
            postfix: new HarmonyMethod(Postfix_ExposeData)
        );
        harmony.TryPatch(
            AccessTools.Method(AutoArmCellPatch + ":Prefix"),
            "Auto Arm's PawnColumnWorker_Outfit_DoCell_Patch.Prefix",
            "Auto Arm's clear button for forced weapons stays in the apparel policy cell",
            prefix: new HarmonyMethod(Prefix_AutoArmOutfitCell)
        );
        harmony.TryPatch(
            AccessTools.Method("AutoArm.UI.ApparelWeaponsIntegration:ListCategoryChildren_Postfix"),
            "Auto Arm's ApparelWeaponsIntegration.ListCategoryChildren_Postfix",
            "apparel policies still list weapons, which then do nothing",
            prefix: new HarmonyMethod(Prefix_SkipWhenSplit)
        );

        var transpiler = new HarmonyMethod(Transpiler_ReadWeaponPolicy);
        var patched = 0;
        foreach (var method in AutoArmMethodsReadingApparelPolicy())
        {
            if (harmony.TryPatch(method, $"Auto Arm's {method.DeclaringType?.FullName}.{method.Name}",
                    "Auto Arm reads that pawn's apparel policy for weapons there", transpiler: transpiler))
            {
                patched++;
            }
        }

        if (patched == 0)
        {
            Log.Warning("[Tweaks] Found no Auto Arm method reading apparel policies, so weapon policies do nothing.");
        }
    }

    public static bool Enabled => Active && TweaksSettings.SplitWeaponPolicies;

    /// <summary>
    /// What Auto Arm reads in place of <c>CurrentApparelPolicy</c>: the pawn's weapon policy with the setting on, else its
    /// apparel policy. Null when vanilla's is (mutants without apparel or policies).
    /// </summary>
    public static ApparelPolicy ForWeapons(Pawn_OutfitTracker outfits)
    {
        var apparel = outfits.CurrentApparelPolicy;
        if (apparel == null || !Enabled)
        {
            return apparel;
        }

        return Get(outfits) ?? apparel;
    }

    /// <summary>The pawn's weapon policy, the default one if it has none. Null outside a game.</summary>
    public static WeaponPolicy Get(Pawn_OutfitTracker outfits)
    {
        var database = GameComponent_WeaponPolicies.Instance;
        if (database == null)
        {
            return null;
        }

        var assignment = Assignments.GetOrCreateValue(outfits);
        return assignment.policy ??= database.DefaultPolicy();
    }

    public static void Set(Pawn_OutfitTracker outfits, WeaponPolicy policy) => Assignments.GetOrCreateValue(outfits).policy = policy;

    // Every pawn given policy now has none, so falls back to the default
    public static void Unassign(WeaponPolicy policy)
    {
        foreach (var (_, assignment) in Assignments)
        {
            if (assignment.policy == policy)
            {
                assignment.policy = null;
            }
        }
    }

    public static bool IsAssigned(WeaponPolicy policy, out Pawn pawn)
    {
        foreach (var other in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
        {
            if (other.outfits != null && Assignments.TryGetValue(other.outfits, out var assignment) && assignment.policy == policy)
            {
                pawn = other;
                return true;
            }
        }

        pawn = null;
        return false;
    }

    /// <summary>Auto Arm drops its cached filter answers for the policy and looks at its pawns' weapons again.</summary>
    public static void NotifyFilterChanged(ApparelPolicy policy) => OnOutfitFilterChanged?.Invoke(policy);

    public static bool AnyWeaponForced(Pawn pawn) => SomethingIsForced != null && SomethingIsForced(pawn);

    public static void ClearForcedWeapons(Pawn pawn) => ClearForced?.Invoke(pawn);

    public static IEnumerable<ThingWithComps> ForcedWeapons(Pawn pawn)
    {
        if (IsForced == null)
        {
            yield break;
        }

        if (pawn.equipment?.Primary is { } primary && IsForced(pawn, primary))
        {
            yield return primary;
        }

        if (pawn.inventory?.innerContainer is not { } inventory)
        {
            yield break;
        }

        foreach (var thing in inventory)
        {
            if (thing is ThingWithComps weapon && weapon.def.IsWeapon && IsForced(pawn, weapon))
            {
                yield return weapon;
            }
        }
    }

    public static void Postfix_ExposeData(Pawn_OutfitTracker __instance)
    {
        var assignment = Assignments.GetOrCreateValue(__instance);
        // Nothing written for pawns without one, which then get the default
        if (Scribe.mode != LoadSaveMode.Saving || assignment.policy != null)
        {
            Scribe_References.Look(ref assignment.policy, "ordoWeaponPolicy");
        }
    }

    // With the split on, vanilla draws the apparel cell (its own clear button for forced apparel), and the weapon policy
    // column clears forced weapons
    public static bool Prefix_AutoArmOutfitCell(ref bool __result)
    {
        if (!Enabled)
        {
            return true;
        }

        __result = true;
        return false;
    }

    public static bool Prefix_SkipWhenSplit() => !Enabled;

    public static IEnumerable<CodeInstruction> Transpiler_ReadWeaponPolicy(IEnumerable<CodeInstruction> instructions)
    {
        var redirect = AccessTools.Method(typeof(WeaponPolicies), nameof(ForWeapons));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(CurrentApparelPolicyGetter))
            {
                // The tracker is already on the stack, as the getter's this
                instruction.opcode = OpCodes.Call;
                instruction.operand = redirect;
            }

            yield return instruction;
        }
    }

    // Every method in Auto Arm's assembly that reads CurrentApparelPolicy, lambdas and iterators included, but for its
    // apparel cell (which shows the apparel policy) and its self-tests
    private static IEnumerable<MethodBase> AutoArmMethodsReadingApparelPolicy()
    {
        var assembly = AccessTools.TypeByName("AutoArm.ForcedWeapons")?.Assembly;
        if (assembly == null)
        {
            yield break;
        }

        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                                 BindingFlags.DeclaredOnly;
        foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
        {
            if (type.ContainsGenericParameters || IsExcluded(type))
            {
                continue;
            }

            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                if (!method.IsAbstract && !method.ContainsGenericParameters && ReadsApparelPolicy(method))
                {
                    yield return method;
                }
            }
        }
    }

    private static bool IsExcluded(Type type)
    {
        for (var t = type; t != null; t = t.DeclaringType)
        {
            if (t.FullName == AutoArmCellPatch || (t.Namespace?.StartsWith("AutoArm.Testing") ?? false))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ReadsApparelPolicy(MethodBase method)
    {
        try
        {
            if (method.GetMethodBody() == null)
            {
                return false;
            }

            return PatchProcessor.ReadMethodBody(method).Any(op => op.Value is MethodInfo called && called == CurrentApparelPolicyGetter);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static T Delegate<T>(string name) where T : Delegate
    {
        var method = AccessTools.Method(name);
        if (method == null)
        {
            Log.Warning($"[Tweaks] Couldn't find Auto Arm's {name}, so weapon policies may not work fully.");
            return null;
        }

        try
        {
            return AccessTools.MethodDelegate<T>(method);
        }
        catch (Exception e)
        {
            Log.Warning($"[Tweaks] Couldn't bind Auto Arm's {name}, so weapon policies may not work fully: {e.Message}");
            return null;
        }
    }
}

/// <summary>A weapon policy: an apparel policy's filter, over weapons. Its own load key keeps its references apart.</summary>
public class WeaponPolicy : ApparelPolicy
{
    public override string LoadKey => "Ordo_WeaponPolicy";

    public WeaponPolicy()
    {
    }

    public WeaponPolicy(int id, string label) : base(id, label)
    {
    }
}

/// <summary>The game's weapon policies. The first is the default.</summary>
public class GameComponent_WeaponPolicies : GameComponent
{
    public const int FirstId = 1_000_001;

    private List<WeaponPolicy> _policies = new();
    private bool _copied;

    public GameComponent_WeaponPolicies(Game game)
    {
    }

    /// <summary>The game's policies, copied from the apparel policies the first time they're asked for.</summary>
    public static GameComponent_WeaponPolicies Instance
    {
        get
        {
            var component = Current.Game?.GetComponent<GameComponent_WeaponPolicies>();
            if (component is { _copied: false } && Current.Game.outfitDatabase != null && Scribe.mode == LoadSaveMode.Inactive)
            {
                component.CopyFromApparelPolicies();
            }

            return component;
        }
    }

    public List<WeaponPolicy> AllPolicies => _policies;

    // A loaded save already has Auto Arm's weapons in its apparel policies, so it's copied straight away. A new game waits for
    // the first ask, after Auto Arm has set them up.
    public override void LoadedGame()
    {
        if (!_copied && WeaponPolicies.Enabled)
        {
            CopyFromApparelPolicies();
        }
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref _copied, "copiedFromApparelPolicies");
        Scribe_Collections.Look(ref _policies, "policies", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            _policies ??= new List<WeaponPolicy>();
            _policies.RemoveAll(policy => policy == null);
        }
    }

    public WeaponPolicy DefaultPolicy()
    {
        if (_policies.Count == 0)
        {
            MakeNewPolicy();
        }

        return _policies[0];
    }

    public void SetDefault(WeaponPolicy policy)
    {
        var index = _policies.IndexOf(policy);
        if (index > 0)
        {
            (_policies[0], _policies[index]) = (_policies[index], _policies[0]);
        }
    }

    public WeaponPolicy MakeNewPolicy()
    {
        var id = NextId();
        var policy = new WeaponPolicy(id, "Ordo_Tweaks_WeaponPolicy".Translate() + " " + (id - FirstId + 1));
        policy.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
        foreach (var def in WeaponDefs())
        {
            policy.filter.SetAllow(def, true);
        }

        _policies.Add(policy);
        return policy;
    }

    public AcceptanceReport TryDelete(WeaponPolicy policy)
    {
        if (WeaponPolicies.IsAssigned(policy, out var pawn))
        {
            return new AcceptanceReport("Ordo_Tweaks_WeaponPolicyInUse".Translate(pawn));
        }

        WeaponPolicies.Unassign(policy);
        _policies.Remove(policy);
        return AcceptanceReport.WasAccepted;
    }

    private int NextId() => _policies.Count == 0 ? FirstId : Math.Max(FirstId, _policies.Max(policy => policy.id) + 1);

    // Weapons as Auto Arm sees them: anything under the Weapons category, and any other def that's a weapon
    private static IEnumerable<ThingDef> WeaponDefs() =>
        DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.IsWeapon || def.IsWithinCategory(ThingCategoryDefOf.Weapons));

    private static IEnumerable<SpecialThingFilterDef> WeaponSpecialFilters() =>
        DefDatabase<SpecialThingFilterDef>.AllDefsListForReading.Where(filter =>
            filter.parentCategory != null &&
            (filter.parentCategory == ThingCategoryDefOf.Weapons || filter.parentCategory.Parents.Contains(ThingCategoryDefOf.Weapons)));

    // A weapon policy for each apparel policy, with the same name and the weapons it allows, and each pawn the one copied
    // from its apparel policy. Before Auto Arm sets up a new game's policies the copies allow nothing, so a new game copies
    // only once the game is running (Instance isn't asked for before then).
    private void CopyFromApparelPolicies()
    {
        _copied = true;
        var copies = new Dictionary<ApparelPolicy, WeaponPolicy>();
        var weapons = WeaponDefs().ToList();
        var specials = WeaponSpecialFilters().ToList();
        foreach (var apparel in Current.Game.outfitDatabase.AllOutfits)
        {
            var policy = new WeaponPolicy(NextId(), apparel.label);
            policy.filter.SetDisallowAll();
            foreach (var def in weapons)
            {
                policy.filter.SetAllow(def, apparel.filter.Allows(def));
            }

            foreach (var special in specials)
            {
                policy.filter.SetAllow(special, apparel.filter.Allows(special));
            }

            policy.filter.AllowedQualityLevels = apparel.filter.AllowedQualityLevels;
            policy.filter.AllowedHitPointsPercents = apparel.filter.AllowedHitPointsPercents;
            _policies.Add(policy);
            copies[apparel] = policy;
        }

        foreach (var pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
        {
            if (pawn.outfits?.CurrentApparelPolicy is { } apparel && copies.TryGetValue(apparel, out var copy))
            {
                WeaponPolicies.Set(pawn.outfits, copy);
            }
        }

        Log.Message($"[Tweaks] Made {copies.Count} weapon policies from the apparel policies.");
    }
}

/// <summary>Manages weapon policies, like the apparel policy dialog, over the Weapons category.</summary>
public class Dialog_ManageWeaponPolicies : Dialog_ManagePolicies<WeaponPolicy>
{
    private readonly ThingFilterUI.UIState _filterState = new();
    private static ThingFilter _globalFilter;

    public Dialog_ManageWeaponPolicies(WeaponPolicy policy) : base(policy)
    {
    }

    private static ThingFilter GlobalFilter
    {
        get
        {
            if (_globalFilter == null)
            {
                _globalFilter = new ThingFilter();
                _globalFilter.SetAllow(ThingCategoryDefOf.Weapons, true);
            }

            return _globalFilter;
        }
    }

    public override string TitleKey => "Ordo_Tweaks_WeaponPolicyTitle";

    public override string TipKey => "Ordo_Tweaks_WeaponPolicyTip";

    private static GameComponent_WeaponPolicies Database => GameComponent_WeaponPolicies.Instance;

    public override void PreOpen()
    {
        base.PreOpen();
        _filterState.quickSearch.Reset();
    }

    public override void PostClose()
    {
        base.PostClose();
        foreach (var policy in Database?.AllPolicies ?? Enumerable.Empty<WeaponPolicy>())
        {
            WeaponPolicies.NotifyFilterChanged(policy);
        }
    }

    public override WeaponPolicy CreateNewPolicy() => Database.MakeNewPolicy();

    public override WeaponPolicy GetDefaultPolicy() => Database.DefaultPolicy();

    public override void SetDefaultPolicy(WeaponPolicy policy) => Database.SetDefault(policy);

    public override AcceptanceReport TryDeletePolicy(WeaponPolicy policy) => Database.TryDelete(policy);

    public override List<WeaponPolicy> GetPolicies() => Database.AllPolicies;

    public override void DoContentsRect(Rect rect) =>
        ThingFilterUI.DoThingFilterConfigWindow(rect, _filterState, SelectedPolicy.filter, GlobalFilter, 16);
}

/// <summary>The Assign tab's weapon policy column, beside the apparel policy, with the clear button for forced weapons.</summary>
public class PawnColumnWorker_WeaponPolicy : PawnColumnWorker
{
    private const int TopAreaHeight = 65;

    public override bool VisibleCurrently => WeaponPolicies.Enabled;

    public override void DoHeader(Rect rect, PawnTable table)
    {
        base.DoHeader(rect, table);
        MouseoverSounds.DoRegion(rect);
        var button = new Rect(rect.x, rect.y + (rect.height - TopAreaHeight), Mathf.Min(rect.width, 360f), 32f);
        if (Widgets.ButtonText(button, "Ordo_Tweaks_ManageWeaponPolicies".Translate()))
        {
            Find.WindowStack.Add(new Dialog_ManageWeaponPolicies(null));
        }
    }

    public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
    {
        if (pawn.outfits?.CurrentApparelPolicy == null || WeaponPolicies.Get(pawn.outfits) is not { } policy)
        {
            return;
        }

        var cell = rect.ContractedBy(0f, 2f);
        var forced = WeaponPolicies.AnyWeaponForced(pawn);
        var left = cell;
        var right = default(Rect);
        if (forced)
        {
            cell.SplitVerticallyWithMargin(out left, out right, 4f);
        }

        if (pawn.IsQuestLodger())
        {
            using (new TextBlock(TextAnchor.MiddleCenter))
            {
                Widgets.Label(left, "Unchangeable".Translate().Truncate(left.width));
            }

            TooltipHandler.TipRegionByKey(left, "QuestRelated_Outfit");
        }
        else
        {
            Widgets.Dropdown(left, pawn, p => WeaponPolicies.Get(p.outfits), Menu, policy.label.Truncate(left.width), null,
                policy.label, null, null, paintable: true);
        }

        if (!forced)
        {
            return;
        }

        if (Widgets.ButtonText(right, "Ordo_Tweaks_ClearForcedWeapons".Translate()))
        {
            WeaponPolicies.ClearForcedWeapons(pawn);
        }

        if (Mouse.IsOver(right))
        {
            TooltipHandler.TipRegion(right, new TipSignal(() =>
                "Ordo_Tweaks_ForcedWeapons".Translate() + ":\n" +
                string.Concat(WeaponPolicies.ForcedWeapons(pawn).Select(weapon => "\n   " + weapon.LabelCap)),
                pawn.GetHashCode() * 613));
        }
    }

    private static IEnumerable<Widgets.DropdownMenuElement<WeaponPolicy>> Menu(Pawn pawn)
    {
        foreach (var policy in GameComponent_WeaponPolicies.Instance.AllPolicies)
        {
            yield return new Widgets.DropdownMenuElement<WeaponPolicy>
            {
                option = new FloatMenuOption(policy.label, () => WeaponPolicies.Set(pawn.outfits, policy)),
                payload = policy,
            };
        }

        yield return new Widgets.DropdownMenuElement<WeaponPolicy>
        {
            option = new FloatMenuOption($"{"AssignTabEdit".Translate()}...",
                () => Find.WindowStack.Add(new Dialog_ManageWeaponPolicies(WeaponPolicies.Get(pawn.outfits)))),
        };
    }

    public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 194);

    public override int GetOptimalWidth(PawnTable table) => Mathf.Clamp(251, GetMinWidth(table), GetMaxWidth(table));

    public override int GetMinHeaderHeight(PawnTable table) => Mathf.Max(base.GetMinHeaderHeight(table), TopAreaHeight);

    public override int Compare(Pawn a, Pawn b) => ValueToCompare(a).CompareTo(ValueToCompare(b));

    private static int ValueToCompare(Pawn pawn) =>
        pawn.outfits?.CurrentApparelPolicy != null && WeaponPolicies.Get(pawn.outfits) is { } policy ? policy.id : int.MinValue;
}
