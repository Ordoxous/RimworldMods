using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// CompactMechaWeaponChanger.xml: a 1x1 def inheriting Mecha Weapon Changer's. The mod's types are reached by reflection
public static partial class TweaksScenarios
{
    private const string CompactChangerDef = "Ordo_CompactMechaWeaponChanger";

    private static ThingDef AutopistolDef => DefDatabase<ThingDef>.GetNamed("Gun_Autopistol");

    private static Task CompactMechaWeaponChangerDef(
        ScenarioContext context
    )
    {
        var original = Thing(context, "MechaWeaponChanger");
        var compact = Thing(context, CompactChangerDef);
        if (original == null || compact == null)
        {
            return Task.CompletedTask;
        }

        context.Check($"it's 1x1: {compact.size}", compact.size == new IntVec2(1, 1));
        context.Check($"it uses the mod's building class: {compact.thingClass?.Name}", compact.thingClass == original.thingClass);
        context.Check($"its interaction cell is in front: {compact.interactionCellOffset}", compact.hasInteractionCell && compact.interactionCellOffset == new IntVec3(0, 0, 1));
        context.Check($"it holds 10 weapons: {compact.building.maxItemsInCell} per cell", compact.building.maxItemsInCell * compact.size.Area == 10);
        context.Check($"it's built from the Biotech tab: {compact.designationCategory?.defName}", compact.designationCategory == original.designationCategory && compact.designationCategory != null);
        context.Check($"it has the original's comps: [{string.Join(", ", compact.comps.Select(comp => comp.compClass?.Name))}]",
            original.comps.All(comp => compact.comps.Any(other => other.compClass == comp.compClass)));
        context.Check($"it costs the same: [{string.Join(", ", compact.costList.Select(cost => cost.Summary))}]",
            compact.costList.Count == original.costList.Count && original.costList.All(cost => compact.costList.Any(other => other.thingDef == cost.thingDef && other.count == cost.count)));
        context.Check($"it takes the original's storage filter: {compact.building.fixedStorageSettings?.filter?.Summary}",
            compact.building.fixedStorageSettings?.filter?.Allows(AutopistolDef) == true && compact.building.fixedStorageSettings.filter.Allows(ThingDefOf.Steel) == false);
        context.Check($"it's minifiable with the original: {compact.Minifiable} / {original.Minifiable}", compact.Minifiable == original.Minifiable);
        context.Check($"it draws smaller than the original: {compact.graphicData.drawSize} / {original.graphicData.drawSize}", compact.graphicData.drawSize.x < original.graphicData.drawSize.x);
        return Task.CompletedTask;
    }

    // A queued mech walks to the interaction cell of a built, powered one and leaves with the stored weapon; its own goes in
    private static async Task CompactMechaWeaponChangerSwaps(
        ScenarioContext context
    )
    {
        var def = Thing(context, CompactChangerDef);
        if (def == null)
        {
            return;
        }

        var changer = context.Build(def, 0, 0, Rot4.South, powered: true);
        context.Check($"the interaction cell is south of it: {changer.InteractionCell - changer.Position}", changer.InteractionCell == changer.Position + IntVec3.South);

        var mechanitor = context.Mechanitor(-12, 6);
        var mech = context.ControlledMech("Mech_Militor", mechanitor, 6, -6);
        var oldWeapon = mech.equipment.Primary;
        var weapon = ThingMaker.MakeThing(AutopistolDef);
        var container = (ThingOwner)Traverse.Create(changer).Field("innerContainer").GetValue();
        context.Check("the weapon is stored in it", container.TryAdd(weapon));

        AccessTools.Method(changer.GetType(), "EnqueueAssignment").Invoke(changer, new object[] { mech, weapon });
        Traverse.Create(changer).Field("launch").SetValue(true);
        var queued = (IList)Traverse.Create(Traverse.Create(changer).Field("mecha").GetValue()).Property("AssignedPawnsForReading").GetValue();
        context.Check($"the mech is queued: {queued?.Count ?? 0}", queued?.Contains(mech) == true);

        var walked = false;
        await context.Until($"the mech takes the autopistol: {Stage.Describe(mech)}, holding {mech.equipment.Primary?.def.defName ?? "nothing"}", () =>
        {
            walked |= mech.Position == changer.InteractionCell;
            return mech.equipment.Primary == weapon;
        }, 2500);
        context.Check("it stood on the interaction cell", walked);
        // Built-in mech weapons are destroyOnDrop, so the mod's drop destroys them; anything else goes into storage
        context.Check($"its old weapon went into storage, or was destroyed as destroyOnDrop: {oldWeapon?.def.defName ?? "none"}, destroyOnDrop {oldWeapon?.def.destroyOnDrop}, destroyed {oldWeapon?.Destroyed}",
            oldWeapon == null || container.Contains(oldWeapon) || (oldWeapon.def.destroyOnDrop && oldWeapon.Destroyed));
        context.Check($"the queue is empty: {queued.Count}", queued.Count == 0);
    }
}
