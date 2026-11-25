using System.Diagnostics;

namespace PgTestServer;

/// <summary>Thin wrapper over the <c>podman</c> CLI.</summary>
internal static class Podman
{
    public static async Task StartAsync(string container, int port, string image)
    {
        var startInfo = new ProcessStartInfo("podman")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in Arguments(container, port, image))
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("failed to start `podman`");
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"failed to start `podman`: {exception.Message}. Install Podman from https://podman.io first.",
                exception);
        }

        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(process.WaitForExitAsync(), stdout, stderr).ConfigureAwait(false);

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"`podman run` failed: {(await stderr.ConfigureAwait(false)).Trim()}");
            }
        }
    }

    public static void Remove(string container)
    {
        var startInfo = new ProcessStartInfo("podman")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in (string[])["rm", "--force", "--time", "0", container])
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return;
            }

            process.WaitForExit();
            process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
        }
        catch
        {
            // Best effort; the container is disposable.
        }
    }

    private static string[] Arguments(string container, int port, string image) =>
    [
        "run",
        "--rm",
        "--detach",
        "--name",
        container,
        // Keeps the data directory in RAM; applies to whatever path the image declares as a volume.
        "--image-volume",
        "tmpfs",
        "--publish",
        $"127.0.0.1:{port}:5432",
        "--env",
        "POSTGRES_USER=postgres",
        "--env",
        "POSTGRES_PASSWORD=postgres",
        "--env",
        "POSTGRES_DB=postgres",
        image,
    ];
}
