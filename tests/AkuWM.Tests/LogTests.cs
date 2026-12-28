using AkuWM.Core.Logging;
using Xunit;

namespace AkuWM.Tests;

/// <summary>
/// The log has to look after itself, because debug tracing is left on.
/// </summary>
[Collection(nameof(LogTests))]
public class LogTests
{
    [Fact]
    public async Task A_running_log_rolls_over_instead_of_growing_for_ever()
    {
        string dir = Path.Combine(
            Path.GetTempPath(), "akuwm-log-" + Guid.NewGuid().ToString("n")[..12]);

        try
        {
            // Rotation used to happen only when the daemon STARTED. With debug
            // tracing on the log is megabytes an hour -- every frame the bar
            // exchanges goes through it -- and a daemon that runs for days
            // never got the chance.
            Log.ToDirectory(dir, maxBytes: 4096);
            Log.Level = LogLevel.Info;

            for (int i = 0; i < 400; i++)
            {
                Log.Info($"a line long enough to matter, number {i}, padded {new string('x', 60)}");
            }

            // The writer is a thread of its own now; the file is behind the queue.
            // Flush gives up after 2 s, and an empty queue only means the last
            // line was taken: the writer may still be waiting for the lock with
            // it and roll just after Flush lets go -- the live file moved aside,
            // the new one not yet open. So the files are waited for, not read
            // once (flaky under load, 2026-12).
            Log.Flush();

            string live = Path.Combine(dir, "akuwm.log");
            Assert.True(
                await Eventually.Holds(() => File.Exists(live) && File.Exists(live + ".1")),
                $"the live log and the previous one should both be there: {File.Exists(live)}, {File.Exists(live + ".1")}");

            // The live one is bounded; without rolling it would hold all 400,
            // and it only ever grows until it rolls.
            Assert.True(
                await Eventually.Holds(() => LengthOf(live) is >= 0 and <= 4096 * 2),
                $"the live log is {LengthOf(live)} bytes");
        }
        finally
        {
            Log.ToConsoleOnly();
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static long LengthOf(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (FileNotFoundException)
        {
            return -1; // inside a roll
        }
    }
}

/// <summary>
/// The log is one static for the whole process: while this test points it at a
/// file of its own, every other test that logs writes there too and makes it roll.
/// </summary>
[CollectionDefinition(nameof(LogTests), DisableParallelization = true)]
public sealed class LogTestsCollection;
