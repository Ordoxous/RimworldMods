using System.Collections.Generic;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// Holds a bench's fitted tools and attachments. Deliberately not in the bench's comp list:
/// ThingOwnerUtility.TryGetInnerInteractableThingOwner returns the first IThingHolder comp's contents, and that's how
/// vanilla's bill jobs and Ingredient Staging find ingredients a bench holds. It's still a ThingComp, with parent set to
/// the bench, because ThingOwnerUtility.GetRootPosition only finds a position through a holder that's a Thing or a
/// ThingComp, and without one PositionHeld of a fitted item would be invalid.
/// </summary>
public class UpgradeContainer : ThingComp, IThingHolder
{
    public ThingOwner<Thing> things;

    public UpgradeContainer(
        ThingWithComps bench
    )
    {
        parent = bench;
        things = new ThingOwner<Thing>(this);
    }

    // ParentHolder is ThingComp's own: the bench's holder, normally its map

    public ThingOwner GetDirectlyHeldThings() => things;

    public void GetChildHolders(
        List<IThingHolder> outChildren
    )
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, things);
    }
}
