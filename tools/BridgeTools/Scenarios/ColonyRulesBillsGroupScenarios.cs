using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NiceBillTab;
using Ordo.BillPolicies;
using Ordo.BillThings;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public static class ColonyRulesBillsGroupScenarios
{
    // Suites: "groups" for bill groups in the queue, "recipes" for the recipe list's groups, "save" for saves and
    // settings from Crafting Policies, the mod the policies were in before
    public static readonly List<Scenario> All = new()
    {
        new("groups_make_and_leave", "groups crafting", MakeAndLeave, requiresMod: "Andromeda.NiceBillTab"),
        new("groups_drop", "groups crafting", Dropping, requiresMod: "Andromeda.NiceBillTab"),
        new("groups_drag", "groups ui crafting", Dragging, requiresMod: "Andromeda.NiceBillTab", needsWindow: true),
        new("groups_copy_paste", "groups crafting", CopyPaste, requiresMod: "Andromeda.NiceBillTab"),
        new("groups_automatic", "groups crafting", Automatic, requiresMod: "Andromeda.NiceBillTab"),
        new("groups_deleted_bills", "groups crafting", DeletedBills, requiresMod: "Andromeda.NiceBillTab"),
        new("groups_saved", "groups save crafting", Saved, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_types", "recipes crafting", Types, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_tree_keeps_all", "recipes crafting", TreeKeepsAll, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_add_all", "recipes groups crafting", AddAll, requiresMod: "Andromeda.NiceBillTab"),
        new("save_old_policies_class", "save crafting", OldPoliciesClass, requiresMod: "Andromeda.NiceBillTab"),
        new("save_old_library", "save crafting", OldLibrary, requiresMod: "Memegoddess.EverybodyGetsOne,Andromeda.NiceBillTab"),
    };

    private static BillGroups Groups => BillGroups.Instance;

    private static Building_WorkTable Bench(
        ScenarioContext context,
        string def = "FueledSmithy",
        int x = 0
    ) => (Building_WorkTable)context.Build(ThingDef.Named(def), x, 0);

    // a, b, c... in the order of the names, all knives
    private static List<Bill> Knives(
        Building_WorkTable bench,
        int count
    )
    {
        for (var i = 0; i < count; i++)
        {
            var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("Make_MeleeWeapon_Knife").MakeNewBill();
            bill.RenamableLabel = ((char)('a' + i)).ToString();
            bench.BillStack.AddBill(bill);
        }

        return bench.BillStack.Bills.ToList();
    }

    // "a [b c] d": the queue, with groups in brackets
    private static string Show(
        Building_WorkTable bench
    )
    {
        var text = "";
        BillGroup open = null;
        foreach (var bill in bench.BillStack.Bills)
        {
            var group = Groups.Of(bill);
            if (group != open)
                text += (open != null ? "]" : "") + (text == "" ? "" : " ") + (group != null ? "[" : "");
            else if (text != "")
                text += " ";
            open = group;
            text += ((Bill_Production)bill).RenamableLabel;
        }

        return text + (open != null ? "]" : "");
    }

    private static void Expect(
        ScenarioContext context,
        string when,
        Building_WorkTable bench,
        string expected
    )
    {
        Groups.Tidy(bench.BillStack);
        var shown = Show(bench);
        context.Check($"{when}: {expected}, is {shown}", shown == expected);
    }

    private static Task MakeAndLeave(
        ScenarioContext context
    )
    {
        var bench = Bench(context);
        var bills = Knives(bench, 5);
        var group = Groups.Make("test", [bills[3], bills[1]]);
        Expect(context, "b and d grouped go together at b", bench, "a [b d] c e");
        Groups.Add(group, bills[0]);
        Expect(context, "a added goes to the end of the group", bench, "[b d a] c e");
        Groups.Leave(bills[3]);
        Expect(context, "d, from the middle, leaves to after the group", bench, "[b a] d c e");
        BillGroups.Move(bench.BillStack, [bills[4]], bills[1], true);
        Expect(context, "a bill put between two of a group joins it", bench, "[b e a] d c");
        BillGroups.Move(bench.BillStack, [bills[4], bills[0]], bills[2], true);
        Expect(context, "scattered by something else, bills keep their group and places", bench, "[b] d c [e a]");
        Groups.Gather(group);
        Expect(context, "brought together again", bench, "[b e a] d c");
        Groups.Ungroup(group);
        Expect(context, "ungrouped, in the same order", bench, "b e a d c");
        return Task.CompletedTask;
    }

    // What the mouse does, without the mouse: the drop is worked out from the card it's over
    private static Task Dropping(
        ScenarioContext context
    )
    {
        var bench = Bench(context);
        var bills = Knives(bench, 6);
        var stack = bench.BillStack;
        var group = Groups.Make("test", [bills[2], bills[3]]);
        void DropOn(
            string what,
            int dragged,
            int over,
            float? inHeader,
            bool wholeGroup,
            string expected
        )
        {
            var shown = stack.Bills.ToList();
            var sections = QueueGroups.Build(shown, bench, QueueGrouping.Mine);
            QueueGroups.SetSections(sections);
            var pressed = wholeGroup ? sections.First(section => section.Bills.Contains(shown[dragged])) : null;
            if (QueueGroups.FindDrop(shown, dragged, pressed, over, inHeader, QueueGrouping.Mine) is { } drop)
                QueueGroups.Apply(stack, shown[dragged], pressed, drop);
            Expect(context, what, bench, expected);
        }

        Expect(context, "at first", bench, "a b [c d] e f");
        DropOn("a on the group's header joins it, first", 0, 2, 12f, false, "b [a c d] e f");
        DropOn("a on the top edge of its group's header goes above it", 1, 1, 2f, false, "b a [c d] e f");
        DropOn("f on d joins, before d", 5, 3, null, false, "b a [c f d] e");
        DropOn("f on e leaves, after e", 3, 5, null, false, "b a [c d] e f");
        DropOn("the group on b goes above b", 2, 0, null, true, "[c d] b a e f");
        DropOn("the group below everything goes last", 0, 6, null, true, "b a e f [c d]");
        DropOn("d below everything leaves the group", 5, 6, null, false, "b a e f [c] d");
        DropOn("the group on itself stays", 4, 4, null, true, "b a e f [c] d");
        Groups.Add(group, bills[3]);
        var second = Groups.Make("second", [bills[1], bills[0]]);
        Expect(context, "two groups", bench, "[b a] e f [c d]");
        DropOn("a group dropped into another goes past it, not into it", 0, 4, null, true, "e f [c d] [b a]");
        group.collapsed = true;
        DropOn("a bill dropped on a collapsed group's header goes to its end", 0, 2, 12f, false, "f [c d e] [b a]");
        Groups.Ungroup(second);
        Groups.Ungroup(group);
        return Task.CompletedTask;
    }

    // Plays mouse events through Nice Bill Tab's own queue, in a window of its own
    private class DragWindow(
        Building_WorkTable bench
    ) : Window
    {
        public readonly Queue<(EventType type, Func<Vector2> at)> Events = new();
        public Exception Failed;

        public override Vector2 InitialSize => new(440f, 700f);

        public override void DoWindowContents(
            Rect inRect
        )
        {
            if (Event.current.type != EventType.repaint)
                return;
            var real = Event.current;
            var hot = GUIUtility.hotControl;
            try
            {
                TabBillsDrawer.LastSelTable = bench;
                TabBillsDrawer.DrawBillQueue(bench.BillStack.Bills, 0f, 392f, null);
                if (Events.Count == 0)
                    return;
                var (type, at) = Events.Dequeue();
                // Without a hot control, the engine ignores mouse events while the real mouse is outside the window
                GUIUtility.hotControl = 0x0D2;
                Event.current = new Event { type = type, rawType = type, button = 0, mousePosition = at() };
                TabBillsDrawer.DrawBillQueue(bench.BillStack.Bills, 0f, 392f, null);
            }
            catch (Exception exception)
            {
                Failed = exception;
                Events.Clear();
            }
            finally
            {
                Event.current = real;
                GUIUtility.hotControl = hot;
            }
        }
    }

    private static async Task Dragging(
        ScenarioContext context
    )
    {
        var bench = Bench(context);
        var bills = Knives(bench, 5);
        Groups.Make("test", [bills[1], bills[2]]);
        var grouping = BillThingsMod.Settings.grouping;
        var lastBench = TabBillsDrawer.LastSelTable;
        var window = new DragWindow(bench);
        try
        {
            BillThingsMod.Settings.grouping = QueueGrouping.Mine;
            Find.WindowStack.Add(window);
            await context.Frames(3);

            async Task Drag(
                string what,
                Func<Vector2> from,
                Func<Vector2> to,
                string expected
            )
            {
                window.Events.Enqueue((EventType.mouseDown, from));
                window.Events.Enqueue((EventType.mouseDrag, to));
                window.Events.Enqueue((EventType.mouseUp, to));
                await context.Soon($"the window took the mouse events ({what})", () => window.Events.Count == 0);
                await context.Frames(2);
                Expect(context, what, bench, expected);
            }

            // Pixels down a card, whose height includes its group's header
            Func<Vector2> On(
                int index,
                float down
            ) => () => new Vector2(120f, Drawer.CardHeights()[index].Item1 + down);

            Expect(context, "at first", bench, "a [b c] d e");
            await Drag("the header dragged onto the last bill takes the group there", On(1, 14f), On(4, 30f), "a d e [b c]");
            await Drag("a bill dragged onto the header joins", On(0, 30f), On(3, 18f), "d e [a b c]");
            await Drag("a bill dragged out of the group leaves it", On(4, 30f), On(0, 30f), "c d e [a b]");
            context.Check($"nothing threw: {window.Failed}", window.Failed == null);
        }
        finally
        {
            window.Close(false);
            BillThingsMod.Settings.grouping = grouping;
            TabBillsDrawer.LastSelTable = lastBench;
        }
    }

    private static Task CopyPaste(
        ScenarioContext context
    )
    {
        var smithy = Bench(context, x: -5);
        var other = Bench(context, x: 0);
        var tailor = Bench(context, "HandTailoringBench", 5);
        var bills = Knives(smithy, 3);
        ((Bill_Production)bills[1]).targetCount = 7;
        Groups.Make("kit", [bills[0], bills[1]]);
        BillGroups.Copy("kit", [bills[0], bills[1]]);
        var pasted = Groups.Paste(other);
        context.Check($"another smithy gets the group: {pasted?.name}, {other.BillStack.Count} bills", pasted is { name: "kit" } && other.BillStack.Count == 2 && pasted.bills.Count == 2);
        context.Check("with the bills' settings", ((Bill_Production)other.BillStack[1]).targetCount == 7);
        context.Check("as bills of its own", !other.BillStack.Bills.Intersect(smithy.BillStack.Bills).Any()
            && other.BillStack.Bills.Concat(smithy.BillStack.Bills).Select(bill => bill.GetUniqueLoadID()).Distinct().Count() == 5);
        context.Check("a tailoring bench can make none of them, and gets nothing", Groups.Paste(tailor) == null && tailor.BillStack.Count == 0);
        return Task.CompletedTask;
    }

    private static Task Automatic(
        ScenarioContext context
    )
    {
        var bench = Bench(context, "HandTailoringBench");
        foreach (var recipe in new[] { "Make_Apparel_Parka", "Make_Apparel_BasicShirt", "Make_Apparel_Duster", "Make_Apparel_Pants" })
            bench.BillStack.AddBill(DefDatabase<RecipeDef>.GetNamed(recipe).MakeNewBill());
        var before = bench.BillStack.Bills.ToList();
        var sections = QueueGroups.Build(before, bench, QueueGrouping.Product);
        context.Check($"kinds that are apart make no groups: {sections.Count}", sections.Count == 0);
        context.Check("and nothing was reordered", bench.BillStack.Bills.SequenceEqual(before));
        QueueGroups.Sort(bench, QueueGrouping.Product);
        context.Check($"sorted: {string.Join(", ", bench.BillStack.Bills.Select(bill => bill.recipe.defName))}",
            bench.BillStack.Bills.SequenceEqual([before[0], before[2], before[1], before[3]]));
        sections = QueueGroups.Build(bench.BillStack.Bills, bench, QueueGrouping.Product);
        context.Check($"then outer and skin: {string.Join(" / ", sections.Select(section => section.Label))}",
            sections.Count == 2 && sections[0].Label.Contains("outer") && sections[1].Label.Contains("skin"));

        var policies = CraftingPolicies.Instance;
        var nextId = policies.NextId;
        var policy = policies.MakeNew("grouped");
        try
        {
            foreach (var bill in bench.BillStack.Bills.Skip(1).Take(2).Cast<Bill_Production>())
                policies.Assign(bill, policy);
            sections = QueueGroups.Build(bench.BillStack.Bills, bench, QueueGrouping.Policy);
            context.Check($"by policy: {string.Join(" / ", sections.Select(section => section.Label + " " + section.Bills.Count))}",
                sections.Count == 1 && sections[0].Label == "grouped" && sections[0].Bills.Count == 2);
        }
        finally
        {
            policies.Delete(policy);
            policies.NextId = nextId;
        }

        return Task.CompletedTask;
    }

    private static Task DeletedBills(
        ScenarioContext context
    )
    {
        var bench = Bench(context);
        var bills = Knives(bench, 3);
        var group = Groups.Make("test", bills);
        bench.BillStack.Delete(bills[1]);
        Groups.Tidy(bench.BillStack);
        context.Check("a deleted bill is out of its group", group.bills.Count == 2 && Groups.Of(bills[1]) == null);
        bench.Destroy();
        Groups.Tidy(null);
        context.Check("with the bench gone, so is the group", !Groups.All.Contains(group) && Groups.Of(bills[0]) == null);
        return Task.CompletedTask;
    }

    private static void Scribed(
        Action save,
        Action load,
        string xml = null
    )
    {
        var path = Path.Combine(Path.GetTempPath(), "ordo_billthings_test.xml");
        try
        {
            if (xml != null)
                File.WriteAllText(path, xml);
            else
            {
                Scribe.saver.InitSaving(path, "test");
                save();
                Scribe.saver.FinalizeSaving();
            }

            Scribe.loader.InitLoading(path);
            load();
            Scribe.loader.FinalizeLoading();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Task Saved(
        ScenarioContext context
    )
    {
        var bench = Bench(context);
        var bills = Knives(bench, 3);
        Groups.Make("kept", [bills[0], bills[2]]).collapsed = true;
        var stack = bench.BillStack;
        var saved = Groups;
        BillStack loadedStack = null;
        BillGroups loaded = null;
        Scribed(() =>
        {
            Scribe_Deep.Look(ref stack, "stack", bench);
            Scribe_Deep.Look(ref saved, "groups", Current.Game);
        }, () =>
        {
            Scribe_Deep.Look(ref loadedStack, "stack", bench);
            Scribe_Deep.Look(ref loaded, "groups", Current.Game);
        });
        var group = loaded?.All.FirstOrDefault(old => old.name == "kept");
        context.Check($"saved and loaded with its name, bills and collapsed: {group?.bills.Count}", group is { collapsed: true } && group.bills.Count == 2);
        context.Check("the bills are the loaded bench's own", group != null && loadedStack != null && group.bills.SequenceEqual([loadedStack[0], loadedStack[1]])
            && loaded.Of(loadedStack[0]) == group && loaded.Of(loadedStack[2]) == null);
        return Task.CompletedTask;
    }

    private static Task Types(
        ScenarioContext context
    )
    {
        foreach (var (recipe, expected) in new[]
                 {
                     ("Make_Apparel_Parka", "outer"), ("Make_Apparel_BasicShirt", "skin"), ("Make_Apparel_Tuque", "headgear"),
                     ("Make_MeleeWeapon_LongSword", "sharp"), ("Make_MeleeWeapon_Mace", "blunt"), ("Make_Gun_SniperRifle", "long range"),
                     ("Make_Gun_PumpShotgun", "short range"), ("Make_Weapon_GrenadeFrag", "thrown"),
                     ("Make_BionicEye", "head"), ("Make_BionicArm", "arms"), ("Make_BionicLeg", "legs"), ("Make_BionicHeart", "torso"),
                     ("CookMealSimple", "meals"),
                 })
        {
            var def = DefDatabase<RecipeDef>.GetNamedSilentFail(recipe);
            var label = def == null ? "no such recipe" : RecipeTypes.Label(RecipeTypes.PathOf(def));
            context.Check($"{recipe} is {expected}: {label}", label.ToLower().Contains(expected));
        }

        return Task.CompletedTask;
    }

    private static Task TreeKeepsAll(
        ScenarioContext context
    )
    {
        foreach (var bench in DefDatabase<ThingDef>.AllDefs.Where(def => def.IsWorkTable && !def.AllRecipes.NullOrEmpty()))
        {
            var holders = bench.AllRecipes.Distinct().Select(recipe => new RecipeHolder(recipe.LabelCap, recipe)).ToList();
            var listed = RecipeGroups.RecipesIn(RecipeGroups.Build(holders)).ToList();
            context.Check($"{bench.defName}: {holders.Count} recipes, {listed.Count} in the groups", listed.Count == holders.Count && !holders.Except(listed).Any());
        }

        return Task.CompletedTask;
    }

    private static Task AddAll(
        ScenarioContext context
    )
    {
        var bench = Bench(context, "HandTailoringBench");
        var holders = bench.def.AllRecipes.Where(recipe => recipe.AvailableNow).Distinct().Select(recipe => new RecipeHolder(recipe.LabelCap, recipe)).ToList();
        var outer = RecipeGroups.Build(holders).Children[ThingCategoryDefOf.Apparel].Children.First(pair => pair.Key.label.Contains("outer")).Value;
        bench.BillStack.AddBill(outer.Recipes[0].recipe.MakeNewBill());
        var missing = RecipeGroups.Missing(outer, bench);
        context.Check($"all but the one there's a bill for: {missing.Count} of {outer.Recipes.Count}", missing.Count == outer.Recipes.Count - 1 && !missing.Contains(outer.Recipes[0]));
        var grouping = BillThingsMod.Settings.grouping;
        try
        {
            var group = RecipeGroups.AddAll(bench, missing, "Outer");
            context.Check("added as one group", group?.bills.Count == missing.Count && bench.BillStack.Count == missing.Count + 1);
            context.Check("nothing left to add", RecipeGroups.Missing(outer, bench).Count == 0);
        }
        finally
        {
            QueueGroups.SetGrouping(grouping);
        }

        return Task.CompletedTask;
    }

    // As Crafting Policies wrote it: the class keeps its old name, or every save's policies would be lost
    private static Task OldPoliciesClass(
        ScenarioContext context
    )
    {
        GameComponent loaded = null;
        Scribed(null, () => Scribe_Deep.Look(ref loaded, "li", Current.Game), """
            <?xml version="1.0" encoding="utf-8"?>
            <test><li Class="Ordo.BillPolicies.CraftingPolicies"><policies><li><id>3</id><label>Old one</label>
            <settings><repeatMode>TargetCount</repeatMode><qualityRange>Good~Legendary</qualityRange></settings>
            <perBill><li>TargetCount</li></perBill><newBills /><bills /></li></policies><nextId>4</nextId></li></test>
            """);
        var policy = (loaded as CraftingPolicies)?.All.FirstOrDefault();
        context.Check($"an old save's policies load: {policy?.label}, {policy?.settings.repeatMode?.defName}, {policy?.settings.qualityRange}",
            policy is { label: "Old one" } && policy.settings.repeatMode == BillRepeatModeDefOf.TargetCount && policy.settings.qualityRange.min == QualityCategory.Good);
        return Task.CompletedTask;
    }

    // The profile's config has Crafting Policies' settings file, with one entry in another mod's repeat mode
    private static Task OldLibrary(
        ScenarioContext context
    )
    {
        var old = LoadedModManager.GetSettingsFilename("BillPolicies", "BillPoliciesMod");
        if (!File.Exists(old))
        {
            context.NotChecked("this profile has no settings from Crafting Policies");
            return Task.CompletedTask;
        }

        var library = LoadedModManager.ReadModSettings<BillPoliciesSettings>("BillPolicies", "BillPoliciesMod").library;
        context.Check($"the old file reads: {library.Count}", library.Count > 0);
        foreach (var entry in library)
        {
            var kept = BillThingsMod.Settings.library.FirstOrDefault(now => now.label == entry.label);
            context.Check($"{entry.label} came over, with its modes: {kept?.settings.repeatMode?.defName}, {kept?.settings.storeMode?.defName}",
                kept?.settings.repeatMode != null && kept.settings.repeatMode == entry.settings.repeatMode && kept.settings.storeMode == entry.settings.storeMode);
        }

        return Task.CompletedTask;
    }
}
