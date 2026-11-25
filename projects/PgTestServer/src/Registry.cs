using System.Globalization;
using System.Runtime.InteropServices;

namespace PgTestServer;

/// <summary>Where the container listens and who uses it, shared through files.</summary>
internal sealed class Registry
{
    private readonly string _dir;

    private Registry(string dir) => _dir = dir;

    public static Registry Open()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"pgtest-{NativeMethods.GetEuid()}");
        Directory.CreateDirectory(Path.Combine(dir, "pids"));

        var registry = new Registry(dir);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => registry.Cleanup();
        return registry;
    }

    /// <summary>Serializes startup and cleanup across processes.</summary>
    public RegistryLock Lock()
    {
        var file = new FileStream(
            Path.Combine(_dir, "lock"),
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.ReadWrite);

        while (true)
        {
            if (NativeMethods.Flock((int)file.SafeFileHandle.DangerousGetHandle(), NativeMethods.LockEx) == 0)
            {
                return new RegistryLock(file);
            }

            var error = Marshal.GetLastPInvokeError();
            if (error != NativeMethods.Eintr)
            {
                file.Dispose();
                throw new IOException($"failed to lock the shared test server (errno {error})");
            }
        }
    }

    public ServerInfo? Info()
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(Path.Combine(_dir, "server"));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (lines.Length < 3 || !int.TryParse(lines[2], CultureInfo.InvariantCulture, out var port))
        {
            return null;
        }

        return new ServerInfo(lines[0], lines[1], port);
    }

    public void WriteInfo(ServerInfo info) =>
        File.WriteAllText(
            Path.Combine(_dir, "server"),
            $"{info.Image}\n{info.Container}\n{info.Port.ToString(CultureInfo.InvariantCulture)}\n");

    public void Register() => File.WriteAllBytes(PidFile(), []);

    public void Unregister() => TryDelete(PidFile());

    /// <summary>Forgets the users that died without running their cleanup.</summary>
    public void Prune()
    {
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(Path.Combine(_dir, "pids"));
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            if (!int.TryParse(Path.GetFileName(entry), CultureInfo.InvariantCulture, out var pid))
            {
                continue;
            }

            if (!NativeMethods.IsAlive(pid))
            {
                TryDelete(entry);
            }
        }
    }

    public bool HasUsers()
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(Path.Combine(_dir, "pids")).Any();
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Cleanup()
    {
        try
        {
            using var slot = Lock();
            Unregister();
            Prune();

            if (!HasUsers() && Info() is { } info)
            {
                // Forget the container before removing it: process exit may cut this
                // handler short while `podman rm` runs, and a stale entry would make
                // the next process reuse a container that is going away.
                TryDelete(Path.Combine(_dir, "server"));
                Podman.Remove(info.Container);
            }
        }
        catch
        {
            // The process is exiting; nothing useful is left to do.
        }
    }

    private string PidFile() =>
        Path.Combine(_dir, "pids", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed record ServerInfo(string Image, string Container, int Port);

internal sealed class RegistryLock(FileStream file) : IDisposable
{
    private FileStream? _file = file;

    public void Dispose()
    {
        var file = _file;
        if (file is null)
        {
            return;
        }

        _file = null;
        if (NativeMethods.Flock((int)file.SafeFileHandle.DangerousGetHandle(), NativeMethods.LockUn) != 0)
        {
            // Unlocking is best effort; disposing the descriptor releases the lock anyway.
        }

        file.Dispose();
    }
}

internal static class NativeMethods
{
    public const int LockEx = 2;
    public const int LockUn = 8;
    public const int Eintr = 4;

    private const int Eperm = 1;

    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    public static extern int Flock(int fd, int operation);

    [DllImport("libc", EntryPoint = "geteuid", SetLastError = true)]
    private static extern uint GetEffectiveUid();

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    public static int GetEuid() => (int)GetEffectiveUid();

    public static bool IsAlive(int pid)
    {
        if (Kill(pid, 0) == 0)
        {
            return true;
        }

        // A live process of another user answers with EPERM instead of ESRCH.
        return Marshal.GetLastPInvokeError() == Eperm;
    }
}
