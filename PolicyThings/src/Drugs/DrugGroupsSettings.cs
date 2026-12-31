using System.Collections.Generic;
using Verse;

namespace Ordo.DrugPolicyUi;

// The player's change to one group. A ready-made group has one only once it's changed; a group the player made always has one.
public class SavedGroup : IExposable
{
    // The DrugGroupDef's defName, or "Custom_<n>" for a group the player made
    public string id;

    // A new name, or null to keep the def's
    public string label;

    // The members in order, by defName. For a ready-made group, def members missing here (and not in removed) join after them,
    // so a drug added to the game later still joins its group.
    public List<string> members = new();

    // Def members the player took out
    public List<string> removed = new();

    // A ready-made group the player deleted. Kept, rather than forgotten, so the def doesn't bring it back.
    public bool deleted;

    public bool Custom => id != null && id.StartsWith(DrugGroups.CustomPrefix);

    public void ExposeData()
    {
        Scribe_Values.Look(ref id, "id");
        Scribe_Values.Look(ref label, "label");
        Scribe_Collections.Look(ref members, "members", LookMode.Value);
        Scribe_Collections.Look(ref removed, "removed", LookMode.Value);
        Scribe_Values.Look(ref deleted, "deleted");
        members ??= new List<string>();
        removed ??= new List<string>();
    }
}

public class DrugGroupsSettings : ModSettings
{
    public List<SavedGroup> groups = new();

    // The next number for a group the player makes
    public int nextCustomId = 1;

    // The line in the policy windows about new games, with 1trickPwnyta's Defaults
    public bool defaultPolicies = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref defaultPolicies, "defaultPolicies", true);
        Scribe_Collections.Look(ref groups, "groups", LookMode.Deep);
        Scribe_Values.Look(ref nextCustomId, "nextCustomId", 1);
        groups ??= new List<SavedGroup>();
        groups.RemoveAll(group => group?.id == null);
    }
}
