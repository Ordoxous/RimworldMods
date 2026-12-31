using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Defaults.StockpileZones;
using Defaults.StockpileZones.Buildings;
using RimWorld;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.AllowedThings.Compat;

/// <summary>What Defaults sets new storage up with: one per building, and one per kind of stockpile in the Zone menu.</summary>
public sealed class StorageDefault
{
    public ZoneType Kind;
    public string Label;
    public StoragePriority Priority;
    public ThingFilter Filter;
}

/// <summary>The selected storage, as far as Defaults has a default for it.</summary>
public sealed class DefaultedStorage
{
    public StorageSettings Settings;

    // The one it was made with first. A building has just one.
    public List<StorageDefault> Defaults;
    public Zone_Stockpile Zone;

    public StorageDefault Own => Defaults[0];
}

/// <summary>
/// The defaults 1trickPwnyta's Defaults gives new storage, compared with the storage that's open and changed from it. Only what
/// the panel lists is compared and changed. How long items may still last (Perishable Spoil Time Filter) is left out: that mod
/// keeps it in the save, so a default can't hold it.
/// </summary>
public static class StorageDefaults
{
    public static bool Shown => AllowedThingsMod.Settings.storageDefaults && ModDefaults.On(ModDefaults.Storage);
    public static bool CanSet => ModDefaults.CanSet(ModDefaults.Storage);
    public static bool CanLoad => ModDefaults.CanLoad(ModDefaults.Storage);

    // The panel is given only the filter. Null when it isn't the selected storage's, or has no default.
    public static DefaultedStorage SelectedWith(
        ThingFilter filter
    )
    {
        if (Current.ProgramState != ProgramState.Playing || !Shown)
            return null;
        foreach (var selected in Find.Selector.SelectedObjects)
        {
            var (thing, parent) = OwnerOf(selected);
            if (parent?.GetStoreSettings() is { } settings && settings.filter == filter)
                return Of(settings, thing?.def, selected as Zone_Stockpile);
        }

        return null;
    }

