using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

public class CompProperties_LoadingPolicy : CompProperties
{
    public CompProperties_LoadingPolicy()
    {
        compClass = typeof(CompLoadingPolicy);
    }
}

// Keeps a shuttle's load list filled from its policy, for the game's own haulers to work through. It's on every transporter
// that is loaded on its own and can be added to while loading (Patches/Transporters.xml): shuttles, not transport pods, which
// are loaded in groups and used up by a launch.
//
// The list is shared with the player's own load window. Entries made here are remembered (made) and rebuilt each
// time; the player's are left alone, and count towards the mass limit.
[StaticConstructorOnStartup]
public class CompLoadingPolicy : ThingComp
{
    private const int Interval = 250;

    private static readonly Texture2D Icon = ContentFinder<Texture2D>.Get("UI/Commands/Autoload");

    private LoadingPolicy policy;

    // Stopped by the player: by Unload or Cancel load, or from the menu. Lasts until resumed or the next launch.
    private bool paused;

    // Given (or not) the policy for new shuttles, which happens once
    private bool startedOut;

    // The entries this put on the list. The entry itself is what identifies it: its things change, as the game adds the part of
    // a stack a hauler splits off, and drops nothing when a stack is used up.
    private readonly HashSet<TransferableOneWay> made = new();

    // Their things, to know them again when they're other objects: after a save, or when the player's load window makes the
    // whole list anew. Compared by reference: a thing's hash is its id, which the game resets when the thing is used up, as a stack is when it
    // merges into one aboard. An ordinary set would lose it then, and its entry would never come off the list.
    private HashSet<Thing> ours = new(ReferenceEqualityComparer.Instance);

    private int seenVersion;

    // This silenced the game's "can't load more" message, which it then gives back to the player's own loading
    private bool silenced;

    private readonly List<CompTransporter> self = new();

    public LoadingPolicy Policy => policy is { deleted: false } ? policy : null;

    public bool Paused => paused;

    private CompTransporter transporter;

    public CompTransporter Transporter => transporter ??= parent.GetComp<CompTransporter>();

    // A shuttle of the player's, not one lent by a quest or permit that belongs to someone else or loads by its own list
    public bool Usable => Transporter != null && parent.Faction is null or { IsPlayer: true } && Transporter.Shuttle is null or { IsPlayerShuttle: true };

    public bool IsOurs(
        TransferableOneWay entry
    ) => made.Contains(entry) || (entry.HasAnyThing && entry.things.TrueForAll(ours.Contains));

    // Only this mod's entries are left to load, or none
    public bool OnlyOursLeft => Policy != null && !paused
        && (Transporter.leftToLoad == null || Transporter.leftToLoad.TrueForAll(entry => entry is not { HasAnyThing: true, CountToTransfer: > 0 } || IsOurs(entry)));

    // A thing on its way here that the policy has stopped allowing, as when its quality is raised after a hauler sets out. The
    // game's hauling job doesn't look at the list again once it has started. What the player asked for is never refused.
    public bool Refuses(
        Thing thing
    ) => Policy != null && thing is not (null or Pawn) && !policy.filter.Allows(thing) && Active && !AskedForByPlayer(thing);

    private bool AskedForByPlayer(
        Thing thing
    )
    {
        var entries = Transporter.leftToLoad?.Where(entry => entry is { HasAnyThing: true, CountToTransfer: > 0 } && !IsOurs(entry)).ToList();
        return entries != null && (entries.Any(entry => entry.things.Contains(thing))
            || TransferableUtility.TransferableMatching(thing, entries, TransferAsOneMode.PodsOrCaravanPacking) != null);
    }

    public void SetPolicy(
        LoadingPolicy value
    )
    {
        policy = value;
        paused = false;
        startedOut = true;
        Sync();
    }

    public void SetPaused(
        bool value
    )
    {
        paused = value;
        Sync();
    }

    // The player emptied the shuttle, so it isn't filled again behind their back
    public void Notify_Unloaded()
    {
        if (Policy == null || paused)
            return;
        SetPaused(true);
        Messages.Message("Ordo_PolicyThings_PausedByUnload".Translate(parent.LabelShortCap, policy.label), parent, MessageTypeDefOf.NeutralEvent, false);
    }

