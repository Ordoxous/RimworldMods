using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Whether a weapon from Mecha Weapon Changer survives the mech being shot dead and resurrected in a gestator. The
// changer turns off destroyGearOnDrop for mechs, and Non Uno Pinata then keeps gear on the corpse. When the weapon is lost instead,
// MechMissingWeapon (setting MechsRegainWeapons) gives the mech a stock one, which the changer's own patch prevents.
public static partial class TweaksScenarios
{
    private const string MechGearMods = "Ludeon.RimWorld.Biotech,drilledhead.MechaWeaponChanger,avilmask.NonUnoPinata";

    private static Task MechGearKept(
        ScenarioContext context
    ) => MechGearThroughDeath(context, dropOnDeath: false, regain: true);

    private static async Task MechGearDropped(
        ScenarioContext context,
        bool regain
    )
    {
        var setting = AccessTools.Field(AccessTools.TypeByName("NonUnoPinata.Settings"), "nonplayer_killed_drop_equipment");
        var before = setting.GetValue(null);
        setting.SetValue(null, true);
        try
        {
            await WithSetting("MechsRegainWeapons", regain ? "true" : "false",
                () => MechGearThroughDeath(context, dropOnDeath: true, regain));
        }
        finally
        {
            setting.SetValue(null, before);
        }
    }

