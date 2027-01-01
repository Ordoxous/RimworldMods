using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Defaults.Policies;
using Ordo.DrugPolicyUi;
using Ordo.PolicyThings;
using RimWorld;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.BridgeTools.Scenarios;

// The policies of new games, which 1trickPwnyta's Defaults keeps. Each scenario puts its lists and assignments back. The
// policies compared are never added to the save's.
public static class ColonyRulesPoliciesDefaultsScenarios
{
    private const string DefaultsId = "defaults.1trickPwnyta";
    private const string Name = "Test default";

    public static readonly List<Scenario> All = new()
    {
        new("defaults_filters", "defaults policies", Filters, requiresMod: DefaultsId),
        new("defaults_exceptions", "defaults policies", Exceptions, requiresMod: DefaultsId),
        new("defaults_drugs", "defaults policies", Drugs, requiresMod: DefaultsId),
        new("defaults_users", "defaults policies", Users, requiresMod: DefaultsId),
        new("defaults_policies_saved", "defaults save policies", Saved, requiresMod: DefaultsId),
        new("defaults_policies_draws", "defaults ui policies", Draws, requiresMod: DefaultsId, needsWindow: true)
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task WithDefaults(
        Func<Task> run
    )
    {
        var lists = new[] { typeof(ApparelPolicy), typeof(FoodPolicy), typeof(DrugPolicy), typeof(ReadingPolicy) }
            .Select(PolicyUtility.GetDefaultPolicies).Select(list => (List: list, Was: list.Cast<Policy>().ToList())).ToList();
        var assigned = Settings.Get<DefaultPolicyAssignments>(Settings.POLICY_ASSIGNMENTS).PolicyAssignments
            .Select(pair => (To: pair.Value, pair.Value.apparelPolicy, pair.Value.foodPolicy, pair.Value.drugPolicy, pair.Value.readingPolicy)).ToList();
        try
        {
            await run();
        }
        finally
        {
            foreach (var (list, was) in lists)
            {
                list.Clear();
                foreach (var policy in was)
                    list.Add(policy);
            }

            foreach (var (to, apparel, food, drug, reading) in assigned)
                (to.apparelPolicy, to.foodPolicy, to.drugPolicy, to.readingPolicy) = (apparel, food, drug, reading);
            Defaults.DefaultsMod.SaveSettings();
        }
    }

    private static string Differs(
        Policy policy
    ) => string.Join("; ", PolicyDifferences.Between(DefaultPolicies.For(policy), policy));

    private static ApparelPolicy Apparel()
    {
        var policy = ColonyRulesPoliciesApparelScenarios.ExcellentOnly();
        policy.label = Name;
        return policy;
    }

    private static Task Filters(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var food = new FoodPolicy(-1, Name);
        food.filter.SetAllow(ThingCategoryDefOf.Foods, true);
        context.Check("not a default at first", DefaultPolicies.For(food) == null);
        var made = DefaultPolicies.Update(food);
        context.Check($"added as it is: {Differs(food)}", DefaultPolicies.For(food) == made && Differs(food) == "");
        food.filter.SetAllow(ThingDefOf.MealSimple, false);
        context.Check($"an item forbidden is a difference: {Differs(food)}", Differs(food).Contains(ThingDefOf.MealSimple.label));
        context.Check("updated in place", DefaultPolicies.Update(food) == made && Differs(food) == "" && !((FoodPolicy)made).filter.Allows(ThingDefOf.MealSimple));

        var reading = new ReadingPolicy(-1, Name);
        reading.defFilter.SetAllow(ThingCategoryDef.Named("Books"), true);
        DefaultPolicies.Update(reading);
        reading.defFilter.SetDisallowAll();
        context.Check($"reading policies too: {Differs(reading)}", Differs(reading) != "");
        DefaultPolicies.Update(reading);
        context.Check($"and are updated: {Differs(reading)}", Differs(reading) == "");

        var apparel = Apparel();
        DefaultPolicies.Update(apparel);
        apparel.filter.AllowedQualityLevels = QualityRange.All;
        apparel.filter.AllowedHitPointsPercents = new FloatRange(0.5f, 1f);
        context.Check($"quality and hit points: {Differs(apparel)}", PolicyDifferences.Between(DefaultPolicies.For(apparel), apparel).Count == 2);
        return Task.CompletedTask;
    });

