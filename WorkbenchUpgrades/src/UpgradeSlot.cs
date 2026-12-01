using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// One slot on a bench: what's in it, and what the player wants in it. The fitting jobs (build step 3) act on slots that
/// aren't <see cref="Satisfied"/>.
/// </summary>
public class UpgradeSlot : IExposable
{
    public UpgradeKind kind;

    // The fitted tool or attachment, held in the bench's UpgradeContainer
    public Thing item;

    // The built modification
    public WorkbenchUpgradeDef built;

    // What the player wants here; null with wantBest off means keep it empty
    public WorkbenchUpgradeDef wanted;

    // Tools only: the best tool that fits, whichever it is
    public bool wantBest;

    public QualityCategory minQuality = QualityCategory.Awful;

    // Tools only: below this fraction of HP a tool is swapped for a better spare
    public float minCondition = 0.25f;

    // Modifications only: materials delivered toward building wanted, and which modification they were for
    public Dictionary<ThingDef, int> delivered = new();

    public WorkbenchUpgradeDef deliveredFor;

    public UpgradeSlot()
    {
    }

    public UpgradeSlot(
        UpgradeKind kind
    )
    {
        this.kind = kind;
    }

    public WorkbenchUpgradeDef Fitted => item?.TryGetComp<CompUpgradeItem>()?.Upgrade ?? built;

    public bool IsEmpty => item == null && built == null;

    public bool WantsEmpty => wanted == null && !wantBest;

    // Quality and condition only matter for items
    public bool Acceptable(
        Thing candidate
    )
    {
        if (candidate.TryGetQuality(out var quality) && quality < minQuality)
        {
            return false;
        }

        return kind != UpgradeKind.Tool || !candidate.def.useHitPoints || (float)candidate.HitPoints / candidate.MaxHitPoints >= minCondition;
    }

    /// <summary>Whether the slot holds what the player wants.</summary>
    public bool Satisfied
    {
        get
        {
            if (WantsEmpty)
            {
                return IsEmpty;
            }

            if (kind == UpgradeKind.Modification)
            {
                return built == wanted;
            }

            if (item == null || !Acceptable(item))
            {
                return false;
            }

            return wantBest || Fitted == wanted;
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref kind, "kind");
        Scribe_References.Look(ref item, "item");
        Scribe_Defs.Look(ref built, "built");
        Scribe_Defs.Look(ref wanted, "wanted");
        Scribe_Values.Look(ref wantBest, "wantBest");
        Scribe_Values.Look(ref minQuality, "minQuality", QualityCategory.Awful);
        Scribe_Values.Look(ref minCondition, "minCondition", 0.25f);
        Scribe_Collections.Look(ref delivered, "delivered", LookMode.Def, LookMode.Value);
        Scribe_Defs.Look(ref deliveredFor, "deliveredFor");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            delivered ??= new Dictionary<ThingDef, int>();
        }
    }
}
