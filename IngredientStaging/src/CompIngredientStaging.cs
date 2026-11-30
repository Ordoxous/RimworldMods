using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

public class CompProperties_IngredientStaging : CompProperties
{
    public CompProperties_IngredientStaging()
    {
        compClass = typeof(CompIngredientStaging);
    }
}

/// <summary>
/// Ingredients staged in a workbench for one bill. Vanilla finds them through TryGetInnerInteractableThingOwner, which
/// checks IThingHolder comps: a crafter uses them in place instead of fetching them, as it does for Biotech's gestator.
/// </summary>
[StaticConstructorOnStartup]
public class CompIngredientStaging : ThingComp, IThingHolder
{
    private static readonly Texture2D EjectIcon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject");

    private ThingOwner<Thing> staged;

    // The bill the staged ingredients are for. Only that bill's crafter sees them.
    private Bill stagedFor;

    public CompIngredientStaging()
    {
        staged = new ThingOwner<Thing>(this);
    }

    public ThingOwner<Thing> Staged => staged;

    public Bill StagedFor => stagedFor;

    // A stack a hauler has brought to the bench, while working out how much of it to stage: the ingredient search adds it
    // beside the staged things, since it's in the hauler's hands where the map search wouldn't find it
    public Thing Incoming { get; set; }

    public ThingOwner GetDirectlyHeldThings() => staged;

