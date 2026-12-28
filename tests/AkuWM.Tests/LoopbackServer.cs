using System.Net;
using System.Net.Sockets;
using AkuWM.Core.Compat;

namespace AkuWM.Tests;

/// <summary>
/// A <see cref="GlazeIpcServer"/> on a loopback port that is really its own.
/// </summary>
/// <remarks>
/// A free port is found by binding 0, reading the port and letting it go; the
/// server binds it a moment later. In between, any socket on the machine, from
/// this process or another, can take it; <c>[Collection("LoopbackPorts")]</c>
/// only keeps this assembly's own port tests apart, and they are its only TCP.
/// <see cref="GlazeIpcServer.Start"/> then returns false, and a test that did
/// not look failed later with "Connection refused" (CI run 52109058824,
/// 2026-12; what held the port there is not known). True from Start is the
/// only proof the port is ours, so pick and Start are retried until it is.
/// </remarks>
internal static class LoopbackServer
{
    private const int Attempts = 20;

    /// <param name="beforeStart">Runs on each candidate before its Start, for what has to be attached first.</param>
    public static GlazeIpcServer Start(
        Func<string, ExecResult> handle, out int port, Action<GlazeIpcServer>? beforeStart = null) =>
        Start(handle, out port, beforeStart, FreePort);

    /// <param name="pick">The port finder; replaced only by the test that makes the first pick lose.</param>
    internal static GlazeIpcServer Start(
        Func<string, ExecResult> handle, out int port, Action<GlazeIpcServer>? beforeStart, Func<int> pick)
    {
        string? lastRefusal = null;

        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            port = pick();
            var server = new GlazeIpcServer(port, handle);
            beforeStart?.Invoke(server);

            if (server.Start())
            {
                return server;
            }

            lastRefusal = server.Unavailable;

            // A port in use leaves a background retry running on it; disposing
            // stops it. Nothing was bound, so this completes without waiting.
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        throw new InvalidOperationException(
            $"no loopback port could be bound in {Attempts} attempts; the last: {lastRefusal ?? "no reason given"}");
    }

    /// <summary>
    /// A listener on a port the system picked, already bound: for a test that
    /// needs the port taken. Bound at once, so it cannot lose a race.
    /// </summary>
    public static TcpListener Squat(out int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return listener;
    }

    internal static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
