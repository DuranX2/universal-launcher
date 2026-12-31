using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace UniversalLauncher;

// New versions from the releases on GitHub. Only the program is replaced: the folder data beside it is not part of an update.
// The version that runs stays on the disk until the new one has shown its window, and comes back if that does not happen.
public static class Updater
{
    const string Releases = "https://api.github.com/repos/DuranX2/universal-launcher/releases/latest";
    const string Asset = "UniversalLauncher.exe";       // GitHub changes spaces in names
    const long Largest = 300 << 20;

    // Digest: the SHA-256 GitHub worked out when the file was put there
    public record Release(Version Version, string Notes, string Page, string Url, long Size, byte[] Digest);

    public class Failed(string why) : Exception(why);

    public static Version Current { get; } = Plain(Assembly.GetExecutingAssembly().GetName().Version!);
    public static string? Feed { get; set; }            // a stand-in for GitHub on this PC, for tests

    static string Exe => Environment.ProcessPath!;
    static string Fresh => Exe + ".new";
    static string Old => Exe + ".old";

    static readonly HttpClient web = Client();
    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("UniversalLauncher", Current.ToString()));
        return c;
    }

    static Version Plain(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    // The newest release, also when it is the one that runs. null: there is none, or it cannot be seen without signing in.
    public static async Task<Release?> Latest()
    {
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Get, Feed ?? Releases);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var answer = await web.SendAsync(request, stop.Token);
            if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            if (answer.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests) throw new Failed("GitHub wants a pause. Try again in an hour.");
            answer.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(stop.Token));
            var r = json.RootElement;
            if (!Version.TryParse(r.GetProperty("tag_name").GetString()!.TrimStart('v', 'V'), out var version)) throw new Failed("The newest release has no version number.");
            string notes = r.GetProperty("body").GetString() ?? "", page = r.GetProperty("html_url").GetString()!;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != Asset) continue;
                string? digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (digest?.StartsWith("sha256:") != true) throw new Failed("The newest release has no checksum, so it is not used.");
                return new(Plain(version), notes, page, a.GetProperty("browser_download_url").GetString()!, a.GetProperty("size").GetInt64(), Convert.FromHexString(digest[7..]));
            }
            throw new Failed($"The newest release has no {Asset}.");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { throw new Failed("GitHub could not be reached."); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException) { throw new Failed("The answer from GitHub was not understood."); }
    }

    // Puts the new program beside this one. It is only kept if it is exactly what the release lists.
    public static async Task Download(Release release, IProgress<double> progress, CancellationToken stop)
    {
        bool whole = false;
        try
        {
            if (!release.Url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && Feed == null) throw new Failed("The download is not on GitHub.");
            if (release.Size is <= 0 or > Largest) throw new Failed("The size of the download cannot be right.");
            using var answer = await web.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, stop);
            answer.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var from = await answer.Content.ReadAsStreamAsync(stop))
            using (var to = new FileStream(Fresh, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[128 << 10];
                long done = 0;
                for (int n; (n = await from.ReadAsync(buffer, stop)) > 0;)
                {
                    if ((done += n) > release.Size) throw new Failed("The download is larger than the release says.");
                    hash.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n), stop);
                    progress.Report((double)done / release.Size);
                }
                to.Flush(true);
                if (done != release.Size) throw new Failed("The download was cut off.");
            }
            if (!hash.GetHashAndReset().AsSpan().SequenceEqual(release.Digest)) throw new Failed("The download is not the file of the release.");
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(Fresh).FileVersion, out var v) || Plain(v) != release.Version)
                throw new Failed("The file of the release has another version number than the release.");
            whole = true;
        }
        catch (Exception e) when (e is HttpRequestException) { throw new Failed("The download failed: " + e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new Failed("The new version could not be saved beside this one: " + e.Message); }
        finally { if (!whole) Delete(Fresh); }
    }

    // Puts the new program in place and starts it. True once its window is there; if not, this program is back in its place.
    // The caller has saved everything and let go of what the new one needs.
    public static async Task<bool> Swap(string ready)
    {
        string settings = Path.Combine(App.Data, "settings.json"), kept = settings + ".before-update";
        try
        {
            if (File.Exists(settings)) File.Copy(settings, kept, true);
            Delete(Old);
            File.Move(Exe, Old);   // Windows lets a running program be renamed
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Delete(Fresh); throw new Failed("The new version could not be put in place: " + e.Message); }
        Process? started = null;
        bool good = false;
        try
        {
            File.Move(Fresh, Old[..^4]);
            using var shown = new EventWaitHandle(false, EventResetMode.ManualReset, ready);
            var start = new ProcessStartInfo(Old[..^4]) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Old)! };
            foreach (string a in Environment.GetCommandLineArgs().Skip(1).Where(a => a != "--updated")) start.ArgumentList.Add(a);
            start.ArgumentList.Add("--updated");
            started = Process.Start(start)!;
            for (DateTime end = DateTime.UtcNow.AddSeconds(45); DateTime.UtcNow < end && !started.HasExited && !good;) good = await Task.Run(() => shown.WaitOne(250));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        if (good) return true;

        try { if (started is { HasExited: false }) { started.Kill(true); started.WaitForExit(5000); } }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        for (int i = 0; ; i++)
            try
            {
                File.Move(Old, Old[..^4], true);
                if (File.Exists(kept)) File.Move(kept, settings, true);
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i == 20) throw new Failed($"The new version did not start, and this one could not be put back. Rename {Old} to {Path.GetFileName(Old[..^4])}.");
                await Task.Delay(250);
            }
        return false;
    }

    // what an update left, once the program before it is gone
    public static async void CleanUp()
    {
        string old = Old, fresh = Fresh;
        for (int i = 0; i < 20 && (File.Exists(old) || File.Exists(fresh)); i++)
        {
            Delete(old);
            Delete(fresh);
            await Task.Delay(1500);
        }
    }

    static void Delete(string file) { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
