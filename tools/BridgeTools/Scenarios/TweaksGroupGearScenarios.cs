using System;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.Tweaks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// GroupGear: as GroupStorage, for apparel and weapons, which are gathered by category. Small shelves of three items.
public static partial class TweaksScenarios
{
    private static ThingDef Gear(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

    private static Building_Storage GearShelf(ScenarioContext context, int x, int z)
    {
        var shelf = GroupShelf(context, x, z);
        shelf.settings.filter.SetAllow(ThingCategoryDefOf.Apparel, true);
        shelf.settings.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
        return shelf;
    }

    private static Thing PlaceGear(ScenarioContext context, string defName, int x, int z)
    {
        var def = Gear(defName);
        return context.Place(def, x, z, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
    }

    private static int HeldKind(Building_Storage shelf, string category) =>
        shelf.slotGroup.HeldThings.Count(thing => Ordo.Tweaks.GroupStorage.KeyOf(thing.def).defName == category);

    // Auto Arm, where it's loaded, has colonists take the weapons off the shelves as their own
    private static async Task WithoutAutoArm(Func<Task> run)
    {
        var settings = AccessTools.TypeByName("AutoArm.AutoArmMod") is { } mod ? AccessTools.Field(mod, "settings").GetValue(null) : null;
        if (settings == null)
        {
            await run();
            return;
        }

        var enabled = AccessTools.Field(settings.GetType(), "modEnabled");
        var was = enabled.GetValue(settings);
        enabled.SetValue(settings, false);
        try
        {
            await run();
        }
        finally
        {
            enabled.SetValue(settings, was);
        }
    }

    private static Task GroupGearCategories(ScenarioContext context)
    {
        foreach (var (defName, expected) in new[]
                 {
                     ("Apparel_SimpleHelmet", "Headgear"), ("Apparel_Tuque", "Headgear"), ("Apparel_FlakVest", "ApparelArmor"),
                     ("Apparel_Parka", "Apparel"), ("Apparel_ShieldBelt", "Apparel"), ("MeleeWeapon_Knife", "WeaponsMelee"),
                     ("Gun_Revolver", "WeaponsRanged"), ("Weapon_GrenadeFrag", "WeaponsRanged"),
                     // Weapons too, but they stack
                     ("WoodLog", "WoodLog"), ("Beer", "Beer")
                 })
        {
            var key = Ordo.Tweaks.GroupStorage.KeyOf(Gear(defName)).defName;
            context.Check($"{defName} goes with {key}, expected {expected}", key == expected);
        }

        var loose = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.IsApparel && def.category == ThingCategory.Item && def.EverHaulable && def.stackLimit == 1 && Ordo.Tweaks.GroupStorage.KeyOf(def) is ThingDef)
            .Select(def => def.defName).ToList();
        context.Check($"all apparel has a category: {string.Join(", ", loose)}", loose.Count == 0);
        return Task.CompletedTask;
    }

    // Different guns count as one kind, and the knife has nowhere to go
    private static Task GroupGearGathers(ScenarioContext context) => WithoutAutoArm(() => WithSetting("GroupGear", "true", async () =>
    {
        var fewer = GearShelf(context, -3, 0);
        var more = GearShelf(context, 3, 0);
        PlaceGear(context, "Gun_Revolver", -3, 0);
        PlaceGear(context, "MeleeWeapon_Knife", -3, 0);
        PlaceGear(context, "Gun_BoltActionRifle", 3, 0);
        PlaceGear(context, "Gun_Autopistol", 3, 0);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        await context.Until("the guns are all on the shelf that had more", () => HeldKind(more, "WeaponsRanged") == 3, 2500);
        context.Check($"the knife stays: {Contents(fewer)}", HeldKind(fewer, "WeaponsMelee") == 1);
        await context.Step(GroupStoragePlanTicks);
        context.Check("and nothing more to group", GroupCandidates(hauler).Count == 0);
    }));

    // Full shelves, each with a piece that belongs on the other. Once by a colonist, and once by a lifter given the job.
    private static Task GroupGearSwaps(ScenarioContext context) => WithSetting("GroupGear", "true", async () =>
    {
        var clothes = GearShelf(context, -3, 0);
        var helmets = GearShelf(context, 3, 0);
        PlaceGear(context, "Apparel_Parka", -3, 0);
        PlaceGear(context, "Apparel_Pants", -3, 0);
        PlaceGear(context, "Apparel_SimpleHelmet", -3, 0);
        PlaceGear(context, "Apparel_Tuque", 3, 0);
        PlaceGear(context, "Apparel_SimpleHelmet", 3, 0);
        PlaceGear(context, "Apparel_Duster", 3, 0);
        var hauler = context.Worker(0, -4, GroupGiver.def.workType);
        // Or they put on what suits them
        hauler.mindState.nextApparelOptimizeTick = int.MaxValue;
        var swapped = false;
        bool Sorted() => HeldKind(clothes, "Apparel") == 3 && HeldKind(helmets, "Headgear") == 3;
        await context.Until("clothes and helmets are each on a shelf of their own", () =>
        {
            swapped |= hauler.CurJobDef?.defName == "Ordo_SwapStoredStacks";
            return Sorted();
        }, 2500, 10);
        context.Check("by swapping", swapped);
        await context.Step(GroupStoragePlanTicks);
        context.Check("and nothing more to group", GroupCandidates(hauler).Count == 0);

        context.Check($"all six are there: {Contents(clothes)} / {Contents(helmets)}", clothes.slotGroup.HeldThings.Count() + helmets.slotGroup.HeldThings.Count() == 6);

        hauler.drafter.Drafted = true;
        clothes.slotGroup.HeldThings.First().Destroy();
        helmets.slotGroup.HeldThings.First().Destroy();
        var stray = PlaceGear(context, "Apparel_Tuque", -3, 0);
        PlaceGear(context, "Apparel_Parka", 3, 0);
        context.Check($"mixed again: {Contents(clothes)} / {Contents(helmets)}", !Sorted());
        var lifter = context.ControlledMech("Mech_Lifter", context.Mechanitor(-8, 6), 0, 4);
        await context.Step(GroupStoragePlanTicks);
        var job = GroupGiver.JobOnThing(lifter, stray);
        context.Check($"a lifter is given a swap: {job}", job?.def.defName == "Ordo_SwapStoredStacks");
        lifter.jobs.StartJob(job, JobCondition.InterruptForced);
        await context.Until("the lifter sorts them", Sorted, 2500, 10);
    });

    private static Task GroupGearStays(ScenarioContext context) => WithoutAutoArm(async () =>
    {
        var steel = ThingDefOf.Steel;
        var fewer = GearShelf(context, -3, 0);
        fewer.settings.filter.SetAllow(steel, true);
        // Two on the left, so that one may be refused and the other not
        var worn = PlaceGear(context, "Gun_Revolver", -3, 0);
        var sound = PlaceGear(context, "Gun_Revolver", -3, 0);
        var metal = context.Place(steel, -3, 0, stackCount: 10);
        worn.HitPoints = worn.MaxHitPoints / 5;
        sound.HitPoints = sound.MaxHitPoints;
        var wide = GroupContainer(context, "Shelf", 3, 0);
        wide.settings.filter.SetAllow(ThingCategoryDefOf.Weapons, true);
        wide.settings.filter.SetAllow(steel, true);
        var cells = wide.slotGroup.CellsList;
        var origin = context.Cell(0, 0);
        for (var i = 0; i < 3; i++)
        {
            PlaceGear(context, "Gun_BoltActionRifle", cells[0].x - origin.x, cells[0].z - origin.z);
        }

        context.Place(steel, cells[1].x - origin.x, cells[1].z - origin.z, stackCount: 75);
        var hauler = context.Colonist(0, -4);

        async Task<bool> Found(Thing thing)
        {
            await context.Step(GroupStoragePlanTicks);
            return GroupCandidates(hauler).Contains(thing) && GroupGiver.JobOnThing(hauler, thing) != null;
        }

        await WithSetting("GroupStorage", "true", () => WithSetting("GroupGear", "true", async () =>
        {
            context.Check("both guns would go", await Found(worn) && await Found(sound));
            wide.settings.filter.AllowedHitPointsPercents = new FloatRange(0.5f, 1f);
            context.Check("not the worn one where only sound ones are taken", !await Found(worn));
            context.Check("and asking about it doesn't hold back the sound one", GroupGiver.JobOnThing(hauler, worn) == null && GroupGiver.JobOnThing(hauler, sound) != null);
            wide.settings.filter.AllowedHitPointsPercents = FloatRange.ZeroToOne;
            wide.settings.Priority = StoragePriority.Low;
            context.Check("not to a lower priority", !await Found(sound));
            wide.settings.Priority = StoragePriority.Normal;
        }));
        await WithSetting("GroupStorage", "true", () => WithSetting("GroupGear", "false", async () =>
            context.Check("with only stacks on, the steel goes and the guns stay", await Found(metal) && !await Found(sound))));
        await WithSetting("GroupStorage", "false", () => WithSetting("GroupGear", "true", async () =>
            context.Check("with only gear on, the guns go and the steel stays", await Found(sound) && !await Found(metal))));
    });
}