    private static async Task MechGearThroughDeath(
        ScenarioContext context,
        bool dropOnDeath,
        bool regain
    )
    {
        // Capable of smithing, which gestator bills are. A Mechanitor can come out incapable of it
        var mechanitor = context.Worker(-6, 0, WorkTypeDefOf.Smithing);
        mechanitor.health.AddHediff(HediffDefOf.MechlinkImplant, mechanitor.health.hediffSet.GetBrain());
        mechanitor.drafter.Drafted = true;
        var mech = context.ControlledMech("Mech_Militor", mechanitor, 6, -6);
        var stockDef = mech.equipment.Primary?.def;

        // Equipped by the changer's own job
        var changer = context.Build(DefDatabase<ThingDef>.GetNamed("MechaWeaponChanger"), 6, 6, Rot4.South, powered: true);
        var weapon = (ThingWithComps)ThingMaker.MakeThing(AutopistolDef);
        weapon.GetComp<CompQuality>().SetQuality(QualityCategory.Legendary, ArtGenerationContext.Colony);
        var container = (ThingOwner)Traverse.Create(changer).Field("innerContainer").GetValue();
        context.Check("the weapon is stored in the changer", container.TryAdd(weapon));
        AccessTools.Method(changer.GetType(), "EnqueueAssignment").Invoke(changer, new object[] { mech, weapon });
        Traverse.Create(changer).Field("launch").SetValue(true);
        if (!await context.Until("the mech takes the weapon from the changer", () => mech.equipment.Primary == weapon, 2500))
        {
            return;
        }

        context.Check($"it isn't the stock weapon: {weapon.def.defName} / {stockDef?.defName}", weapon.def != stockDef);
        context.Check($"destroyGearOnDrop is off for it: {mech.kindDef.destroyGearOnDrop}", !mech.kindDef.destroyGearOnDrop);

        for (var shot = 0; shot < 200 && !mech.Dead; shot++)
        {
            mech.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 15f, 2f));
        }

        var corpse = mech.Corpse;
        context.Check($"it was shot dead and left a corpse: dead {mech.Dead}, corpse {corpse}", mech.Dead && corpse is { Spawned: true });
        if (corpse is not { Spawned: true })
        {
            return;
        }

        context.Check($"the weapon wasn't destroyed: {weapon.Destroyed}", !weapon.Destroyed);
        context.Check($"the weapon is {(dropOnDeath ? "on the ground" : "still on the corpse")}: spawned {weapon.Spawned}, held by {weapon.ParentHolder}",
            dropOnDeath ? weapon.Spawned && mech.equipment.Primary == null : mech.equipment.Primary == weapon);

        // A real resurrection bill: the mechanitor hauls the corpse and steel, and later releases the mech
        var gestator = (Building_MechGestator)context.Build(DefDatabase<ThingDef>.GetNamed("MechGestator"), -6, 7, Rot4.South, powered: true);
        context.Place(ThingDefOf.Steel, -9, 2, stackCount: 75);
        corpse.SetForbidden(false, false);
        mechanitor.drafter.Drafted = false;
        var bill = (Bill_ResurrectMech)DefDatabase<RecipeDef>.GetNamed("ResurrectLightMech").MakeNewBill();
        gestator.billStack.AddBill(bill);
        var giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.AllDefs.First(def => def.fixedBillGiverDefs?.Contains(gestator.def) == true).Worker;

        async Task<bool> WorkUntil(
            string what,
            Func<bool> done
        ) => await context.Until(what, () =>
        {
            if (!done() && mechanitor.CurJobDef != JobDefOf.DoBill && giver.JobOnThing(mechanitor, gestator, true) is { } job)
            {
                mechanitor.jobs.StartJob(job, JobCondition.InterruptForced);
            }

            return done();
        }, 6000);

        if (!await WorkUntil("the corpse goes into the gestator and forming starts", () => bill.State == FormingState.Forming))
        {
            return;
        }

        context.Check("the corpse in the gestator is the mech's", gestator.ResurrectingMechCorpse?.InnerPawn == mech);
        bill.ForceCompleteAllCycles();
        if (!await WorkUntil("the mech is alive and out of the gestator", () => !mech.Dead && mech.Spawned))
        {
            return;
        }

        var now = mech.equipment.Primary;
        var held = $"{now?.LabelCap ?? "nothing"} ({now?.ThingID}), was {weapon.LabelCap} ({weapon.ThingID})";
        if (dropOnDeath)
        {
            context.Check($"it came back {(regain ? "with a new stock weapon" : "unarmed")}: {held}", regain ? now != null && now.def == stockDef : now == null);
            context.Check($"the dropped weapon still lies on the map: spawned {weapon.Spawned}", weapon.Spawned);
        }
        else
        {
            context.Check($"it came back with the very same weapon: {held}", now == weapon && !weapon.Destroyed);
            context.Check($"it's still legendary: {weapon.LabelCap}", weapon.TryGetQuality(out var quality) && quality == QualityCategory.Legendary);
        }
    }

    // An unharmed mech without its weapon counts as repairable, and a repair tick gives it a stock one. Off, the changer's patch
    // says nothing is missing. One holding another weapon keeps it either way.
    private static async Task MechRearmedByRepair(
        ScenarioContext context
    )
    {
        var mech = context.ControlledMech("Mech_Militor", context.Mechanitor(-6, 0), 6, -6);
        var stockDef = mech.equipment.Primary?.def;
        mech.equipment.DestroyAllEquipment();

        await WithSetting("MechsRegainWeapons", "false", () =>
        {
            context.Check("off, it isn't repairable", !MechRepairUtility.CanRepair(mech));
            return Task.CompletedTask;
        });
        await WithSetting("MechsRegainWeapons", "true", () =>
        {
            context.Check("on, it's repairable", MechRepairUtility.CanRepair(mech));
            MechRepairUtility.RepairTick(mech);
            context.Check($"repair gave it its stock weapon: {mech.equipment.Primary?.def.defName ?? "nothing"}, expected {stockDef?.defName}",
                stockDef != null && mech.equipment.Primary?.def == stockDef);
            context.Check("then it's no longer repairable", !MechRepairUtility.CanRepair(mech));

            mech.equipment.DestroyAllEquipment();
            var other = (ThingWithComps)ThingMaker.MakeThing(AutopistolDef);
            mech.equipment.AddEquipment(other);
            context.Check("holding an autopistol, it isn't repairable", !MechRepairUtility.CanRepair(mech));
            MechRepairUtility.GenerateWeapon(mech);
            context.Check($"it keeps the autopistol: {mech.equipment.Primary?.def.defName}", mech.equipment.Primary == other);
            return Task.CompletedTask;
        });
    }

    private static ThingWithComps Rearm(
        Pawn pawn
    )
    {
        pawn.equipment.DestroyAllEquipment();
        var weapon = (ThingWithComps)ThingMaker.MakeThing(AutopistolDef);
        weapon.GetComp<CompQuality>().SetQuality(QualityCategory.Legendary, ArtGenerationContext.Colony);
        pawn.equipment.AddEquipment(weapon);
        return weapon;
    }

    // Takes off every part that gives Manipulation, one at a time as damage would
    // Needs a body with arms, such as a lancer's: a militor's Manipulation is in its core part, so it dies instead
    private static void TakeOffHands(
        ScenarioContext context,
        Pawn pawn
    )
    {
        foreach (var part in pawn.health.hediffSet.GetNotMissingParts().Where(part => part.def.tags.Contains(BodyPartTagDefOf.ManipulationLimbCore)).ToList())
        {
            if (!pawn.health.hediffSet.PartIsMissing(part))
            {
                pawn.health.AddHediff(HediffDefOf.MissingBodyPart, part);
            }
        }

        context.Check($"{pawn.LabelShort} stands without Manipulation: dead {pawn.Dead}, downed {pawn.Downed}",
            !pawn.Dead && !pawn.Downed && !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation));
    }

    private static async Task MechCrippledKeepsWeapon(
        ScenarioContext context
    )
    {
        var mechanitor = context.Mechanitor(-6, 0);
        var mech = context.ControlledMech("Mech_Lancer", mechanitor, 6, -6);
        var weapon = Rearm(mech);
        var target = context.Place(ThingDefOf.Wall, 6, 0, ThingDefOf.Steel);
        context.Check("armed and whole, it attacks with the weapon", mech.TryGetAttackVerb(target, true)?.EquipmentSource == weapon);

        TakeOffHands(context, mech);
        context.Check($"it still holds the weapon: spawned {weapon.Spawned}, destroyed {weapon.Destroyed}", mech.equipment.Primary == weapon);
        context.Check("the weapon can't be used", !mech.equipment.PrimaryEq.PrimaryVerb.Available());
        context.Check($"it doesn't attack with it: {mech.TryGetAttackVerb(target, true)}", mech.TryGetAttackVerb(target, true)?.EquipmentSource != weapon);

        // More damage checks its state again
        mech.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 1f, 2f));
        await context.Step(60);
        context.Check("it still holds it after another hit and a second of play", mech.equipment.Primary == weapon);

        // The game removes a healed injury on its next health tick, and repair doesn't get to missing parts before that
        await context.Until("it's repaired", () =>
        {
            if (MechRepairUtility.CanRepair(mech))
            {
                MechRepairUtility.RepairTick(mech);
            }

            return !MechRepairUtility.CanRepair(mech);
        }, 3000);

        context.Check("repaired, it holds the same weapon", mech.equipment.Primary == weapon);
        context.Check($"and attacks with it again: verb {mech.TryGetAttackVerb(target, true)}, available {mech.equipment.PrimaryEq?.PrimaryVerb.Available()}, " +
            $"Manipulation {mech.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation)}, repairable {MechRepairUtility.CanRepair(mech)}, downed {mech.Downed}, " +
            $"faction {mech.Faction}, target destroyed {target.Destroyed}, hediffs [{string.Join(", ", mech.health.hediffSet.hediffs.Select(hediff => $"{hediff.def.defName} on {hediff.Part?.Label}"))}]",
            mech.TryGetAttackVerb(target, true)?.EquipmentSource == weapon);

        TakeOffHands(context, mech);
        mech.Kill(null);
        context.Check($"killed without Manipulation, the weapon isn't destroyed: {weapon.Destroyed}", !weapon.Destroyed);
        if (!ModsConfig.IsActive("avilmask.NonUnoPinata"))
        {
            context.NotChecked("whether it comes back with the weapon, which takes Non Uno Pinata");
            return;
        }

        context.Check("the corpse holds it", mech.equipment.Primary == weapon);
        context.Check("it's resurrected", ResurrectionUtility.TryResurrect(mech));
        context.Check($"it comes back with the same weapon: {mech.equipment.Primary}", mech.equipment.Primary == weapon);
        context.Check("and can use it", mech.equipment.PrimaryEq?.PrimaryVerb.Available() == true);
    }

    private static Task MechCrippledDropsWeaponOff(
        ScenarioContext context
    ) => WithSetting("MechsKeepWeaponWithoutManipulation", "false", () =>
    {
        var mech = context.ControlledMech("Mech_Lancer", context.Mechanitor(-6, 0), 6, -6);
        var weapon = Rearm(mech);
        TakeOffHands(context, mech);
        context.Check($"it dropped the weapon: spawned {weapon.Spawned}", mech.equipment.Primary == null && weapon.Spawned);
        return Task.CompletedTask;
    });

    // Colonists and enemy mechs still drop theirs
    private static Task MechKeepWeaponOnlyColonyMechs(
        ScenarioContext context
    )
    {
        var colonist = context.ArmedWorker(-6, 0);
        var colonistsWeapon = Rearm(colonist);
        TakeOffHands(context, colonist);
        context.Check("a colonist drops it", colonist.equipment.Primary == null && colonistsWeapon.Spawned);

        var enemy = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Mech_Lancer"), Faction.OfMechanoids));
        GenSpawn.Spawn(enemy, context.Cell(6, 6), context.Map);
        try
        {
            var enemysWeapon = Rearm(enemy);
            TakeOffHands(context, enemy);
            context.Check("an enemy mech drops it", enemy.equipment.Primary == null && enemysWeapon.Spawned);
        }
        finally
        {
            enemy.Destroy();
        }

        // A colony mech whose body never has Manipulation keeps the weapon it was given and can use it
        var handless = DefDatabase<PawnKindDef>.AllDefs.FirstOrDefault(kind => kind.RaceProps is { IsMechanoid: true, ToolUser: true }
            && kind.race.HasComp<CompOverseerSubject>() && !PawnCapacityDefOf.Manipulation.Worker.CanHaveCapacity(kind.RaceProps.body));
        if (handless == null)
        {
            context.NotChecked("a mech whose body has no Manipulation: none is loaded");
            return Task.CompletedTask;
        }

        var mech = context.ControlledMech(handless.defName, context.Mechanitor(-10, 0), 0, -8);
        var weapon = Rearm(mech);
        mech.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 1f, 2f));
        context.Check($"a {handless.defName}, with no Manipulation to lose, keeps it when hit", mech.equipment.Primary == weapon);
        context.Check("and can use it", mech.equipment.PrimaryEq?.PrimaryVerb.Available() == true);
        return Task.CompletedTask;
    }
}
