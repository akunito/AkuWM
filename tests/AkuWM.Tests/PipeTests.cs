using AkuWM.Core.Commands;
using AkuWM.Core.Config;
using AkuWM.Core.Ipc;
using Xunit;

namespace AkuWM.Tests;

/// <summary>
/// The pipe, end to end. .NET maps a named pipe onto a Unix socket, so this
/// runs on Linux as well as on the desk -- the transport is exercised in CI,
/// and only its Windows ACL is left to the machine itself.
/// </summary>
public class PipeTests
{
    private static string UniqueName() => "akuwm-test-" + Guid.NewGuid().ToString("n")[..12];

    private static CommandRouter Router(TempDir dir)
    {
        var paths = new ConfigPaths(dir.Path, "TEST", dir.Path);
        return new CommandRouter(new ConfigCommands(paths), new DoctorCommand(paths, () => true));
    }

    [Fact]
    public async Task ACommandGoesDownThePipeAndTheAnswerComesBack()
    {
        using var dir = new TempDir();
        string name = UniqueName();
        await using var server = new PipeServer(Router(dir), name);
        server.Start(instances: 2);

        CommandResponse response = new PipeClient(name).Send("version");

        Assert.True(response.Success, response.Error);
        Assert.Equal("version", response.Command);
        Assert.NotNull(response.Data!["version"]);
    }

    [Fact]
    public async Task AFailingCommandComesBackAsAFailureNotAnException()
    {
        using var dir = new TempDir();
        string name = UniqueName();
        await using var server = new PipeServer(Router(dir), name);
        server.Start(instances: 1);

        CommandResponse response = new PipeClient(name).Send("nonsense");

        Assert.False(response.Success);
        Assert.NotNull(response.Error);
    }

    [Fact]
    public async Task SeveralCommandsInARowAreServed()
    {
        using var dir = new TempDir();
        string name = UniqueName();
        await using var server = new PipeServer(Router(dir), name);
        server.Start(instances: 2);

        var client = new PipeClient(name);
        for (int i = 0; i < 5; i++)
        {
            Assert.True(client.Send("version").Success);
        }
    }

    [Fact]
    public void WithNothingListeningTheClientSaysSoQuickly()
    {
        CommandResponse response = new PipeClient(UniqueName()).Send("version", timeoutMs: 300);

        Assert.False(response.Success);
        Assert.Contains("not running", response.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IsRunningTellsTheTwoApart()
    {
        using var dir = new TempDir();
        string name = UniqueName();

        Assert.False(new PipeClient(name).IsRunning(300));

        await using var server = new PipeServer(Router(dir), name);
        server.Start(instances: 1);

        // Start returns before its listener has created the pipe: that runs on
        // the pool, and on a loaded runner it did not within 2 s (CI
        // 2026-10-01 and 10-02, both OSes). Connect waits for the pipe to
        // appear, so a long timeout costs nothing when the server is up.
        Assert.True(new PipeClient(name).IsRunning((int)Eventually.Deadline.TotalMilliseconds));
    }

    [Fact]
    public async Task ExitIsAnsweredAndThenAsksTheDaemonToStop()
    {
        using var dir = new TempDir();
        string name = UniqueName();
        await using var server = new PipeServer(Router(dir), name);
        var asked = new TaskCompletionSource();
        server.ExitRequested += () => asked.TrySetResult();
        server.Start(instances: 1);

        Assert.True(new PipeClient(name).Send("exit").Success);

        await asked.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}

/// <summary>
/// Four listeners start at once. On Windows the first-created instance carries
/// FirstPipeInstance, and a sibling creating its plain instance first made
/// that one fail with ACCESS_DENIED (an ERR at every daemon start, 2026-09-30).
/// Linux has no such flag, so this proves the race is gone only where the
/// Windows job runs it; here it proves the serialisation costs nothing.
/// </summary>
public class PipeListenerRaceTests
{
    [Fact]
    public async Task Four_listeners_starting_together_never_complain()
    {
        for (int round = 0; round < 25; round++)
        {
            using var dir = new TempDir();
            string name = "akuwm-race-" + Guid.NewGuid().ToString("n")[..12];
            var paths = new ConfigPaths(dir.Path, "TEST", dir.Path);
            await using var server = new PipeServer(new CommandRouter(new ConfigCommands(paths), new DoctorCommand(paths, () => true)), name);
            server.Start(instances: 4);
            Assert.True(new PipeClient(name).Send("version").Success);
            await Task.Delay(20);
            Assert.False(server.Complained, $"a listener complained in round {round}");
        }
    }
}