    public override void PostSpawnSetup(
        bool respawningAfterLoad
    )
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (respawningAfterLoad || startedOut || !Usable)
            return;
        startedOut = true;
        policy = LoadingPolicies.Instance?.forNewShuttles;
    }

    public override void PostDeSpawn(
        Map map,
        DestroyMode mode = DestroyMode.Vanish
    )
    {
        base.PostDeSpawn(map, mode);
        // What's still on the ground here means nothing where it lands. A gravship takes the ground along.
        if (parent.BeingTransportedOnGravship)
            return;
        Withdraw();
        if (Transporter?.Launchable?.lastLaunchTick == Find.TickManager.TicksGame)
            paused = false;
    }

    public override void CompTick()
    {
        base.CompTick();
        if (policy == null || !parent.Spawned || !Ordo.ColonyRules.Parts.Policies)
            return;
        if (parent.IsHashIntervalTick(Interval) || seenVersion != LoadingPolicies.Instance.version)
            Sync();
    }

    // Takes this mod's entries off the list. Haulers on their way still deliver what they carry.
    private void Withdraw()
    {
        Transporter?.leftToLoad?.RemoveAll(entry => entry != null && (!entry.HasAnyThing || IsOurs(entry)));
        made.Clear();
        ours.Clear();
    }

    private bool Active => Policy != null && !paused && parent.Spawned && Usable && MultiFloorsStack.IsHome(parent.Map)
        && Transporter.Shuttle is not { Autoload: true } && Transporter.Shuttle?.shipParent?.curJob is not ShipJob_Unload;

    public void Sync()
    {
        seenVersion = LoadingPolicies.Instance.version;
        if (Transporter == null)
            return;
        self.Clear();
        self.Add(Transporter);
        Withdraw();
        if (policy is { deleted: true })
            policy = null;
        if (Active)
            Fill();
        else if (parent.Spawned)
            StandDown();
    }

    private void Fill()
    {
        var entries = LoadingPlan.Make(this, self);
        if (entries.Count > 0)
        {
            if (!Transporter.LoadingInProgressOrReadyToLaunch)
                TransporterUtility.InitiateLoading(self);
            Transporter.leftToLoad ??= new List<TransferableOneWay>();
            foreach (var entry in entries)
            {
                Transporter.leftToLoad.Add(entry);
                made.Add(entry);
                ours.AddRange(entry.things);
            }
        }
        else
        {
            StandDown();
        }

        // The game says once per loading when nobody can load what's left. For a list that's always being added to, that would
        // only be noise.
        if (OnlyOursLeft)
        {
            Transporter.notifiedCantLoadMore = true;
            silenced = true;
        }
        else if (silenced)
        {
            Transporter.notifiedCantLoadMore = false;
            silenced = false;
        }
    }

    // A shuttle that was only being loaded by its policy, with nothing aboard or left to load, isn't loading any more
    private void StandDown()
    {
        if (Transporter.groupID < 0 || Transporter.innerContainer.Any || Transporter.AnythingLeftToLoad
            || TransporterUtility.FindLord(Transporter.groupID, parent.Map) != null || TransporterUtility.ThingsBeingHauledTo(self, parent.Map).Any())
            return;
        if (!silenced)
            return;
        Transporter.groupID = -1;
        Transporter.notifiedCantLoadMore = false;
        silenced = false;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!Usable || !Ordo.ColonyRules.Parts.Policies)
            yield break;
        yield return new Command_Action
        {
            defaultLabel = Policy == null ? "Ordo_PolicyThings_Gizmo".Translate() : "Ordo_PolicyThings_GizmoWith".Translate(policy.label),
            defaultDesc = "Ordo_PolicyThings_GizmoDesc".Translate(),
            icon = Icon,
            action = () => Find.WindowStack.Add(new FloatMenu(MenuOptions()))
        };
    }

    // Choices apply to every selected shuttle
    private List<FloatMenuOption> MenuOptions()
    {
        var comps = Find.Selector.SelectedObjects.OfType<ThingWithComps>().Select(thing => thing.GetComp<CompLoadingPolicy>())
            .Where(comp => comp is { Usable: true }).ToList();
        if (!comps.Contains(this))
            comps.Add(this);

        var options = new List<FloatMenuOption>();
        if (Policy != null)
        {
            options.Add(paused
                ? new FloatMenuOption("Ordo_PolicyThings_Resume".Translate(policy.label), () => comps.ForEach(comp => comp.SetPaused(false)))
                : new FloatMenuOption("Ordo_PolicyThings_Pause".Translate(policy.label), () => comps.ForEach(comp => comp.SetPaused(true))));
        }

        options.Add(new FloatMenuOption("Ordo_PolicyThings_None".Translate(), () => comps.ForEach(comp => comp.SetPolicy(null))));
        options.AddRange(LoadingPolicies.Instance.All.OrderBy(choice => choice.label)
            .Select(choice => new FloatMenuOption(choice.label, () => comps.ForEach(comp => comp.SetPolicy(choice)))));
        options.Add(new FloatMenuOption("Ordo_PolicyThings_Manage".Translate(), () => Find.WindowStack.Add(new Dialog_ManageLoadingPolicies(Policy))));
        return options;
    }

    public override string CompInspectStringExtra()
    {
        if (Policy == null || !Usable || !Ordo.ColonyRules.Parts.Policies)
            return null;
        var text = "Ordo_PolicyThings_Inspect".Translate(policy.label).ToString();
        if (paused)
            text += " " + "Ordo_PolicyThings_InspectPaused".Translate();
        else if (parent.Spawned && !MultiFloorsStack.IsHome(parent.Map))
            text += " " + "Ordo_PolicyThings_InspectAway".Translate();
        return text;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            if (policy is { deleted: true })
                policy = null;
            foreach (var entry in made)
                ours.AddRange(entry.things);
            ours.RemoveWhere(thing => thing == null || thing.Destroyed);
        }

        Scribe_References.Look(ref policy, "ordoLoadingPolicy");
        Scribe_Values.Look(ref paused, "ordoLoadingPaused");
        Scribe_Values.Look(ref startedOut, "ordoLoadingStartedOut");
        Scribe_Values.Look(ref silenced, "ordoLoadingSilenced");
        if (Scribe.mode != LoadSaveMode.Saving || ours.Count > 0)
            Scribe_Collections.Look(ref ours, "ordoLoadingOurs", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            ours = new HashSet<Thing>(ours?.Where(thing => thing != null) ?? Enumerable.Empty<Thing>(), ReferenceEqualityComparer.Instance);
        }
    }
}
