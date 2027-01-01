using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Ordo.BillThings;
using RimWorld;
using Verse;

namespace Ordo.BillPolicies;

// Every crafting policy in the game, which bills use which, and the syncing between them. Each frame it compares each
// policy's bills with how they were last seen: a shared setting that changed on one bill, from any window or mod, goes
// into the policy and out to its other bills. Comparing with the bill's own last state, rather than with the policy,
// means a value that can't apply to some bill (a stockpile on another map) never bounces back.
public class CraftingPolicies : GameComponent
{
    private List<CraftingPolicy> policies = new();
    private int nextId = 1;
    private int legacyDefaultId = -1;

    private readonly Dictionary<Bill_Production, CraftingPolicy> policyOf = new();
    private readonly Dictionary<Bill_Production, BillSettings> lastSeen = new();
    private readonly BillSettings scratch = new();
    private readonly List<PolicyField> changed = new();

    // Everybody Gets One's person counters as each bill had them, checked when an EGO counter editor closes
    private readonly Dictionary<Bill_Production, string> lastCounter = new();
    private bool counterEditorWasOpen;

    // Whether the bills linked before this game was loaded have been given one policy yet
    private bool linksChecked;

    // A policy's own counter open in EGO's editor from the manage window: written back when the editor closes
    private CraftingPolicy counterPolicy;
    private object counterSearch;

    // Bills made by copying another, until they're added to a bench: they join the copied bill's policy, if it had one
    private static readonly ConditionalWeakTable<Bill_Production, CloneOrigin> clones = new();

    private class CloneOrigin
    {
        public CraftingPolicy policy;
    }

    public CraftingPolicies(
        Game game
    )
    {
    }

    public static CraftingPolicies Instance => Current.Game?.GetComponent<CraftingPolicies>();

    public List<CraftingPolicy> All => policies;

    // The next policy's id. Settable so tests can put it back after deleting the policies they made.
    public int NextId
    {
        get => nextId;
        set => nextId = value;
    }

    public static bool IsLive(
        Bill_Production bill
    ) => bill != null && !bill.deleted && bill.billStack != null && bill.billStack.billGiver is not Thing { Destroyed: true };

    public CraftingPolicy PolicyOf(
        Bill_Production bill
    ) => bill != null && policyOf.TryGetValue(bill, out var policy) ? policy : null;

    public CraftingPolicy MakeNew(
        string label = null
    )
    {
        var id = nextId++;
        var policy = new CraftingPolicy(id, label ?? "Ordo_BillThings_NewPolicyName".Translate(id).ToString());
        policies.Add(policy);
        return policy;
    }

    public CraftingPolicy MakeFromBill(
        Bill_Production bill
    )
    {
        var policy = MakeNew("Ordo_BillThings_PolicyFromBill".Translate(bill.LabelCap).ToString());
        policy.settings.ReadFrom(bill);
        if (Ego.Active)
            policy.settings.personCounter = Ego.Export(bill);
        Assign(bill, policy);
        return policy;
    }

    // Puts bill, and those linked to it, under policy, or under none for null. Joining a policy gives a bill its shared
    // settings; leaving one leaves it as it is.
    public void Assign(
        Bill_Production bill,
        CraftingPolicy policy
    )
    {
        var old = PolicyOf(bill);
        if (old == policy)
            return;
        if (old != null)
        {
            old.bills.Remove(bill);
            policyOf.Remove(bill);
            lastSeen.Remove(bill);
            lastCounter.Remove(bill);
        }

        if (policy != null)
        {
            policy.bills.Add(bill);
            policyOf[bill] = policy;
            Reapply(bill);
        }

        var linked = BillSettings.BwmActive ? BwmLinks.With(bill) : null;
        if (linked == null)
            return;
        foreach (var other in linked)
        {
            if (IsLive(other))
                Assign(other, policy);
        }
    }

    // Assign keeps linked bills under one policy, so a set that differs has a bill just linked: it takes the policy of the
    // set's first, the bill it was copied from. Sets linked before this did so take the first policy any of them has.
    private void SyncLinks()
    {
        var sets = BwmLinks.All();
        if (sets == null)
            return;
        foreach (var set in sets)
        {
            var linked = BwmLinks.BillsOf(set);
            Bill_Production first = null;
            CraftingPolicy policy = null;
            foreach (var bill in linked)
            {
                if (!IsLive(bill))
                    continue;
                first ??= bill;
                policy = PolicyOf(bill);
                if (linksChecked || policy != null)
                    break;
            }

            if (first == null)
                continue;
            foreach (var bill in linked)
            {
                if (IsLive(bill))
                    Assign(bill, policy);
            }
        }

        linksChecked = true;
    }

    public void Delete(
        CraftingPolicy policy
    )
    {
        foreach (var bill in policy.bills.ToList())
            Assign(bill, null);
        policies.Remove(policy);
        if (counterPolicy == policy)
            counterPolicy = null;
    }

