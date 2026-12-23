using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using ModForge.Core.Network;

namespace ModForge.Client;

public sealed class SingleplayerSession
{
    private readonly ModForge game;
    private readonly object sync = new();
    private readonly CancellationTokenSource cancellation = new();
    private Process server;
    private bool stopped;

    public SingleplayerSession(ModForge game)
    {
        this.game = game;
        Client.Disconnect();
        game.Exiting += OnExiting;
    }

    public static string ServerDirectory
    {
        get
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, "ModForge.Server");
                if (File.Exists(Path.Combine(candidate, "ModForge.Server.csproj"))) return candidate;
            }
            string bundled = Path.Combine(AppContext.BaseDirectory, "LocalServer");
            if (File.Exists(Path.Combine(bundled, "ModForge.Server.dll"))) return bundled;
            return AppContext.BaseDirectory;
        }
    }

    public static string SavesDirectory => File.Exists(Path.Combine(ServerDirectory, "ModForge.Server.csproj"))
        ? Path.Combine(ServerDirectory, "Saves")
        : Path.Combine(GameSettings.SettingsDirectory(), "ModForge", "Saves");

    private static string ServerAssembly()
    {
        string directory = ServerDirectory;
        string packaged = Path.Combine(directory, "ModForge.Server.dll");
        if (File.Exists(packaged)) return packaged;
        string currentConfiguration = new DirectoryInfo(AppContext.BaseDirectory).Parent?.Name;
        if (currentConfiguration == "Debug" || currentConfiguration == "Release")
        {
            string current = Path.Combine(directory, "bin", currentConfiguration, "net10.0", "ModForge.Server.dll");
            if (File.Exists(current)) return current;
        }
        foreach (string configuration in new[] { "Debug", "Release" })
        {
            string candidate = Path.Combine(directory, "bin", configuration, "net10.0", "ModForge.Server.dll");
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("Server build not found. Build ModForge.Server first.");
    }

    public async Task StartAsync(string save)
    {
        try
        {
            string assembly = ServerAssembly();
            int port = FindPort();
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var authorized = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string username = GameSettings.NormalizeUsername(GameSettings.Current.Username);
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(SavesDirectory),
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.ArgumentList.Add(assembly);
            start.ArgumentList.Add("--save");
            start.ArgumentList.Add(save);
            start.ArgumentList.Add("--port");
            start.ArgumentList.Add(port.ToString());
            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, args) =>
            {
                if (IsServerReadyMessage(args.Data)) ready.TrySetResult(true);
                else if (args.Data == $"{username} is now an operator.") authorized.TrySetResult(true);
                else if (args.Data != null) Console.WriteLine("[Local server] " + args.Data);
            };
            process.ErrorDataReceived += (_, args) =>
            {
                if (args.Data != null) Console.Error.WriteLine("[Local server] " + args.Data);
            };
            process.Exited += (_, _) =>
            {
                var error = new InvalidOperationException("Local server exited during startup. Check the console for details.");
                ready.TrySetException(error);
                authorized.TrySetException(error);
            };
            lock (sync)
            {
                if (stopped) throw new OperationCanceledException();
                if (!process.Start()) throw new InvalidOperationException("Could not start the local server.");
                server = process;
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellation.Token);
            lock (sync)
            {
                if (stopped) throw new OperationCanceledException();
                process.StandardInput.WriteLine("/op " + username);
                process.StandardInput.Flush();
            }
            await authorized.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellation.Token);
            lock (sync)
            {
                if (stopped) throw new OperationCanceledException();
                Client.Connect("127.0.0.1", (short)port, username);
                Client.Disconnected += OnDisconnected;
            }
            if (!Client.IsConnected)
                throw new InvalidOperationException("Local server disconnected during startup.");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private static bool IsServerReadyMessage(string message)
    {
        const string prefix = "Server started (tick limit: ";
        const string suffix = " TPS)";
        return message == "Server started" ||
            (message != null && message.StartsWith(prefix, StringComparison.Ordinal) &&
             message.EndsWith(suffix, StringComparison.Ordinal) &&
             int.TryParse(message.AsSpan(prefix.Length, message.Length - prefix.Length - suffix.Length), out int tps) &&
             tps is >= ServerTickProtocol.MinTicksPerSecond and <= ServerTickProtocol.MaxTicksPerSecond);
    }

    private static int FindPort()
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            int port = RandomNumberGenerator.GetInt32(20000, 32768);
            var listener = new TcpListener(IPAddress.Loopback, port);
            try { listener.Start(); return port; }
            catch (SocketException) { }
            finally { listener.Stop(); }
        }
        throw new IOException("No local port available.");
    }

    private void OnExiting(object sender, EventArgs args) => Stop();
    private void OnDisconnected()
    {
        if (!Client.IsConnected) Stop();
    }

    public void Stop()
    {
        Process process;
        lock (sync)
        {
            if (stopped) return;
            stopped = true;
            cancellation.Cancel();
            process = server;
            server = null;
        }
        Client.Disconnected -= OnDisconnected;
        game.Exiting -= OnExiting;
        Client.Disconnect();
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                process.StandardInput.WriteLine("/quit");
                process.StandardInput.Flush();
                if (!process.WaitForExit(2000))
                {
                    process.Kill(true);
                    process.WaitForExit();
                }
            }
        }
        catch (InvalidOperationException) { }
        catch (IOException)
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { }
        }
        finally { process.Dispose(); }
    }
}