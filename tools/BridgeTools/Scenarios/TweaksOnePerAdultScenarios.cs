using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// OnePerAdult: the "One per adult (+ X)" bill mode beside Everybody Gets One's "One per person (+ X)"
public static partial class TweaksScenarios
{
    private const string EverybodyGetsOneId = "Memegoddess.EverybodyGetsOne";

    private static BillRepeatModeDef AdultMode => DefDatabase<BillRepeatModeDef>.GetNamed("Ordo_OnePerAdult");
    private static BillRepeatModeDef PersonMode => DefDatabase<BillRepeatModeDef>.GetNamed("TD_PersonCount");

    private static Pawn ChildAt(
        ScenarioContext context,
        int x,
        int z
    )
    {
        var pawn = context.Colonist(x, z);
        pawn.ageTracker.AgeBiologicalTicks = 8L * GenDate.TicksPerYear;
        context.Check($"the child is one: {pawn.DevelopmentalStage}", pawn.DevelopmentalStage.Child());
        return pawn;
    }

    private static Bill_Production ParkaBill(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Build(ThingDef.Named("HandTailoringBench"), -4, 0);
        var bill = Stage.AddBill(bench, "Make_Apparel_Parka");
        bill.repeatMode = AdultMode;
        bill.targetCount = 0;
        bill.includeEquipped = true;
        return bill;
    }

    private static void Wear(
        Pawn pawn
    )
    {
        var parka = (Apparel)ThingMaker.MakeThing(ThingDef.Named("Apparel_Parka"), ThingDefOf.Cloth);
        pawn.apparel.Wear(parka);
    }

    // The label, which has the count and the target: "made/(people+X)"
    private static string InfoOf(
        Bill_Production bill
    )
    {
        Ordo.Tweaks.BillCountCache.Clear();
        return bill.RepeatInfoText;
    }

    // Two adults and a child. Chosen from the bill's menu, where it follows one per person. The bill wants two parkas, or
    // three per person; a parka the child carries doesn't count, and with one on each adult it's done until X goes up.
    private static async Task OnePerAdultScenario(
        ScenarioContext context
    )
    {
        var adults = new[] { context.Colonist(0, 0), context.Colonist(2, 0) };
        var child = ChildAt(context, 4, 0);
        var bill = ParkaBill(context);

        bill.repeatMode = BillRepeatModeDefOf.Forever;
        BillRepeatModeUtility.MakeConfigFloatMenu(bill);
        var menu = Find.WindowStack.Windows.OfType<FloatMenu>().Last();
        var labels = menu.options.Select(option => option.Label).ToList();
        var index = labels.IndexOf(AdultMode.LabelCap);
        context.Check($"the menu has it once, after one per person: {string.Join(", ", labels)}",
            index > 0 && labels.LastIndexOf(AdultMode.LabelCap) == index && labels[index - 1] == PersonMode.LabelCap);
        if (index >= 0)
            menu.options[index].action();
        menu.Close(doCloseSound: false);
        context.Check($"choosing it sets the mode: {bill.repeatMode.defName}", bill.repeatMode == AdultMode);

        context.Check($"it counts the two adults: {InfoOf(bill)}", InfoOf(bill) == "0/(2+0)");
        bill.repeatMode = PersonMode;
        context.Check($"one per person still counts all three: {InfoOf(bill)}", InfoOf(bill) == "0/(3+0)");
        // Children can't wear a parka, but what's carried counts as well
        child.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(ThingDef.Named("Apparel_Parka"), ThingDefOf.Cloth));
        context.Check($"and the child's parka: {InfoOf(bill)}", InfoOf(bill) == "1/(3+0)");

        bill.repeatMode = AdultMode;
        context.Check($"the child's parka doesn't count per adult: {InfoOf(bill)}", InfoOf(bill) == "0/(2+0)");
        context.Check("the bill is to be done", bill.ShouldDoNow());
        Wear(adults[0]);
        context.Check($"one adult dressed: {InfoOf(bill)}", InfoOf(bill) == "1/(2+0)" && bill.ShouldDoNow());
        Wear(adults[1]);
        context.Check($"both dressed, it's done: {InfoOf(bill)}", InfoOf(bill) == "2/(2+0)" && !bill.ShouldDoNow());
        bill.targetCount = 1;
        context.Check($"with one to spare, it's to be done again: {InfoOf(bill)}", InfoOf(bill) == "2/(2+1)" && bill.ShouldDoNow());

        bill.targetCount = 0;
        bill.pauseWhenSatisfied = true;
        bill.unpauseWhenYouHave = -1;
        InfoOf(bill);
        context.Check("satisfied, it pauses", !bill.ShouldDoNow() && bill.paused);

        child.ageTracker.AgeBiologicalTicks = 20L * GenDate.TicksPerYear;
        context.Check($"grown up, the child counts, and so does their parka: {InfoOf(bill)}", InfoOf(bill) == "3/(3+0)");
        await Task.CompletedTask;
    }

    // Nice Bill Tab's + and - change X, below 0 too, as for one per person
    private static Task OnePerAdultNiceBillTab(
        ScenarioContext context
    )
    {
        var bill = ParkaBill(context);
        object[] arguments = [bill, bill.recipe];
        AccessTools.Method("NiceBillTab.TabBillsDrawer:PlusAction").Invoke(null, arguments);
        context.Check($"+ adds one: {bill.targetCount}", bill.targetCount == 1);
        var minus = AccessTools.Method("NiceBillTab.TabBillsDrawer:MinusAction");
        minus.Invoke(null, arguments);
        minus.Invoke(null, arguments);
        context.Check($"- twice goes below 0: {bill.targetCount}", bill.targetCount == -1);
        return Task.CompletedTask;
    }

    // The bill's window shows what one per person's does, for the picture: the count, and who counts as a person
    private static async Task OnePerAdultDraws(
        ScenarioContext context
    )
    {
        context.Colonist(0, 0);
        ChildAt(context, 2, 0);
        var bill = ParkaBill(context);
        var dialog = new Dialog_BillConfig(bill, bill.billStack.billGiver is Thing bench ? bench.Position : IntVec3.Zero);
        Find.WindowStack.Add(dialog);
        try
        {
            await context.Frames(5);
            await context.Screenshot("one_per_adult_dialog");
            context.Check("the window stayed open", Find.WindowStack.IsOpen(dialog));
        }
        finally
        {
            dialog.Close(doCloseSound: false);
        }
    }
}
