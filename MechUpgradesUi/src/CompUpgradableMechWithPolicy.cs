using System.Collections.Generic;
using System.Linq;
using MU;
using Verse;

namespace Ordo.MechUpgradesUi;

public class CompProperties_CompUpgradableMechWithPolicy : CompProperties_UpgradableMechanoid
{
    public CompProperties_CompUpgradableMechWithPolicy() => compClass = typeof(CompUpgradableMechWithPolicy);
}

public class CompUpgradableMechWithPolicy : CompUpgradableMechanoid
{

    private UpgradePolicy _currentUpgradePolicy;

    /// <summary>The assigned policy. Null means the mech is unmanaged and its upgrades are left alone.</summary>
    public UpgradePolicy CurrentUpgradePolicy
    {
        get
        {
            return _currentUpgradePolicy;
        }
        set
        {
            _currentUpgradePolicy = value;
            Mech.mindState?.Notify_OutfitChanged();
            UpgradeStatus.Invalidate();
        }
    }

    /// <summary>The policy to act on. Null means the mech's upgrades are left alone.</summary>
    public UpgradePolicy EffectiveUpgradePolicy => _currentUpgradePolicy ?? DefaultUpgradePolicy;

    /// <summary>
    /// The policy the mech follows while it has none of its own: its type's default, otherwise the default policy when the "use
    /// the default policy for unassigned" setting is on, otherwise null.
    /// </summary>
    public UpgradePolicy DefaultUpgradePolicy => DefaultFor(Mech.def);

    /// <inheritdoc cref="DefaultUpgradePolicy"/>
    public static UpgradePolicy DefaultFor(ThingDef mechDef)
    {
        var database = Find.World.GetComponent<WorldComponent_UpgradeDatabase>();
        return database.TypeDefault(mechDef)
               ?? (MechUpgradesUiMod.Settings.UseDefaultPolicyForUnassigned ? database.DefaultPolicy() : null);
    }

    private static readonly CachedTexture CheckNowIcon = new("UI/Gizmos/MU_InsertMechanoid");

    /// <summary>The player's controlled mechs on a map, or on every map.</summary>
    public static IEnumerable<CompUpgradableMechWithPolicy> PlayerMechs(Map map = null) =>
        (map != null ? map.mapPawns.SpawnedColonyMechs : Find.Maps.SelectMany(m => m.mapPawns.SpawnedColonyMechs))
        .Where(p => p.IsColonyMechPlayerControlled)
        .Select(p => p.GetComp<CompUpgradableMechWithPolicy>())
        .Where(c => c != null);

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (var gizmo in base.CompGetGizmosExtra())
            yield return gizmo;

        if (!Mech.IsColonyMechPlayerControlled)
            yield break;

        yield return new Command_UpgradePolicy(this);

        if (EffectiveUpgradePolicy != null)
        {
            var checkNow = new Command_Action
            {
                defaultLabel = "MU_Upgrades_Ui_Gizmo_CheckNow".Translate(),
                defaultDesc = "MU_Upgrades_Ui_Gizmo_CheckNow_Desc".Translate(),
                icon = CheckNowIcon.Texture,
                action = CheckNow
            };

            // A check would find nothing it can do, so say why instead
            var status = UpgradeStatus.For(this);
            if (!status.HasChanges)
            {
                checkNow.Disable(status.Blocker
                                 ?? (status.HasShortage
                                     ? "MU_Upgrades_Ui_Gizmo_CheckNow_NotInStock".Translate()
                                     : "MU_Upgrades_Ui_Gizmo_CheckNow_UpToDate".Translate()));
            }

            yield return checkNow;
        }
    }

    /// <summary>Makes the mech's next policy check due now, as assigning a policy does.</summary>
    public void CheckNow() => Mech.mindState?.Notify_OutfitChanged();

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_References.Look(ref _currentUpgradePolicy, "currentUpgradePolicy");
    }
}
