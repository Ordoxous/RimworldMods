using System;
using System.Threading;

namespace Ordo.BridgeTools.Scenarios;

// Several test games can run at once (tools/test_matrix.ps1), and each reads, changes and writes back the same files of results
// and requirements. Holding this keeps one game from losing what another just wrote.
public sealed class FileTurn : IDisposable
{
    private readonly Mutex mutex = new(false, @"Local\OrdoScenarioFiles");

    public static FileTurn Take()
    {
        var turn = new FileTurn();
        try
        {
            if (!turn.mutex.WaitOne(TimeSpan.FromSeconds(30)))
            {
                turn.mutex.Dispose();
                throw new TimeoutException("another test game kept the result files for 30 s");
            }
        }
        catch (AbandonedMutexException)
        {
            // The game holding it was stopped, and it's ours now. Files are replaced whole, so none is half written.
        }

        return turn;
    }

    public void Dispose()
    {
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
