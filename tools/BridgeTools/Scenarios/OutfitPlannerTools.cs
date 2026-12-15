using System.Runtime.CompilerServices;
using DubsMintMenus;

namespace Ordo.BridgeTools.Scenarios;

// Reads and cleans up Dubs Mint Menus' bench templates for the export scenario. Loops, not lambdas: a lambda that
// captures nothing is cached in a static field of a delegate type naming FBenchTemplate, which dev mode reads even
// when Mint isn't loaded.
public static class MintTools
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int TemplateCount(
        string name
    )
    {
        var count = 0;
        foreach (var template in Settings.fbenchTemplates)
        {
            if (template.Name == name)
            {
                count++;
            }
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string TemplateBench(
        string name
    )
    {
        foreach (var template in Settings.fbenchTemplates)
        {
            if (template.Name == name)
            {
                return template.BenchDef;
            }
        }

        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool LoadIdsUnique()
    {
        var seen = new System.Collections.Generic.HashSet<int>();
        foreach (var template in Settings.fbenchTemplates)
        {
            foreach (var bill in template.FBills)
            {
                if (!seen.Add(bill.loadID))
                {
                    return false;
                }
            }
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RemoveTemplate(
        string name
    )
    {
        for (var i = Settings.fbenchTemplates.Count - 1; i >= 0; i--)
        {
            if (Settings.fbenchTemplates[i].Name == name)
            {
                Settings.fbenchTemplates.RemoveAt(i);
            }
        }

        DubsMintMenusMod.Settings.Write();
    }
}