    // As the storage tab finds it: the thing itself, one of its comps, or the gun of a mortar
    private static (Thing Thing, IStoreSettingsParent Parent) OwnerOf(
        object selected
    )
    {
        if (selected is not Thing thing)
            return (null, selected as IStoreSettingsParent);
        if (thing is IStoreSettingsParent itself)
            return (thing, itself);
        if ((thing as ThingWithComps)?.AllComps.OfType<IStoreSettingsParent>().FirstOrDefault() is { } comp)
            return (thing, comp);
        return thing is Building_TurretGun { gun: ThingWithComps gun } ? (gun, gun.AllComps.OfType<IStoreSettingsParent>().FirstOrDefault()) : (null, null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DefaultedStorage Of(
        StorageSettings settings,
        ThingDef building,
        Zone_Stockpile zone
    )
    {
        var found = new DefaultedStorage { Settings = settings, Zone = zone, Defaults = new List<StorageDefault>() };
        if (zone != null)
        {
            foreach (var kind in Settings.Get<List<ZoneType>>(Settings.STOCKPILE_ZONES))
                found.Defaults.Add(Wrap(kind, kind.Name));
            var own = OwnIndex(found.Defaults, zone.BaseLabel);
            if (own > 0)
            {
                found.Defaults.Insert(0, found.Defaults[own]);
                found.Defaults.RemoveAt(own + 1);
            }
        }
        else if (building != null && Settings.Get<Dictionary<ThingDef, ZoneType_Building>>(Settings.BUILDING_STORAGE).TryGetValue(building, out var kind))
        {
            found.Defaults.Add(Wrap(kind, building.label));
        }

        return found.Defaults.Count > 0 ? found : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static StorageDefault Wrap(
        ZoneType kind,
        string label
    ) => new() { Kind = kind, Label = label, Priority = kind.priority, Filter = kind.filter };

    // A stockpile remembers the name of the kind it was made with. The game's own two keep the game's names for new zones, even
    // when Defaults calls them something else.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OwnIndex(
        List<StorageDefault> kinds,
        string made
    )
    {
        for (var i = 0; i < kinds.Count; i++)
        {
            var kind = kinds[i].Kind;
            var name = kind.DesignatorType == typeof(Designator_ZoneAddStockpile_Custom) ? kind.Name : kind.preset.PresetName();
            if (name == made)
                return i;
        }

        return 0;
    }

    /// <summary>What setting the storage to the default would change.</summary>
    public static StorageChange Compare(
        DefaultedStorage storage,
        StorageDefault with,
        FilterModel model
    ) => new()
    {
        Filter = FilterChange.Between(storage.Settings.filter, with.Filter, model),
        Now = storage.Settings.Priority,
        Default = with.Priority
    };

    // The other way round: the default as the storage is. Items the storage doesn't list stay as they are in the default.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Update(
        DefaultedStorage storage,
        StorageDefault updated,
        FilterModel model
    )
    {
        FilterChange.Between(updated.Filter, storage.Settings.filter, model).ApplyTo(updated.Filter);
        updated.Kind.priority = updated.Priority = storage.Settings.Priority;
        ModDefaults.Save();
    }

    public static void Reset(
        DefaultedStorage storage,
        StorageDefault to,
        FilterModel model
    )
    {
        FilterHistory.For(model.Filter).Record(() => FilterChange.Between(storage.Settings.filter, to.Filter, model).ApplyTo(storage.Settings.filter));
        if (storage.Settings.Priority != to.Priority)
            storage.Settings.Priority = to.Priority;
        model.MarkDirty();
    }

    // A new entry in the Zone menu
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SaveNew(
        DefaultedStorage storage,
        string name
    )
    {
        var kind = new ZoneType(name, storage.Own.Kind) { priority = storage.Settings.Priority };
        kind.filter.CopyAllowancesFrom(storage.Settings.filter);
        Settings.Get<List<ZoneType>>(Settings.STOCKPILE_ZONES).Add(kind);
        ModDefaults.Save();
    }
}

/// <summary>How a storage differs from its default.</summary>
public sealed class StorageChange
{
    public FilterChange Filter;
    public StoragePriority Now;
    public StoragePriority Default;

    public bool None => Now == Default && Filter.None;

    // toDefault: whether the storage is changed to the default, or the default to the storage
    public string Describe(
        bool toDefault
    )
    {
        var lines = new List<string>();
        if (Now != Default)
        {
            var (from, to) = toDefault ? (Now, Default) : (Default, Now);
            lines.Add("Ordo_AllowedThings_ChangePriority".Translate(from.Label(), to.Label()));
        }

        if (lines.Count == 0 || !Filter.None)
            lines.Add((toDefault ? Filter : Filter.Reversed()).Describe());
        return string.Join("\n", lines);
    }
}

/// <summary>Names a new kind of stockpile. Called "Rename" by the game's window, so it has a title of its own.</summary>
public sealed class Dialog_NameStockpileKind : Dialog_Rename<Zone>
{
    private readonly DefaultedStorage storage;

    public override UnityEngine.Vector2 InitialSize => new(300f, 215f);

    public Dialog_NameStockpileKind(
        DefaultedStorage storage
    ) : base(null)
    {
        this.storage = storage;
        curName = storage.Zone.RenamableLabel;
        optionalTitle = "Ordo_AllowedThings_NewKindTitle".Translate();
    }

    public override AcceptanceReport NameIsValid(
        string name
    )
    {
        if (name.NullOrEmpty())
            return false;
        return storage.Defaults.Any(kind => kind.Label == name) ? (AcceptanceReport)"NameIsInUse".Translate().ToString() : true;
    }

    public override void OnRenamed(
        string name
    )
    {
        StorageDefaults.SaveNew(storage, name);
        Messages.Message("Ordo_AllowedThings_KindSaved".Translate(name), MessageTypeDefOf.PositiveEvent, false);
    }
}