    // Gives bill every shared setting of its policy again
    public void Reapply(
        Bill_Production bill
    )
    {
        var policy = PolicyOf(bill);
        if (policy == null)
            return;
        foreach (var field in policy.SharedFields)
            policy.settings.ApplyTo(bill, field);
        Remember(bill);
        RememberCounter(bill);
    }

    // A setting switched to shared takes the policy's value on every bill
    public void SetShared(
        CraftingPolicy policy,
        PolicyField field,
        bool shared
    )
    {
        if (!shared)
        {
            policy.perBill.Add(field);
            return;
        }

        if (policy.perBill.Remove(field))
            SetValue(policy, field);
    }

    // The policy's value for field was edited in the manage window: every bill takes it
    public void SetValue(
        CraftingPolicy policy,
        PolicyField field
    )
    {
        if (!policy.Shares(field))
            return;
        foreach (var bill in policy.bills.Where(IsLive))
        {
            policy.settings.ApplyTo(bill, field);
            Remember(bill);
            if (field == PolicyField.PersonCounter)
                RememberCounter(bill);
        }
    }

    // The shared settings of bill that differ from its policy's, each with why: a value that can't apply to it, or
    // (rarely, between syncs) one that just differs. EGO's counter isn't compared here; see CheckCounters.
    public void Mismatches(
        Bill_Production bill,
        List<(PolicyField field, string reason)> into
    )
    {
        into.Clear();
        var policy = PolicyOf(bill);
        if (policy == null || !IsLive(bill))
            return;
        scratch.ReadFrom(bill);
        foreach (var field in policy.SharedFields)
        {
            if (field == PolicyField.PersonCounter)
                continue;
            if (!policy.settings.CanApply(bill, field, out var reason))
                into.Add((field, reason));
            else if (!policy.settings.Same(scratch, field))
                into.Add((field, "Ordo_BillThings_Reason_Differs".Translate(scratch.Describe(field), policy.settings.Describe(field))));
        }
    }

    // New bills: the policy owning the most specific scope the bill matches
    public CraftingPolicy PolicyForNewBill(
        Bill_Production bill
    )
    {
        foreach (var scope in NewBillScope.For(bill))
        {
            var owner = ScopeOwner(scope);
            if (owner != null)
                return owner;
        }

        return null;
    }

    public CraftingPolicy ScopeOwner(
        string scope
    ) => policies.FirstOrDefault(policy => policy.newBills.Contains(scope));

    // A scope belongs to one policy, so giving it to one takes it from any other
    public void SetScope(
        CraftingPolicy policy,
        string scope,
        bool on
    )
    {
        if (!on)
        {
            policy.newBills.Remove(scope);
            return;
        }

        foreach (var other in policies)
            other.newBills.Remove(scope);
        policy.newBills.Add(scope);
    }

    // The game changed bill by itself, as when a finished iteration lowers its repeat count: not the player's edit,
    // so not shared
    public void Notify_ChangedByGame(
        Bill_Production bill
    )
    {
        if (policyOf.ContainsKey(bill))
            Remember(bill);
    }

    public static void Notify_Cloned(
        Bill_Production original,
        Bill_Production copy
    )
    {
        if (original == null || copy == null)
            return;
        var policy = Instance?.PolicyOf(original);
        if (policy == null && clones.TryGetValue(original, out var origin))
            policy = origin.policy;
        clones.Remove(copy);
        clones.Add(copy, new CloneOrigin { policy = policy });
    }

    public void Notify_Added(
        Bill_Production bill
    )
    {
        if (PolicyOf(bill) != null)
            return;
        if (clones.TryGetValue(bill, out var origin))
        {
            clones.Remove(bill);
            if (origin.policy != null && policies.Contains(origin.policy))
                Assign(bill, origin.policy);
            return;
        }

        if (!Ordo.ColonyRules.Parts.Bills)
            return;
        var policy = PolicyForNewBill(bill);
        if (policy != null)
            Assign(bill, policy);
    }

    // Opens EGO's counter editor on the policy's own counter; the result goes to its bills when the editor closes
    public bool EditCounter(
        CraftingPolicy policy
    )
    {
        if (!Ego.Active)
            return false;
        var search = Ego.OpenEditor(policy.settings.personCounter, policy.bills.FirstOrDefault(IsLive));
        if (search == null)
            return false;
        counterPolicy = policy;
        counterSearch = search;
        counterEditorWasOpen = true;
        return true;
    }

    private void Remember(
        Bill_Production bill
    )
    {
        if (!lastSeen.TryGetValue(bill, out var seen))
            lastSeen[bill] = seen = new BillSettings();
        seen.ReadFrom(bill);
    }

    private void RememberCounter(
        Bill_Production bill
    )
    {
        if (Ego.Active)
            lastCounter[bill] = Ego.Export(bill);
    }

    public override void GameComponentUpdate()
    {
        if (Ordo.ColonyRules.Parts.Bills)
            Sync();
    }

