using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

sealed record Update(Version Version, string Notes, string FileUrl, string Sha256);

/// <summary>A problem worth showing as it is. SignIn means that signing in to GitHub should fix it.</summary>
sealed class UpdateException(string message, bool signIn = false) : Exception(message) { public bool SignIn => signIn; }

/// <summary>
/// Gets new versions from this project's GitHub releases. This is the only code in WorkLapse that uses the internet.
/// The repository is private, so it asks Git for the GitHub sign-in already on this PC. WorkLapse never stores it.
/// </summary>
static class Updater
{
    const string FileName = "WorkLapse.zip", Old = ".old";
    static readonly string[] Needed = ["WorkLapse.exe", "WorkLapse.Viewer.exe", "WorkLapse.Viewer.dll", "WorkLapse.Core.dll"];

    // Replaced by tests.
    internal static HttpMessageHandler Handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) };
    internal static Func<string?> SignIn = AskGit;

    /// <summary>"owner/name", from RepositoryUrl in Directory.Build.props.</summary>
    static string Repository { get; } = new Uri(typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "RepositoryUrl").Value!).AbsolutePath.Trim('/');
    public static Version Current { get; } = Short(typeof(Updater).Assembly.GetName().Version!);
    static string WorkFolder => Path.Combine(AppPaths.Data, "Update");
    static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    /// <summary>The newest release if it is newer than this version, or null.</summary>
    public static async Task<Update?> Check(CancellationToken cancel = default)
    {
        using HttpResponseMessage r = await Get($"https://api.github.com/repos/{Repository}/releases/latest", "application/vnd.github+json", cancel);
        using JsonDocument json = JsonDocument.Parse(await r.Content.ReadAsStringAsync(cancel));
        JsonElement release = json.RootElement;
        if (!Version.TryParse(release.GetProperty("tag_name").GetString()?.TrimStart('v'), out Version? version)) throw new UpdateException("The latest release has no version number.");
        if (Short(version) <= Current) return null;
        foreach (JsonElement file in release.GetProperty("assets").EnumerateArray())
        {
            if (file.GetProperty("name").GetString() != FileName) continue;
            string digest = file.TryGetProperty("digest", out JsonElement d) ? d.GetString() ?? "" : "";
            if (!digest.StartsWith("sha256:")) break;
            string notes = release.TryGetProperty("body", out JsonElement b) ? b.GetString() ?? "" : "";
            return new Update(Short(version), notes.Trim(), file.GetProperty("url").GetString()!, digest[7..]);
        }
        throw new UpdateException($"Release {version} has no {FileName} that can be checked.");
    }

    /// <summary>Downloads and unpacks beside the settings. The running program isn't touched. Returns the folder.</summary>
    public static async Task<string> Download(Update update, IProgress<double> progress, CancellationToken cancel)
    {
        if (!update.FileUrl.StartsWith("https://api.github.com/", StringComparison.Ordinal)) throw new UpdateException("The download isn't on GitHub, so it was refused.");
        CleanUp();
        Directory.CreateDirectory(WorkFolder);
        string zip = Path.Combine(WorkFolder, FileName), folder = Path.Combine(WorkFolder, "new");
        using (HttpResponseMessage r = await Get(update.FileUrl, "application/octet-stream", cancel))
        await using (Stream from = await r.Content.ReadAsStreamAsync(cancel))
        await using (FileStream to = File.Create(zip))
        {
            long total = r.Content.Headers.ContentLength ?? 0, done = 0;
            byte[] buffer = new byte[1 << 16];
            for (int n; (n = await from.ReadAsync(buffer, cancel)) > 0;)
            {
                await to.WriteAsync(buffer.AsMemory(0, n), cancel);
                done += n;
                if (total > 0) progress.Report((double)done / total);
            }
        }
        await using (FileStream f = File.OpenRead(zip))
            if (!Convert.ToHexString(await SHA256.HashDataAsync(f, cancel)).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)) throw new UpdateException("The download was damaged. Nothing was changed. Please try again.");
        ZipFile.ExtractToDirectory(zip, folder);
        if (Needed.Any(n => !File.Exists(Path.Combine(folder, n)))) throw new UpdateException("The release is incomplete. Nothing was changed.");
        return folder;
    }

    /// <summary>
    /// Stops the Recorder, swaps the files and starts both programs again. The caller must close this window next.
    /// If anything fails, the old version is put back and keeps running.
    /// </summary>
    public static void Install(string folder)
    {
        RecorderState? recorder = RecorderClient.Status()?.State;
        if (!RecorderClient.QuitAndWait(TimeSpan.FromSeconds(10))) throw new UpdateException("The recorder didn't stop, so nothing was changed. Quit it from the tray, then try again.");
        try { Swap(folder, AppContext.BaseDirectory); }
        finally { if (recorder is { } s) RecorderClient.Start(paused: s == RecorderState.Paused); }
        using Process? next = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WorkLapse.Viewer.exe"), $"--after-update {Environment.ProcessId}") { UseShellExecute = false });
    }

    /// <summary>Windows lets a running program's files be renamed, so the old ones step aside as .old.</summary>
    internal static void Swap(string from, string to)
    {
        var moved = new List<string>();
        var added = new List<string>();
        try
        {
            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(to, Path.GetFileName(file));
                if (File.Exists(target)) { File.Move(target, target + Old, true); moved.Add(target); }
                File.Copy(file, target);
                added.Add(target);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (string f in added) File.Delete(f);
            foreach (string f in moved) File.Move(f + Old, f, true);
            throw new UpdateException("The files couldn't be replaced, so the old version is still in place. " + e.Message);
        }
    }

    /// <summary>Removes what an earlier update left behind. Anything still in use goes next time.</summary>
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(WorkFolder)) Directory.Delete(WorkFolder, true);
            foreach (string f in Directory.GetFiles(AppContext.BaseDirectory, "WorkLapse*" + Old)) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static async Task<HttpResponseMessage> Get(string url, string accept, CancellationToken cancel)
    {
        string token = await Task.Run(SignIn, cancel) ?? throw new UpdateException("Sign in to GitHub on this PC to get updates.", signIn: true);
        using var client = new HttpClient(Handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(100) };
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); // dropped by .NET when GitHub redirects to its file server
        request.Headers.UserAgent.ParseAdd("app-updater");
        request.Headers.Accept.ParseAdd(accept);
        HttpResponseMessage r;
        try { r = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel); }
        catch (HttpRequestException) { throw new UpdateException("Couldn't reach GitHub. Check your internet connection."); }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested) { throw new UpdateException("GitHub took too long to answer. Please try again."); }
        if (r.IsSuccessStatusCode) return r;
        HttpStatusCode code = r.StatusCode;
        r.Dispose();
        throw code switch
        {
            HttpStatusCode.Unauthorized => new UpdateException("The GitHub sign-in has expired. Sign in again.", signIn: true),
            HttpStatusCode.NotFound => new UpdateException("No release was found. If there is one, the signed-in GitHub account can't see it."),
            _ => new UpdateException($"GitHub answered with an error ({(int)code}). Please try later."),
        };
    }

    // --- GitHub sign-in, kept by Git Credential Manager ---

    static string? AskGit()
    {
        try
        {
            using Process p = Git("credential fill");
            p.StandardInput.Write($"protocol=https\nhost=github.com\nusername={Repository.Split('/')[0]}\n\n");
            p.StandardInput.Close();
            Task<string> answer = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(20000)) { p.Kill(true); return null; }
            return p.ExitCode != 0 ? null : answer.Result.Split('\n').FirstOrDefault(l => l.StartsWith("password="))?[9..].Trim();
        }
        catch (System.ComponentModel.Win32Exception) { throw new UpdateException("Updates need Git for Windows, which wasn't found."); }
    }

    /// <summary>Opens GitHub's own sign-in page in the browser and waits for it.</summary>
    public static async Task<bool> OpenSignIn(CancellationToken cancel)
    {
        try
        {
            using Process p = Git($"credential-manager github login --browser --force --username {Repository.Split('/')[0]}");
            try { await p.WaitForExitAsync(cancel); }
            catch (OperationCanceledException) { p.Kill(true); return false; }
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { throw new UpdateException("Updates need Git for Windows, which wasn't found."); }
    }

    static Process Git(string arguments)
    {
        var start = new ProcessStartInfo("git", arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = AppContext.BaseDirectory };
        // Never pop up a sign-in window by surprise; OpenSignIn is the only place that asks.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        if (!arguments.Contains("login")) start.Environment["GCM_INTERACTIVE"] = "never";
        return Process.Start(start)!;
    }
}
