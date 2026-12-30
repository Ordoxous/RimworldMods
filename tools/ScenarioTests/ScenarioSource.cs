using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Ordo.ScenarioTests;

public sealed record ScenarioEntry(string Mod, string Name, string[] Suites, string TypeName, string Method, string File, int Line)
{
    // As tools/test_matrix.ps1 names it
    public string Key => $"{Mod}/{Name}";

    // Rider finds the class and method in BridgeTools by this, and shows the scenario under them
    public string FullName => string.Join('.', new[] { TypeName, Method, Name }.Where(part => part != null));
}

// Reads the scenarios from their source, since their lists can't be loaded outside the game
public static class ScenarioSource
{
    // new("name", "suites", Method, ...) or new("name", "suites", context => Method(context, ...), ...)
    private static readonly Regex Entry = new(@"\bnew(?:\s+Scenario)?\(\s*""(?<name>\w+)"",\s*""(?<suites>[^""]*)"",\s*(?:(?:async\s+)?\w+\s*=>\s*(?:await\s+)?(?<method>\w+)\(|(?<method>\w+)\s*[,)])?", RegexOptions.Compiled);

    private static readonly Regex Class = new(@"^\s*(?:public|internal)\s+static\s+(?:partial\s+)?class\s+(\w+)", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex Namespace = new(@"^\s*namespace\s+([\w.]+)", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex Set = new(@"\(""(?<id>[\w.]+)"",\s*\(\)\s*=>(?<lists>.*)", RegexOptions.Compiled);

    // The checkout a build of BridgeTools belongs to
    public static string FindRoot(string path)
    {
        for (var directory = new FileInfo(path).Directory; directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "tools", "test_matrix.ps1")))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    public static List<ScenarioEntry> Read(string root)
    {
        var scenarios = Path.Combine(root, "tools", "BridgeTools", "Scenarios");
        var files = Directory.GetFiles(scenarios, "*.cs", SearchOption.AllDirectories).ToList();
        // The MultiFloors fork has its own, when it's checked out
        var fork = Path.Combine(root, "MultiFloors", "tests");
        if (Directory.Exists(fork))
        {
            files.AddRange(Directory.GetFiles(fork, "*.cs", SearchOption.AllDirectories));
        }

        var mods = ReadMods(File.ReadAllText(Path.Combine(scenarios, "ScenarioSets.cs")));
        return files.SelectMany(file => ReadFile(file, mods)).DistinctBy(entry => entry.Key).ToList();
    }

    // The mod folder each scenario class is for
    private static Dictionary<string, string> ReadMods(string text) => Set.Matches(text)
        .SelectMany(set => Regex.Matches(set.Groups["lists"].Value, @"(\w+)\.All\b").Select(list => (Type: list.Groups[1].Value, Mod: set.Groups["id"].Value.Split('.')[^1])))
        .ToDictionary(pair => pair.Type, pair => pair.Mod);

    private static IEnumerable<ScenarioEntry> ReadFile(string file, Dictionary<string, string> mods)
    {
        var text = File.ReadAllText(file);
        var classes = Class.Matches(text);
        var space = Namespace.Match(text).Groups[1].Value;
        foreach (Match match in Entry.Matches(text))
        {
            var type = classes.LastOrDefault(one => one.Index < match.Index)?.Groups[1].Value;
            if (type == null || !mods.TryGetValue(type, out var mod))
            {
                continue;
            }

            var method = match.Groups["method"].Success ? match.Groups["method"].Value : null;
            yield return new ScenarioEntry(
                mod,
                match.Groups["name"].Value,
                match.Groups["suites"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                $"{space}.{type}",
                method,
                file,
                text.AsSpan(0, match.Index).Count('\n') + 1
            );
        }
    }
}
