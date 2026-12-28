using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.BillThings;

// A named group of bills at one bench
public class BillGroup : IExposable, IRenameable
{
    public string name;
    public bool collapsed;
    public List<Bill> bills = new();

    public string RenamableLabel
    {
        get => name;
        set => name = value;
    }

    public string BaseLabel => name;
    public string InspectLabel => name;

    public void ExposeData()
    {
        Scribe_Values.Look(ref name, "name");
        Scribe_Values.Look(ref collapsed, "collapsed");
        Scribe_Collections.Look(ref bills, "bills", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            name ??= "Ordo_BillThings_NewGroupName".Translate();
            bills ??= new List<Bill>();
            bills.RemoveAll(bill => bill == null);
        }
    }
}

public class Dialog_RenameBillGroup : Dialog_Rename<BillGroup>
{
    public Dialog_RenameBillGroup(
        BillGroup group
    ) : base(group)
    {
    }
}

// The player's bill groups. The bench's own list stays the one order of the bills, which is their priority: a group only
// says which bills belong together. Joining a group moves the bill next to it; nothing else here reorders on its own.
public class BillGroups : GameComponent
{
    private List<BillGroup> groups = new();
    private readonly Dictionary<Bill, BillGroup> groupOf = new();

    // Copied bills, not on any bench, with the game they're from
    private static (Game game, string name, List<Bill> bills) copied;

    public BillGroups(
        Game game
    )
    {
    }

    public static BillGroups Instance => Current.Game?.GetComponent<BillGroups>();

    public List<BillGroup> All => groups;

    public BillGroup Of(
        Bill bill
    ) => bill != null && groupOf.TryGetValue(bill, out var group) ? group : null;

    public IEnumerable<BillGroup> On(
        BillStack stack
    ) => groups.Where(group => group.bills.Any(bill => bill.billStack == stack));

    private static bool IsLive(
        Bill bill
    ) => bill is { deleted: false, billStack: not null } && bill.billStack.billGiver is not Thing { Destroyed: true } && bill.billStack.Bills.Contains(bill);

    // The bills go together, after the first of them in the queue
    public BillGroup Make(
        string name,
        List<Bill> bills
    )
    {
        var stack = bills[0].billStack;
        var ordered = bills.OrderBy(stack.IndexOf).ToList();
        var group = new BillGroup { name = name };
        groups.Add(group);
        foreach (var bill in ordered)
            Add(group, bill);
        return group;
    }

    // Puts bill at the end of group, or leaves it where it is when it's the first
    public void Add(
        BillGroup group,
        Bill bill
    )
    {
        var last = group.bills.Where(other => other != bill).OrderBy(bill.billStack.IndexOf).LastOrDefault();
        Join(group, bill);
        if (last != null)
            Move(bill.billStack, [bill], last, true);
    }

    // Membership alone. Null takes the bill out of its group.
    public void Join(
        BillGroup group,
        Bill bill
    )
    {
        var old = Of(bill);
        if (old == group)
            return;
        if (old != null)
        {
            old.bills.Remove(bill);
            groupOf.Remove(bill);
            if (old.bills.Count == 0)
                groups.Remove(old);
        }

        if (group == null)
            return;
        group.bills.Add(bill);
        groupOf[bill] = group;
    }

    // Takes bill out and puts it after the group, as a bill in the middle of a group belongs to it
    public void Leave(
        Bill bill
    )
    {
        var group = Of(bill);
        if (group == null)
            return;
        var last = InOrder(group).Last();
        Join(null, bill);
        if (last != bill)
            Move(bill.billStack, [bill], last, true);
    }

    public void Ungroup(
        BillGroup group
    )
    {
        foreach (var bill in group.bills)
            groupOf.Remove(bill);
        groups.Remove(group);
    }

    public static List<Bill> InOrder(
        BillGroup group
    ) => group.bills.OrderBy(bill => bill.billStack.IndexOf(bill)).ToList();

    public void Gather(
        BillGroup group
    )
    {
        var bills = InOrder(group);
        Move(bills[0].billStack, bills.Skip(1).ToList(), bills[0], true);
    }

    // Moves bills, in the order given, before or after another
    public static void Move(
        BillStack stack,
        List<Bill> moving,
        Bill anchor,
        bool after
    )
    {
        if (moving.Count == 0 || moving.Contains(anchor))
            return;
        stack.Bills.RemoveAll(moving.Contains);
        stack.Bills.InsertRange(stack.IndexOf(anchor) + (after ? 1 : 0), moving);
    }

    // Drops bills that are gone, and takes in a bill that was put between two of a group, such as one pasted there
    public void Tidy(
        BillStack stack
    )
    {
        foreach (var group in groups)
        {
            foreach (var bill in group.bills)
            {
                if (!IsLive(bill))
                    groupOf.Remove(bill);
            }

            group.bills.RemoveAll(bill => !groupOf.ContainsKey(bill));
        }

        groups.RemoveAll(group => group.bills.Count == 0);
        if (stack == null)
            return;
        for (var i = 1; i < stack.Count - 1; i++)
        {
            var group = Of(stack[i - 1]);
            if (group != null && Of(stack[i]) == null && Of(stack[i + 1]) == group)
                Join(group, stack[i]);
        }
    }

    public static void Copy(
        string name,
        List<Bill> bills
    ) => copied = (Current.Game, name, bills.Select(Clone).ToList());

    private static Bill Clone(
        Bill bill
    )
    {
        var clone = bill.Clone();
        clone.InitializeAfterClone();
        return clone;
    }

    public static string CopiedName => copied.game != null && copied.game == Current.Game ? copied.name : null;

    public static List<Bill> CopiedFor(
        Building_WorkTable bench
    ) => copied.bills.Where(bill => bench.def.AllRecipes.Contains(bill.recipe) && bill.recipe.AvailableNow && bill.recipe.AvailableOnNow(bench)).ToList();

    // The copied bills this bench can make, as a new group at the end of its queue
    public BillGroup Paste(
        Building_WorkTable bench
    )
    {
        var bills = CopiedFor(bench).Select(Clone).ToList();
        if (bills.Count == 0)
            return null;
        foreach (var bill in bills)
            bench.BillStack.AddBill(bill);
        return Make(copied.name, bills);
    }

    public static int CopiedCount => copied.bills?.Count ?? 0;

    public override void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
            Tidy(null);
        Scribe_Collections.Look(ref groups, "groups", LookMode.Deep);
        if (Scribe.mode != LoadSaveMode.PostLoadInit)
            return;
        groups ??= new List<BillGroup>();
        groups.RemoveAll(group => group == null);
        groupOf.Clear();
        foreach (var group in groups)
        {
            group.bills.RemoveAll(bill => !groupOf.TryAdd(bill, group));
        }

        groups.RemoveAll(group => group.bills.Count == 0);
    }
}
