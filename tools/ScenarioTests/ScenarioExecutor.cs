using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Adapter;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Logging;

namespace Ordo.ScenarioTests;

// Runs the chosen scenarios with tools/test_matrix.ps1, which deploys what they test and starts the games, and reports what it
// writes to its events file. When the tests are debugged, one game runs at a time, and Rider's debugger is attached to it before
// its scenarios start.
[ExtensionUri(Uri)]
public sealed class ScenarioExecutor : ITestExecutor
{
    public const string Uri = "executor://ordo-scenarios";

    private readonly CancellationTokenSource _cancel = new();

    public void Cancel() => _cancel.Cancel();

    public void RunTests(IEnumerable<string> sources, IRunContext runContext, IFrameworkHandle frameworkHandle) =>
        RunTests(ScenarioDiscoverer.Find(sources), runContext, frameworkHandle);

    public void RunTests(IEnumerable<TestCase> tests, IRunContext runContext, IFrameworkHandle frameworkHandle)
    {
        foreach (var group in tests.GroupBy(test => test.Source))
        {
            var root = ScenarioSource.FindRoot(group.Key);
            var keys = ScenarioSource.Read(root).ToDictionary(entry => entry.FullName, entry => entry.Key);
            var wanted = group.Where(test => keys.ContainsKey(test.FullyQualifiedName)).ToDictionary(test => keys[test.FullyQualifiedName]);
            if (wanted.Count > 0 && !_cancel.IsCancellationRequested)
            {
                Run(root, wanted, runContext.IsBeingDebugged, frameworkHandle);
            }
        }
    }

    private void Run(string root, Dictionary<string, TestCase> wanted, bool debug, IFrameworkHandle handle)
    {
        var folder = Directory.CreateTempSubdirectory("ordo-scenarios-").FullName;
        var testsFile = Path.Combine(folder, "tests.txt");
        var eventsFile = Path.Combine(folder, "events.jsonl");
        File.WriteAllLines(testsFile, wanted.Keys);
        File.WriteAllText(eventsFile, "");

        var start = new ProcessStartInfo("pwsh") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        var mods = string.Join(',', wanted.Keys.Select(key => key.Split('/')[0]).Distinct());
        foreach (var argument in new[] { "-NoProfile", "-File", Path.Combine(root, "tools", "test_matrix.ps1"), "-Mod", mods, "-Deploy", "-Windowed", "-Keep", "-TestsFile", testsFile, "-EventsFile", eventsFile })
        {
            start.ArgumentList.Add(argument);
        }

        if (debug)
        {
            start.ArgumentList.Add("-WaitForDebugger");
        }

        var output = new List<string>();
        var left = new Dictionary<string, TestCase>(wanted);
        var started = new HashSet<string>();
        try
        {
            using var process = Process.Start(start);
            // Its children are test games, which it ends when it's killed, and builds
            using var stop = _cancel.Token.Register(() => process.Kill(true));
            void Hear(string line)
            {
                if (line != null)
                {
                    lock (output)
                    {
                        output.Add(line);
                    }

                    handle.SendMessage(TestMessageLevel.Informational, line);
                }
            }

            process.OutputDataReceived += (_, line) => Hear(line.Data);
            process.ErrorDataReceived += (_, line) => Hear(line.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using (var events = new StreamReader(new FileStream(eventsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            {
                var unfinished = "";
                bool ended;
                do
                {
                    ended = process.WaitForExit(200);
                    var lines = (unfinished + events.ReadToEnd()).Split('\n');
                    unfinished = lines[^1];
                    foreach (var line in lines[..^1].Where(line => line.Trim().Length > 0))
                    {
                        Handle(line, Path.Combine(root, "RimworldMods.slnx"), wanted, left, started, handle);
                    }
                }
                while (!ended);
            }

            process.WaitForExit();
            if (_cancel.IsCancellationRequested)
            {
                return;
            }

            // Such as when the build failed or no test slot was free
            string last;
            lock (output)
            {
                last = string.Join(Environment.NewLine, output.TakeLast(20));
            }

            foreach (var test in left.Values)
            {
                Record(handle, test, TestOutcome.Failed, $"It didn't run. test_matrix.ps1 ended with exit code {process.ExitCode}:{Environment.NewLine}{last}", 0);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
                // Still open in a process that is ending
            }
        }
    }

    private static void Handle(string line, string solution, Dictionary<string, TestCase> wanted, Dictionary<string, TestCase> left, HashSet<string> started, IFrameworkHandle handle)
    {
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        string Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        string Lines(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            ? string.Join(Environment.NewLine, value.EnumerateArray().Select(item => item.ToString()))
            : null;

        switch (Text("event"))
        {
            case "start" when Text("test") is { } key && left.TryGetValue(key, out var starting) && started.Add(key):
                handle.RecordStart(starting);
                break;
            case "debug":
                var pid = root.GetProperty("pid").GetInt32();
                try
                {
                    Attach(pid, solution);
                }
                catch (Exception exception)
                {
                    handle.SendMessage(TestMessageLevel.Warning, $"Attach the debugger to pid {pid} yourself, with Run > Attach to Process: {exception.Message}");
                }

                break;
            case "result" when Text("test") is { } name && left.Remove(name, out var test):
                var notes = new[] { ("Profile", Text("profile")), ("Leaked", Lines("leaks")), ("Not checked", Lines("notChecked")) }
                    .Where(note => note.Item2 != null).Select(note => $"{note.Item1}: {note.Item2}");
                var outcome = Text("status") switch { "pass" => TestOutcome.Passed, "skip" => TestOutcome.Skipped, _ => TestOutcome.Failed };
                Record(handle, test, outcome, Lines("failures") ?? Text("reason"), root.TryGetProperty("seconds", out var seconds) && seconds.ValueKind == JsonValueKind.Number ? seconds.GetDouble() : 0, string.Join(Environment.NewLine, notes), started.Contains(name));
                break;
        }
    }

    // Through Rider's command line, which passes it on to the Rider that has the solution open. The adapter API has a call for this,
    // IFrameworkHandle2.AttachDebuggerToProcess, but Rider 2026.3 doesn't support it. test_matrix.ps1 sees when it's attached.
    private static void Attach(int pid, string solution)
    {
        var rider = Process.GetProcessesByName("rider64").FirstOrDefault()?.MainModule?.FileName ?? throw new InvalidOperationException("no running Rider found");
        var start = new ProcessStartInfo(rider) { UseShellExecute = false };
        foreach (var argument in new[] { "attach-to-process", "netcore", pid.ToString(), solution })
        {
            start.ArgumentList.Add(argument);
        }

        Process.Start(start)?.Dispose();
    }

    private static void Record(IFrameworkHandle handle, TestCase test, TestOutcome outcome, string message, double seconds, string output = null, bool started = false)
    {
        var result = new TestResult(test) { Outcome = outcome, ErrorMessage = message, Duration = TimeSpan.FromSeconds(seconds) };
        if (!string.IsNullOrEmpty(output))
        {
            result.Messages.Add(new TestResultMessage(TestResultMessage.StandardOutCategory, output));
        }

        if (!started)
        {
            handle.RecordStart(test);
        }

        handle.RecordResult(result);
        handle.RecordEnd(test, outcome);
    }
}