    private static Task Exceptions(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var policy = Apparel();
        DefaultPolicies.Update(policy);
        var exception = ColonyRulesPoliciesApparelScenarios.AddException(policy, QualityCategory.Good, ColonyRulesPoliciesApparelScenarios.Shirt);
        context.Check($"an exception is a difference: {Differs(policy)}", Differs(policy) != "");
        var known = (ApparelPolicy)DefaultPolicies.Update(policy);
        context.Check("and is kept in the default", ApparelExceptions.Of(known).Count == 1 && Differs(policy) == "");
        exception.filter.SetAllow(ColonyRulesPoliciesApparelScenarios.Pants, true);
        context.Check($"what it covers is compared: {Differs(policy)}", Differs(policy).Contains(ColonyRulesPoliciesApparelScenarios.Pants.label));
        policy.CopyFrom(known);
        context.Check("resetting brings back the default's", Differs(policy) == "" && !ApparelExceptions.Of(policy)[0].Covers(ColonyRulesPoliciesApparelScenarios.Pants));
        return Task.CompletedTask;
    });

    private static Task Drugs(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var policy = new DrugPolicy(-1, Name);
        policy.InitializeIfNeeded();
        DefaultPolicies.Update(policy);
        context.Check($"the same once added: {Differs(policy)}", Differs(policy) == "");
        var group = DrugGroups.All.FirstOrDefault(each => each.members.Count > 0);
        context.Check($"there's a group: {group?.label}", group != null);
        if (group == null)
            return Task.CompletedTask;
        var settings = PolicyGroups.For(policy, group);
        settings.allowScheduled = !settings.allowScheduled;
        settings.onlyIfToleranceBelow = 0.35f;
        PolicyGroups.Sync(policy);
        var differences = PolicyDifferences.Between(DefaultPolicies.For(policy), policy);
        context.Check($"a group is one difference, by name: {Differs(policy)}", differences.Count == 1 && differences[0].StartsWith(group.LabelCap));
        var known = (DrugPolicy)DefaultPolicies.Update(policy);
        context.Check("and is kept in the default", Differs(policy) == "" && Math.Abs(PolicyGroups.For(known, group).onlyIfToleranceBelow - 0.35f) < 0.001f);
        return Task.CompletedTask;
    });

    private static Task Users(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var food = new FoodPolicy(-1, Name);
        var users = DefaultPolicies.UsersOf(food);
        context.Check($"nobody uses one that isn't a default: {string.Join(", ", users.Select(user => user.Label))}", users.Count >= 2 && users.All(user => !user.Use));
        DefaultPolicies.Use(food, users[0], true);
        context.Check("picking someone adds it", DefaultPolicies.For(food) != null);
        context.Check("just for them", DefaultPolicies.UsersOf(food).Count(user => user.Use) == 1 && DefaultPolicies.UsersOf(food)[0].Use);
        DefaultPolicies.Use(food, users[0], false);
        context.Check("and not once unticked", DefaultPolicies.UsersOf(food).All(user => !user.Use));
        context.Check("guests aren't offered an apparel policy", DefaultPolicies.UsersOf(Apparel()).Count == users.Count - 1);
        return Task.CompletedTask;
    });

    // The file Defaults reads at the next start. That it's read with what the mod adds needs the patches this early (SavePatches).
    private static Task Saved(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var policy = Apparel();
        ColonyRulesPoliciesApparelScenarios.AddException(policy, QualityCategory.Good, ColonyRulesPoliciesApparelScenarios.Shirt);
        DefaultPolicies.Update(policy);
        var file = Directory.GetFiles(GenFilePaths.ConfigFolderPath, "Mod_*DefaultsMod.xml").FirstOrDefault();
        var text = file == null ? "" : File.ReadAllText(file);
        context.Check($"the policy and its exception are in {file}", text.Contains(Name) && text.Contains("ordoExceptions"));
        return Task.CompletedTask;
    });

    private static Task Draws(
        ScenarioContext context
    ) => WithDefaults(async () =>
    {
        var errors = ScenarioRunner.LoggedErrorCount();
        var apparel = Apparel();
        ColonyRulesPoliciesApparelScenarios.AddException(apparel, QualityCategory.Good, ColonyRulesPoliciesApparelScenarios.Shirt);
        DefaultPolicies.Update(apparel);
        DefaultPolicies.Use(apparel, DefaultPolicies.UsersOf(apparel)[0], true);
        apparel.filter.SetAllow(ColonyRulesPoliciesApparelScenarios.Pants, false);
        var drugs = new DrugPolicy(-1, Name);
        drugs.InitializeIfNeeded();
        var food = new FoodPolicy(-1, Name);
        DefaultPolicies.Update(food);
        foreach (var (window, name) in new (Window, string)[]
                 {
                     (new Dialog_ManageApparelPolicies(apparel), "apparel"), (new Dialog_ManageDrugPolicies(drugs), "drugs"),
                     (new Dialog_ManageFoodPolicies(food), "food"), (new Dialog_ManageReadingPolicies(new ReadingPolicy(-1, Name)), "reading")
                 })
        {
            Find.WindowStack.Add(window);
            try
            {
                await context.Frames(8);
                await context.Screenshot("policythings_default_" + name);
                context.Check($"the {name} window drew", ScenarioRunner.LoggedErrorCount() == errors);
            }
            finally
            {
                window.Close(false);
            }
        }
    });
}
