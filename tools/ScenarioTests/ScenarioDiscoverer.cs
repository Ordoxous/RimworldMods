using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Adapter;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Logging;

namespace Ordo.ScenarioTests;

[FileExtension(".dll")]
[DefaultExecutorUri(ScenarioExecutor.Uri)]
public sealed class ScenarioDiscoverer : ITestDiscoverer
{
    public void DiscoverTests(IEnumerable<string> sources, IDiscoveryContext discoveryContext, IMessageLogger logger, ITestCaseDiscoverySink discoverySink)
    {
        foreach (var test in Find(sources))
        {
            discoverySink.SendTestCase(test);
        }
    }

    public static IEnumerable<TestCase> Find(IEnumerable<string> sources)
    {
        foreach (var source in sources.Where(source => source.EndsWith("Ordo.BridgeTools.dll", StringComparison.OrdinalIgnoreCase)))
        {
            if (ScenarioSource.FindRoot(source) is not { } root)
            {
                continue;
            }

            foreach (var entry in ScenarioSource.Read(root))
            {
                var test = new TestCase(entry.FullName, new Uri(ScenarioExecutor.Uri), source)
                {
                    DisplayName = entry.Name,
                    CodeFilePath = entry.File,
                    LineNumber = entry.Line
                };
                // Suites and mods become Rider's categories, to group and filter by
                test.Traits.Add("Category", entry.Mod);
                foreach (var suite in entry.Suites)
                {
                    test.Traits.Add("Category", suite);
                }

                yield return test;
            }
        }
    }
}
