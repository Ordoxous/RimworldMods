using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.Tweaks;
using RimWorld;
using Event = UnityEngine.Event;
using EventType = UnityEngine.EventType;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Tools with limits of their own, apart from Simple Sidearms' weapon slots (ToolsSeparateLimits)
public static partial class TweaksScenarios
{
    // Runs with Simple Sidearms' limits as the player has them: separate ones for melee and ranged, by slots, and none on one
    // sidearm's weight. Restored afterwards.
    private static async Task WithSidearmSlots(int total, int melee, Func<Task> run)
    {
        var settings = AccessTools.Property(AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.SimpleSidearms"), "Settings").GetValue(null);
        var values = new Dictionary<string, object>
        {
            ["SeparateModes"] = true,
            ["LimitModeSingleMelee"] = "None",
            ["LimitModeSingleRanged"] = "None",
            ["LimitModeAmountTotal"] = "Slots",
            ["LimitModeAmountMelee"] = "Slots",
            ["LimitModeAmountRanged"] = "None",
            ["LimitModeAmountTotal_Slots"] = total,
            ["LimitModeAmountMelee_Slots"] = melee,
        };
        var was = new Dictionary<string, object>();
        try
        {
            foreach (var (name, value) in values)
            {
                var field = AccessTools.Field(settings.GetType(), name);
                was[name] = field.GetValue(settings);
                field.SetValue(settings, field.FieldType.IsEnum ? Enum.Parse(field.FieldType, (string)value) : value);
            }

            await run();
        }
        finally
        {
            foreach (var (name, value) in was)
            {
                AccessTools.Field(settings.GetType(), name).SetValue(settings, value);
            }
        }
    }

    private static Pawn SidearmCarrier(ScenarioContext context)
    {
        var pawn = context.ArmedWorker(0, 0, WorkTypeDefOf.Hauling);
        pawn.equipment.DestroyAllEquipment();
        pawn.inventory.DestroyAll();
        GiveKnife(pawn);
        return pawn;
    }

    // Two weapon slots, a knife in one and a drill carried: room for a mace. With the setting off, the drill has the slot
    private static Task ToolsLimitsWeaponSlots(ScenarioContext context, bool on) =>
        WithSetting("ToolsSeparateLimits", on ? "true" : "false", () => WithSidearmSlots(2, 2, () =>
        {
            var pawn = SidearmCarrier(context);
            GiveTool(pawn, "AdvancedTool_Drill");
            var mace = PlaceTool(context, "MeleeWeapon_Mace", 3, 0);
            var refusal = PickupRefusal(pawn, mace);
            context.Check($"a mace {(on ? "fits beside" : "is refused because of")} the drill: {refusal ?? "allowed"}", refusal == null == on);
            if (on)
            {
                GiveTool(pawn, "MeleeWeapon_Mace");
                var gladius = PlaceTool(context, "MeleeWeapon_Gladius", 4, 0);
                context.Check($"a third weapon is still refused: {PickupRefusal(pawn, gladius) ?? "allowed"}", PickupRefusal(pawn, gladius) != null);
            }

            return Task.CompletedTask;
        }));

    // The tools' own limits: the auger too heavy at 7 kg and the jackhammer not, and no more than the number set
    private static Task ToolsLimitsOwn(ScenarioContext context) =>
        WithSetting("ToolsMaxMass", "7", () => WithSetting("ToolsCarried", "2", () => WithSidearmSlots(1, 1, () =>
        {
            var pawn = SidearmCarrier(context);
            var auger = PlaceTool(context, "AdvancedTool_PowerAuger", 3, 0);
            var jackhammer = PlaceTool(context, "AdvancedTool_Jackhammer", 4, 0);
            context.Check($"the auger, 8.5 kg, is too heavy: {PickupRefusal(pawn, auger) ?? "allowed"}", PickupRefusal(pawn, auger) != null);
            context.Check($"the jackhammer, 7 kg, isn't, with every weapon slot taken: {PickupRefusal(pawn, jackhammer) ?? "allowed"}", PickupRefusal(pawn, jackhammer) == null);
            GiveTool(pawn, "AdvancedTool_Drill");
            context.Check($"nor beside one tool: {PickupRefusal(pawn, jackhammer) ?? "allowed"}", PickupRefusal(pawn, jackhammer) == null);
            GiveTool(pawn, "DA_MeleeWeapon_Pickaxe");
            context.Check($"beside two, it's refused: {PickupRefusal(pawn, jackhammer) ?? "allowed"}", PickupRefusal(pawn, jackhammer) != null);
            return Task.CompletedTask;
        })));

    // A drill as the pawn's preferred melee weapon is their weapon, and takes a weapon slot
    private static Task ToolsLimitsChosenWeapon(ScenarioContext context) =>
        WithSetting("ToolsSeparateLimits", "true", () => WithSidearmSlots(1, 1, () =>
        {
            var pawn = SidearmCarrier(context);
            pawn.equipment.DestroyAllEquipment();
            var drill = MakeWeapon("AdvancedTool_Drill");
            pawn.equipment.AddEquipment(drill);
            var mace = PlaceTool(context, "MeleeWeapon_Mace", 3, 0);
            context.Check($"a drill in hand for work leaves the slot free: {PickupRefusal(pawn, mace) ?? "allowed"}", PickupRefusal(pawn, mace) == null);
            var memory = SidearmMemory(pawn);
            AccessTools.Method(memory.GetType(), "InformOfAddedPrimary").Invoke(memory, new object[] { drill });
            context.Check($"as their chosen weapon, it takes it: {PickupRefusal(pawn, mace) ?? "allowed"}", PickupRefusal(pawn, mace) != null);
            return Task.CompletedTask;
        }));

    // Every weapon slot taken, and a miner still goes and gets the pickaxe, keeping the knife
    private static Task ToolsLimitsFetchedWithSlotsFull(ScenarioContext context) =>
        WithSetting("ToolsSeparateLimits", "true", () => WithSidearmSlots(1, 1, () => WithWorkPriorities(async () =>
        {
            Stockpile(context, 6, 0);
            var pickaxe = PlaceTool(context, "DA_MeleeWeapon_Pickaxe", 6, 0);
            var miner = context.ArmedWorker(0, 0, WorkTypeDefOf.Mining);
            miner.equipment.DestroyAllEquipment();
            miner.inventory.DestroyAll();
            var knife = GiveKnife(miner);
            Assignments(context).Refresh();
            await context.Until($"the miner picks it up: miner {Stage.Describe(miner)}", () => Carries(miner, pickaxe), 1500);
            context.Check("and keeps the knife", Carries(miner, knife));
        })));

    // Auto Arm asked about a drill: not to be added, nor swapped for the knife a pawn carries. A mace may be added.
    private static Task ToolsLimitsAutoArm(ScenarioContext context) =>
        WithSetting("ToolsSeparateLimits", "true", () => WithSidearmSlots(5, 5, () =>
        {
            var pawn = SidearmCarrier(context);
            var type = AccessTools.TypeByName("AutoArm.Compatibility.SimpleSidearmsCompat");
            var signature = new[] { typeof(Pawn), typeof(ThingWithComps) };
            var add = AccessTools.Method(type, "CreateAddSidearmJob", signature);
            var replace = AccessTools.Method(type, "FindSidearmToReplace", signature);
            context.Check("Auto Arm's methods were found, and patched", new[] { add, replace }.All(method => method != null && Harmony.GetPatchInfo(method)?.Postfixes.Count > 0));
            var drill = PlaceTool(context, "AdvancedTool_Drill", 3, 0);
            var mace = PlaceTool(context, "MeleeWeapon_Mace", 4, 0);
            context.Check("it doesn't add the drill", add.Invoke(null, new object[] { pawn, drill }) == null);
            context.Check("it can add the mace", add.Invoke(null, new object[] { pawn, mace }) is Job);
            var club = GiveTool(pawn, "MeleeWeapon_Club");
            var swapped = replace.Invoke(null, new object[] { pawn, drill });
            context.Check($"it gives up nothing for the drill: {swapped ?? "nothing"} (carrying {club})", swapped == null);
            return Task.CompletedTask;
        }));

    private static List<ThingWithComps> InPanel(Gizmo panel, params string[] lists) =>
        lists.SelectMany(list => (List<ThingWithComps>)AccessTools.Field(panel.GetType(), list).GetValue(panel)).ToList();

    private static Gizmo SidearmsPanel() => Stage.SelectionGizmos().FirstOrDefault(gizmo => gizmo.GetType().Name == "Gizmo_SidearmsList");

    private static Gizmo_Tools ShownToolsPanel() => Stage.SelectionGizmos().OfType<Gizmo_Tools>().FirstOrDefault();

    // Tools in a panel of their own beside the weapons, one that's the chosen weapon back among them; all together with the
    // setting off, and no empty panel
    private static async Task ToolsPanelApart(ScenarioContext context)
    {
        var pawn = SidearmCarrier(context);
        Stage.Select(pawn);
        context.Check("no Tools panel without tools", ShownToolsPanel() == null && SidearmsPanel() != null);
        var drill = GiveTool(pawn, "AdvancedTool_Drill");
        var mace = GiveTool(pawn, "MeleeWeapon_Mace");
        await WithSetting("ToolsSeparateLimits", "true", () =>
        {
            var weapons = InPanel(SidearmsPanel(), "carriedMeleeWeapons", "carriedRangedWeapons");
            var tools = ShownToolsPanel()?.Tools ?? new List<ThingWithComps>();
            context.Check($"the Tools panel has the drill alone: [{string.Join(", ", tools)}]", tools.SequenceEqual(new[] { drill }));
            context.Check($"the sidearms have the mace and not the drill: [{string.Join(", ", weapons)}]", weapons.Contains(mace) && !weapons.Contains(drill));
            var order = Stage.SelectionGizmos().Select(gizmo => gizmo.GetType().Name).ToList();
            context.Check("the Tools panel comes right after the sidearms", order.IndexOf("Gizmo_Tools") == order.IndexOf("Gizmo_SidearmsList") + 1);

            var memory = SidearmMemory(pawn);
            var kind = AccessTools.Method(AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.Extensions"), "toThingDefStuffDefPair").Invoke(null, new object[] { drill });
            AccessTools.Method(memory.GetType(), "SetMeleeWeaponTypeAsPreferred").Invoke(memory, new[] { kind });
            context.Check("as the preferred weapon, the drill is among the weapons", ShownToolsPanel() == null && InPanel(SidearmsPanel(), "carriedMeleeWeapons").Contains(drill));
            AccessTools.Method(memory.GetType(), "UnsetMeleeWeaponPreference").Invoke(memory, null);
            return Task.CompletedTask;
        });
        await WithSetting("ToolsSeparateLimits", "false", () =>
        {
            context.Check("with the setting off, the drill is among the weapons", ShownToolsPanel() == null && InPanel(SidearmsPanel(), "carriedMeleeWeapons").Contains(drill));
            return Task.CompletedTask;
        });
    }

    // Drawn on screen, with a carried tool, one remembered but missing, and three in all
    private static async Task ToolsPanelDraws(ScenarioContext context)
    {
        var pawn = SidearmCarrier(context);
        GiveTool(pawn, "MeleeWeapon_Mace");
        AddAsSidearm(pawn, MakeWeapon("AdvancedTool_Drill"));
        AddAsSidearm(pawn, MakeWeapon("DA_MeleeWeapon_Pickaxe"));
        var lost = MakeWeapon("AdvancedTool_Chisel");
        AddAsSidearm(pawn, lost);
        lost.Destroy();
        await WithSetting("ToolsSeparateLimits", "true", async () =>
        {
            Stage.Select(pawn);
            var panel = ShownToolsPanel();
            context.Check($"two tools carried: {panel?.Tools.Count}", panel?.Tools.Count == 2);
            context.Check($"two rows of two: width {panel?.GetWidth(500f)}", panel?.GetWidth(500f) == 75f);
            await context.Step(120);
            ScreenshotTaker.TakeNonSteamShot("tools_panel_draws");
            await context.Step(30);
            context.Check("the pawn is still selected after drawing", Find.Selector.IsSelected(pawn));

            // As Simple Sidearms' own buttons: a right click drops it, a left click makes it the preferred melee weapon
            var dropped = ShownToolsPanel().Tools[1];
            await ClickPanel(context, ShownToolsPanel(), 1, button: 1);
            context.Check($"a right click on the second tool drops {dropped}", !Carries(pawn, dropped));
            var kept = ShownToolsPanel().Tools.Single();
            await ClickPanel(context, ShownToolsPanel(), 0, button: 0);
            context.Check($"a left click makes {kept} a weapon, shown among them", InPanel(SidearmsPanel(), "carriedMeleeWeapons").Contains(kept) && !(ShownToolsPanel()?.Tools.Contains(kept) ?? false));
        });
    }

    // Presses a mouse button on the panel's nth icon in a window of the test's own, and hands over the click as the gizmo grid does
    private static async Task ClickPanel(ScenarioContext context, Gizmo_Tools panel, int index, int button)
    {
        var window = new PanelProbeWindow(panel, new UnityEngine.Vector2(18f + 33f * (index % 2), 18f + 33f * (index / 2)), button);
        Find.WindowStack.Add(window);
        try
        {
            for (var frames = 0; frames < 120 && !window.Done; frames++)
            {
                await Task.Delay(16);
            }
        }
        finally
        {
            window.Close(false);
        }

        context.Check($"button {button} on icon {index} was a click", window.Clicked);
    }

    private sealed class PanelProbeWindow : Window
    {
        public bool Clicked;
        public bool Done;
        private readonly Gizmo_Tools panel;
        private readonly UnityEngine.Vector2 at;
        private readonly int button;
        private int step;

        public PanelProbeWindow(Gizmo_Tools panel, UnityEngine.Vector2 at, int button)
        {
            this.panel = panel;
            this.at = at;
            this.button = button;
            doCloseX = false;
            absorbInputAroundWindow = false;
        }

        public override UnityEngine.Vector2 InitialSize => new(200f, 160f);

        // A press, then its release. hotControl is set meanwhile: without it, the engine ignores mouse events while the real
        // mouse is outside the window
        public override void DoWindowContents(UnityEngine.Rect inRect)
        {
            if (Done || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var real = Event.current;
            var hot = UnityEngine.GUIUtility.hotControl;
            UnityEngine.GUIUtility.hotControl = 0x0D1;
            var type = step++ == 0 ? EventType.MouseDown : EventType.MouseUp;
            Event.current = new Event { type = type, rawType = type, button = button, mousePosition = at };
            try
            {
                if (panel.GizmoOnGUI(UnityEngine.Vector2.zero, 500f, default).State == GizmoState.Interacted)
                {
                    Clicked = true;
                    panel.ProcessInput(new Event { type = type, button = button });
                }
            }
            finally
            {
                Event.current = real;
                UnityEngine.GUIUtility.hotControl = hot;
                Done = step == 2;
            }
        }
    }
}