    public void Sync()
    {
        if (Ego.Active)
            WatchCounterEditors();
        // Before comparing: a bill just linked has the copied bill's settings, which mustn't go into the policy for new bills
        if (BillSettings.BwmActive)
            SyncLinks();
        foreach (var policy in policies)
        {
            policy.bills.RemoveAll(Dropped);
            changed.Clear();
            foreach (var bill in policy.bills)
            {
                if (!lastSeen.TryGetValue(bill, out var seen))
                {
                    Remember(bill);
                    continue;
                }

                scratch.ReadFrom(bill);
                var any = false;
                foreach (var field in BillSettings.AllFields)
                {
                    if (field == PolicyField.PersonCounter || seen.Same(scratch, field))
                        continue;
                    any = true;
                    if (!policy.Shares(field) || changed.Contains(field))
                        continue;
                    policy.settings.CopyField(scratch, field);
                    changed.Add(field);
                }

                if (any)
                {
                    var counter = seen.personCounter;
                    seen.CopyFrom(scratch);
                    seen.personCounter = counter;
                }
            }

            if (changed.Count == 0)
                continue;
            foreach (var bill in policy.bills)
            {
                foreach (var field in changed)
                    policy.settings.ApplyTo(bill, field);
                Remember(bill);
            }
        }
    }

    // When an EGO counter editor closes: first the policy's own counter, if that's what was open, then every bill's
    private void WatchCounterEditors()
    {
        var open = Ego.AnyEditorOpen();
        if (open || !counterEditorWasOpen)
        {
            counterEditorWasOpen = open;
            return;
        }

        counterEditorWasOpen = false;
        if (counterPolicy != null && counterSearch != null && policies.Contains(counterPolicy))
        {
            counterPolicy.settings.personCounter = Ego.ExportSearch(counterSearch);
            SetValue(counterPolicy, PolicyField.PersonCounter);
        }

        counterPolicy = null;
        counterSearch = null;
        CheckCounters();
    }

    // A bill whose counter changed since it was last seen gives it to its policy and the policy's other bills
    public void CheckCounters()
    {
        if (!Ego.Active)
            return;
        foreach (var policy in policies)
        {
            if (!policy.Shares(PolicyField.PersonCounter))
                continue;
            string newCounter = null;
            var found = false;
            foreach (var bill in policy.bills.Where(IsLive))
            {
                var now = Ego.Export(bill);
                if (lastCounter.TryGetValue(bill, out var was) && was != now && !found)
                {
                    newCounter = now;
                    found = true;
                }

                lastCounter[bill] = now;
            }

            if (!found)
                continue;
            policy.settings.personCounter = newCounter;
            SetValue(policy, PolicyField.PersonCounter);
        }
    }

    private bool Dropped(
        Bill_Production bill
    )
    {
        if (IsLive(bill))
            return false;
        if (bill != null)
        {
            policyOf.Remove(bill);
            lastSeen.Remove(bill);
            lastCounter.Remove(bill);
        }

        return true;
    }

    public override void StartedNewGame()
    {
        if (!Ordo.ColonyRules.Parts.Bills)
            return;
        foreach (var entry in BillThingsMod.Settings.library.Where(entry => entry.addToNewGames))
            AddFromLibrary(entry);
    }

    // A new policy from a library entry. Its scopes are taken only where no policy has them yet.
    public CraftingPolicy AddFromLibrary(
        LibraryEntry entry
    )
    {
        var label = entry.label;
        for (var i = 2; policies.Any(policy => policy.label == label); i++)
            label = entry.label + " " + i;
        var policy = MakeNew(label);
        policy.settings.CopyFrom(entry.settings);
        policy.perBill = new HashSet<PolicyField>(entry.perBill);
        foreach (var scope in entry.newBills.Where(scope => ScopeOwner(scope) == null))
            policy.newBills.Add(scope);
        return policy;
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref policies, "policies", LookMode.Deep);
        Scribe_Values.Look(ref nextId, "nextId", 1);
        // Before scopes, one policy could be the default for every new bill
        if (Scribe.mode != LoadSaveMode.Saving)
            Scribe_Values.Look(ref legacyDefaultId, "defaultId", -1);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            policies ??= new List<CraftingPolicy>();
            policies.RemoveAll(policy => policy == null);
            var legacyDefault = policies.FirstOrDefault(policy => policy.id == legacyDefaultId);
            if (legacyDefault != null && ScopeOwner(NewBillScope.Any) == null)
                legacyDefault.newBills.Add(NewBillScope.Any);
            Rebuild();
        }
    }

    private void Rebuild()
    {
        policyOf.Clear();
        lastSeen.Clear();
        lastCounter.Clear();
        foreach (var policy in policies)
        {
            policy.bills.RemoveAll(bill => bill == null || policyOf.ContainsKey(bill));
            foreach (var bill in policy.bills)
                policyOf[bill] = policy;
            nextId = System.Math.Max(nextId, policy.id + 1);
        }
    }
}
