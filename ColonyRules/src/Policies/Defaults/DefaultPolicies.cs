using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Defaults;
using Defaults.Policies;
using RimWorld;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.PolicyThings;

// Someone new policies can be for: adult and child colonists, slaves, guests
public class NewPawns
{
    public int Type;
    public string Label;
    public bool Use;
}

// The policies 1trickPwnyta's Defaults starts new games with, and who starts on which. A game's policy belongs to the default
// of the same name, which is also how Defaults itself matches them.
public static class DefaultPolicies
{
    public static bool Shown => PolicyThingsMod.Settings.defaultPolicies && ModDefaults.On(ModDefaults.Policies);
    public static bool CanSet => ModDefaults.CanSet(ModDefaults.Policies);
    public static bool CanLoad => ModDefaults.CanLoad(ModDefaults.Policies);

    // Null when none has its name
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Policy For(
        Policy policy
    )
    {
        foreach (Policy known in PolicyUtility.GetDefaultPolicies(policy.GetType()))
        {
            if (known.label == policy.label)
                return known;
        }

        return null;
    }

    // Changes the default in place, as it's also what new colonists are assigned, or makes one
    public static Policy Update(
        Policy policy
    )
    {
        var known = For(policy) ?? Add(policy);
        known.CopyFrom(policy);
        ModDefaults.Save();
        return known;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Policy Add(
        Policy policy
    ) => PolicyUtility.NewDefaultPolicy(policy.GetType(), policy.label);

    // Who it can be for. Defaults gives guests no apparel policy, as they keep to their own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<NewPawns> UsersOf(
        Policy policy
    )
    {
        var known = For(policy);
        var users = new List<NewPawns>();
        foreach (var (type, assignment) in Settings.Get<DefaultPolicyAssignments>(Settings.POLICY_ASSIGNMENTS).PolicyAssignments)
        {
            if (!type.IsActive() || type == PawnType.Guest && policy is ApparelPolicy)
                continue;
            Policy current = policy switch
            {
                ApparelPolicy => assignment.apparelPolicy,
                FoodPolicy => assignment.foodPolicy,
                DrugPolicy => assignment.drugPolicy,
                _ => assignment.readingPolicy
            };
            users.Add(new NewPawns { Type = (int)type, Label = type.GetLabel(), Use = known != null && current == known });
        }

        return users;
    }

    // Without one, they start with the game's own default policy
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Use(
        Policy policy,
        NewPawns pawns,
        bool use
    )
    {
        var known = For(policy);
        if (use && known == null)
            known = Update(policy);
        var assignment = Settings.Get<DefaultPolicyAssignments>(Settings.POLICY_ASSIGNMENTS).PolicyAssignments[(PawnType)pawns.Type];
        var set = use ? known : null;
        switch (policy)
        {
            case ApparelPolicy:
                assignment.apparelPolicy = (ApparelPolicy)set;
                break;
            case FoodPolicy:
                assignment.foodPolicy = (FoodPolicy)set;
                break;
            case DrugPolicy:
                assignment.drugPolicy = (DrugPolicy)set;
                break;
            case ReadingPolicy:
                assignment.readingPolicy = (ReadingPolicy)set;
                break;
        }

        ModDefaults.Save();
    }
}