    public void GetChildHolders(
        List<IThingHolder> outChildren
    )
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, staged);
    }

    /// <summary>
    /// Picks the bill to stage for, then drops what that bill can't use. The bill is the first in the stack that is
    /// flagged, can be staged, isn't suspended and wants doing now. Sticky while the bench holds anything: a bill that has
    /// met its "Do until" count, or has been moved down the stack, keeps its staged ingredients rather than having them
    /// thrown out and fetched again. When the bill changes (unflagged, suspended, deleted, or another comes first), the
    /// bench keeps what the new bill can use and drops the rest.
    /// </summary>
    public void RefreshStagedBill()
    {
        if (!parent.Spawned || parent is not IBillGiver giver)
        {
            return;
        }

        var keep = stagedFor != null && staged.Count > 0 && stagedFor.billStack == giver.BillStack && BillStaging.WantsStaging(stagedFor);
        if (!keep)
        {
            Bill next = null;
            foreach (var bill in giver.BillStack.Bills)
            {
                if (BillStaging.WantsStaging(bill) && bill.ShouldDoNow())
                {
                    next = bill;
                    break;
                }
            }

            stagedFor = next;
        }

        DropSurplus();
    }

    private static readonly List<ThingCount> Surplus = new();

    /// <summary>
    /// Drops beside the bench whatever its staged bill can't use (StagedSurplus): everything when it stages for nothing,
    /// things its filter no longer allows, and more than one batch. Not while a crafter has staged things reserved for a
    /// job under way: they're about to be used, and the job would fail if they left the bench.
    /// </summary>
    public void DropSurplus()
    {
        if (!parent.Spawned || staged.Count == 0 || AnyReserved())
        {
            return;
        }

        StagedSurplus.Find(stagedFor, staged, Surplus);
        if (Surplus.Count == 0)
        {
            return;
        }

        foreach (var surplus in Surplus)
        {
            staged.TryDrop(surplus.Thing, DropCell, parent.Map, ThingPlaceMode.Near, surplus.Count, out _);
        }

        Surplus.Clear();
        ContentsChanged();
    }

    private bool AnyReserved()
    {
        var reservations = parent.Map.reservationManager;
        foreach (var thing in staged)
        {
            if (reservations.IsReservedByAnyoneOf(thing, parent.Faction ?? Faction.OfPlayer))
            {
                return true;
            }
        }

        return false;
    }

    public static CompIngredientStaging For(
        Thing thing
    ) => thing.TryGetComp<CompIngredientStaging>();

    // Moves count of thing into the bench, from the map, a pawn's hands or another container. Returns how many went in.
    public int Stage(
        Thing thing,
        int count
    )
    {
        // A thing on the map is held by the map's own container, which can't transfer; it has to be despawned
        if (!thing.Spawned && thing.holdingOwner != null)
        {
            var transferred = thing.holdingOwner.TryTransferToContainer(thing, staged, count);
            ContentsChanged();
            return transferred;
        }

        var part = thing.SplitOff(count);
        if (part.Spawned)
        {
            part.DeSpawn();
        }

        if (staged.TryAdd(part))
        {
            ContentsChanged();
            return count;
        }

        GenPlace.TryPlaceThing(part, DropCell, parent.Map, ThingPlaceMode.Near);
        return 0;
    }

    // Drops everything beside the bench, where normal hauling takes it back to storage
    public void Eject()
    {
        if (parent.Spawned && staged.Count > 0)
        {
            staged.TryDropAll(DropCell, parent.Map, ThingPlaceMode.Near);
        }

        stagedFor = null;
        ContentsChanged();
    }

    /// <summary>
    /// What every change to the staged things needs: the bench printed again, so a change while paused shows, and the
    /// resource readout counted again at once rather than at its next 204-tick update. Each code path that adds to or takes
    /// from the bench calls this once, after all its changes.
    /// </summary>
    public void ContentsChanged()
    {
        Notify_ContentsChanged();
        if (parent.Spawned)
        {
            parent.Map.resourceCounter.UpdateResourceCounts();
        }
    }

    // The contents as last printed on the bench, to tell when they need printing again
    private int printedSignature = StagedDrawer.EmptySignature;

    // Whether items lay on the bench when it was last printed, which moves the staged stacks to its front edge
    private bool printedCrowded;

    public bool NeedsReprint => printedSignature != StagedDrawer.Signature(staged)
                                || (staged.Count > 0 && printedCrowded != StagedDrawer.Crowded(parent));

    // Prints the bench again, with its staged stacks as they are now. The tracker also catches changes made elsewhere,
    // such as a crafter using the stacks up or one rotting away, within a few ticks; this is for changes made while paused.
    public void Notify_ContentsChanged()
    {
        if (parent.Spawned && NeedsReprint)
        {
            parent.DirtyMapMesh(parent.Map);
        }
    }

    public override void PostPrintOnto(
        SectionLayer layer
    )
    {
        base.PostPrintOnto(layer);
        printedSignature = StagedDrawer.Signature(staged);
        printedCrowded = StagedDrawer.Crowded(parent);
        StagedDrawer.Print(this, layer);
    }

    // How long haulers wait after a look found nothing to deliver, as vanilla waits after a bill's failed search. A
    // partial search walks every region of the map, so it shouldn't run each time a hauler looks for work.
    private static readonly IntRange LookAgainTicks = new(500, 600);

    // When a hauler's last look for something to deliver found nothing, and what the bench held then. Not saved.
    private int lookAgainTick;
    private int lookSignature;
    private Bill lookBill;

    // Haulers don't look again until a while after a look found nothing, unless the bench's contents or bill change
    public bool LookThrottled => Find.TickManager.TicksGame < lookAgainTick
                                 && lookBill == stagedFor
                                 && lookSignature == StagedDrawer.Signature(staged);

    public void ThrottleLooking()
    {
        lookAgainTick = Find.TickManager.TicksGame + LookAgainTicks.RandomInRange;
        lookBill = stagedFor;
        lookSignature = StagedDrawer.Signature(staged);
    }

    // The last delivery worked out for this bench: a hauler scan asks about the same bench in its check and again when
    // making the job, in the same tick. It holds while the hauler, tick, bill and contents are the same. Not saved.
    private Pawn planPawn;
    private int planTick = -1;
    private Bill planBill;
    private int planSignature;
    private Thing planThing;
    private int planCount;

    public bool TryGetPlan(
        Pawn pawn,
        out Thing thing,
        out int count
    )
    {
        thing = planThing;
        count = planCount;
        return planPawn == pawn
               && planTick == Find.TickManager.TicksGame
               && planBill == stagedFor
               && planSignature == StagedDrawer.Signature(staged)
               && (thing == null || thing.Spawned);
    }

    public void SetPlan(
        Pawn pawn,
        Thing thing,
        int count
    )
    {
        planPawn = pawn;
        planTick = Find.TickManager.TicksGame;
        planBill = stagedFor;
        planSignature = StagedDrawer.Signature(staged);
        planThing = thing;
        planCount = count;
    }

    private IntVec3 DropCell => parent.def.hasInteractionCell ? parent.InteractionCell : parent.Position;

    public override void PostSpawnSetup(
        bool respawningAfterLoad
    )
    {
        base.PostSpawnSetup(respawningAfterLoad);
        StagingTracker.For(parent.Map)?.Register(this);
    }

    // Destroying, minifying or uninstalling the bench despawns it first, so this covers them all
    public override void PostDeSpawn(
        Map map,
        DestroyMode mode = DestroyMode.Vanish
    )
    {
        base.PostDeSpawn(map, mode);
        stagedFor = null;
        StagingTracker.For(map)?.Deregister(this);
        if (staged.Count > 0)
        {
            staged.TryDropAll(DropCell, map, ThingPlaceMode.Near);
            map.resourceCounter.UpdateResourceCounts();
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        // A deleted bill isn't saved, so a reference to it would fail to resolve on loading
        if (Scribe.mode == LoadSaveMode.Saving && stagedFor is { DeletedOrDereferenced: true })
        {
            stagedFor = null;
        }

        Scribe_Deep.Look(ref staged, "staged", this);
        Scribe_References.Look(ref stagedFor, "stagedFor");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && staged == null)
        {
            staged = new ThingOwner<Thing>(this);
        }
    }

    private static readonly List<string> Progress = new();

    // The inspect line is asked for several times a frame while the bench is selected; it's kept for half a second, or
    // until the bill or contents change. A changed bill filter shows within the half second.
    private const float InspectSeconds = 0.5f;
    private string inspectText;
    private Bill inspectBill;
    private int inspectSignature;
    private float inspectTime = float.MinValue;

    public override string CompInspectStringExtra()
    {
        var signature = StagedDrawer.Signature(staged);
        var now = Time.realtimeSinceStartup;
        if (inspectBill != stagedFor || inspectSignature != signature || now - inspectTime > InspectSeconds)
        {
            inspectText = InspectLine();
            inspectBill = stagedFor;
            inspectSignature = signature;
            inspectTime = now;
        }

        return inspectText;
    }

    // "Staged for Make revolver: 30/30 steel, 1/2 component" while the bench stages for a bill, even before anything
    // arrives; "Staged: Steel x30" when it holds things for none
    private string InspectLine()
    {
        if (stagedFor != null && parent.Spawned)
        {
            StagedSurplus.Progress(stagedFor, staged, Progress);
            var progress = string.Join(", ", Progress);
            Progress.Clear();
            return "Ordo_IngredientStaging_StagedFor".Translate(stagedFor.LabelCap, progress);
        }

        if (staged.Count == 0)
        {
            return null;
        }

        return "Ordo_IngredientStaging_Staged".Translate(string.Join(", ", staged.Select(thing => thing.LabelCap)));
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (var gizmo in base.CompGetGizmosExtra())
        {
            yield return gizmo;
        }

        if (staged.Count > 0 && parent.Faction == Faction.OfPlayer)
        {
            yield return new Command_Action
            {
                defaultLabel = "Ordo_IngredientStaging_Eject".Translate(),
                defaultDesc = "Ordo_IngredientStaging_EjectDesc".Translate(),
                icon = EjectIcon,
                action = Eject
            };
        }
    }
}
