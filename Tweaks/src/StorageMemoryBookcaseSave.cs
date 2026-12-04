using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Fixes Storage Memory losing bookcases on load. Its <c>CompBookcaseMemory</c> keeps a bookcase's books aside while the
/// bookcase is despawned (lifted for a gravship flight, uninstalled) and saves both its "books are cached" flag and the
/// books under the same label, <c>cachedBooks</c>. With books cached the save holds <c>&lt;cachedBooks&gt;True&lt;/cachedBooks&gt;</c>
/// and then the list; on load the list is read from the first node of that name, the flag, which throws in
/// <c>ScribeExtractor.SaveableFromNode</c>, and the game drops the whole bookcase. With nothing cached the empty list node is
/// read as the flag and logs "Exception parsing node &lt;cachedBooks /&gt;".
/// <para>
/// A prefix replaces <c>PostExposeData</c>: the flag keeps its label and the list is saved as <c>ordo_cachedBooks</c>. Loading
/// a save in Storage Memory's own format, the <c>cachedBooks</c> node holding the books is renamed <c>ordo_cachedBooks</c> and
/// the empty one dropped before either is read. There's no setting: a bookcase saved with books in the new format would lose
/// them to Storage Memory's own code. Without Tweaks, the bookcase loads with the flag on and no books.
/// </para>
/// </summary>
[StaticConstructorOnStartup]
public static class StorageMemoryBookcaseSave
{
    private const string CompTypeName = "StorageMemory.BuildingBookcase.CompBookcaseMemory";
    private const string SharedLabel = "cachedBooks";
    private const string ListLabel = "ordo_cachedBooks";

    private static AccessTools.FieldRef<object, List<Thing>> cachedBooks;
    private static AccessTools.FieldRef<object, bool> useCachedBooks;

    static StorageMemoryBookcaseSave()
    {
        if (!ModsConfig.IsActive("Karshou.StorageMemory"))
            return;

        // By name, so Tweaks needs no reference to Storage Memory's assembly
        var type = AccessTools.TypeByName(CompTypeName);
        if (type == null || AccessTools.Field(type, "_cachedBooks") == null || AccessTools.Field(type, "_useCachedBooks") == null)
        {
            Log.Warning($"[Tweaks] Found no {CompTypeName} with _cachedBooks and _useCachedBooks, so Storage Memory's bookcases can still be lost on load.");
            return;
        }

        cachedBooks = AccessTools.FieldRefAccess<List<Thing>>(type, "_cachedBooks");
        useCachedBooks = AccessTools.FieldRefAccess<bool>(type, "_useCachedBooks");
        new Harmony(typeof(StorageMemoryBookcaseSave).Namespace).TryPatch(
            AccessTools.Method(type, "PostExposeData"),
            $"{CompTypeName}.PostExposeData",
            "Storage Memory's bookcases holding cached books are lost on load",
            prefix: new HarmonyMethod(typeof(StorageMemoryBookcaseSave), nameof(Prefix_PostExposeData))
        );
    }

    public static bool Prefix_PostExposeData(
        ThingComp __instance
    )
    {
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            MoveOldList(Scribe.loader?.curXmlParent);

        ref var use = ref useCachedBooks(__instance);
        ref var books = ref cachedBooks(__instance);
        Scribe_Values.Look(ref use, SharedLabel);
        Scribe_Collections.Look(ref books, ListLabel, LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            books ??= new List<Thing>();

        return false;
    }

    // Storage Memory's format: up to two nodes named cachedBooks, the flag ("True") and the list (<li> children, or empty).
    // The list's node, if it has books, moves to its own label; an empty one goes, so the flag is read from the right node.
    private static void MoveOldList(
        XmlNode parent
    )
    {
        if (parent == null || parent[ListLabel] != null)
            return;

        foreach (var node in parent.ChildNodes.OfType<XmlElement>().Where(n => n.Name == SharedLabel).ToList())
        {
            var children = node.ChildNodes.OfType<XmlElement>().ToList();
            if (children.Count == 0 && node.InnerText.Trim().Length > 0)
                continue;

            try
            {
                if (children.Count > 0)
                {
                    var moved = parent.OwnerDocument!.CreateElement(ListLabel);
                    foreach (var child in children)
                        moved.AppendChild(child);
                    parent.AppendChild(moved);
                }

                parent.RemoveChild(node);
            }
            catch (Exception e)
            {
                Log.Warning($"[Tweaks] Couldn't read Storage Memory's cached books in its old format: {e}");
            }
        }
    }
}
