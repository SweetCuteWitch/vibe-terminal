using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using VibeTerminal.Core.Updates;

namespace VibeTerminal.Shell;

/// <summary>Finds a newer release on GitHub, downloads its portable zip and puts it in place of this copy.</summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    public static Version Current => Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));
    public static string AppDir => AppContext.BaseDirectory;

    /// <summary>VIBE_TERMINAL_UPDATE_URL points a test run at its own release answer; "off" disables checks.</summary>
    private static string? FeedUrl =>
        Environment.GetEnvironmentVariable("VIBE_TERMINAL_UPDATE_URL") switch
        {
            "off" => null,
            { Length: > 0 } custom => custom,
            _ => ReleaseFeed.LatestUrl,
        };

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("VibeTerminal-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>The newer release, or null (none, offline, rate-limited, anything odd).</summary>
    public static async Task<UpdateInfo?> CheckAsync()
    {
        if (FeedUrl is not { } url) return null;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var json = await Http.GetStringAsync(url, cts.Token);
            var info = ReleaseFeed.Parse(json);
            return ReleaseFeed.IsNewer(info, Current) ? info : null;
        }
        catch { return null; }
    }

    /// <summary>Downloads and unpacks the release; returns the folder with its files.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<int> percent)
    {
        var work = Path.Combine(Path.GetTempPath(), "VibeTerminal-update", info.Version.ToString());
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, ReleaseFeed.AssetName);

        using (var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1, read = 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(zip);
            var buf = new byte[81920];
            int n, last = -1;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                read += n;
                if (total > 0 && (int)(read * 100 / total) is var p && p != last) percent.Report(last = p);
            }
        }

        var files = Path.Combine(work, "files");
        ZipFile.ExtractToDirectory(zip, files);
        if (!File.Exists(Path.Combine(files, "VibeTerminal.exe")))
            throw new InvalidDataException("в архиве обновления нет VibeTerminal.exe");
        return files;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
