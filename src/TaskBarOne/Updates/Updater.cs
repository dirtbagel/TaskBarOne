using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace TaskBarOne.Updates;

public enum UpdateState { Idle, Checking, UpToDate, Downloading, Ready, Installing, Failed }

/// <summary>
/// Finds a newer release on GitHub, downloads its setup and checks it against the fingerprint GitHub holds. It stops
/// there: installing takes the taskbar away for a few seconds, so that waits for a click. Used from one thread (the
/// UI's); the waiting and downloading happen off it.
/// </summary>
internal sealed class Updater : INotifyPropertyChanged
{
    private static readonly Uri Latest = new("https://api.github.com/repos/dirtbagel/TaskBarOne/releases/latest");
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(60);

    private readonly Version _current;
    private readonly string _folder;
    private readonly Func<HttpMessageHandler> _network;
    private Release? _release;

    public Updater(Version current, string folder, Func<HttpMessageHandler>? network = null)
    {
        _current = current;
        _folder = folder;
        _network = network ?? (() => new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All });
    }

    public UpdateState State { get; private set; }

    /// <summary>The newer version being downloaded or ready to install.</summary>
    public Version? NewVersion => _release?.Version;

    /// <summary>0–100, while downloading.</summary>
    public int Progress { get; private set; }

    /// <summary>What went wrong, in everyday words.</summary>
    public string Problem { get; private set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    private string SetupPath => Path.Combine(_folder, Release.SetupName(_release!.Version));

    /// <summary>Looks for a newer version and, if there is one, gets it ready. Returns false if that didn't work out.</summary>
    public async Task<bool> CheckAsync()
    {
        if (State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing) return true;

        Show(UpdateState.Checking);
        try
        {
            // Made for each check and let go after it: once a day doesn't justify keeping connections in memory.
            using var http = new HttpClient(_network()) { Timeout = StallLimit };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("TaskBarOne"); // GitHub turns away requests without a name

            using var answer = await http.GetAsync(Latest);
            if (answer.StatusCode == HttpStatusCode.NotFound) // nothing published
            {
                Show(UpdateState.UpToDate);
                return true;
            }
            answer.EnsureSuccessStatusCode();

            var release = Release.Parse(await answer.Content.ReadAsStringAsync());
            if (release is null) return Fail("The latest version can't be installed automatically. You can get it from GitHub.");
            if (release.Version <= _current)
            {
                _release = null;
                Clear(_ => true);
                Show(UpdateState.UpToDate);
                return true;
            }

            _release = release;
            Clear(file => file != SetupPath);
            if (!await IsIntact(SetupPath, release)) await Download(http, release);
            Show(UpdateState.Ready);
            return true;
        }
        catch (DamagedDownloadException)
        {
            return Fail("The download didn't match the published file, so it was thrown away.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return Fail("Couldn't reach GitHub. Check your connection.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't save the update", ex);
            return Fail("Couldn't save the update. The disk may be full.");
        }
    }

    /// <summary>The setup file, checked once more, since it may have waited on disk for days. Null if it's no longer right.</summary>
    public async Task<string?> TakeSetupAsync()
    {
        if (State != UpdateState.Ready || _release is not { } release) return null;
        Show(UpdateState.Installing);
        try
        {
            if (await IsIntact(SetupPath, release)) return SetupPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't read the downloaded update", ex);
        }
        Fail("The downloaded update is damaged. Check again to download a new copy.");
        return null;
    }

    /// <summary>The setup ended and this copy is still running, so nothing was replaced.</summary>
    public void InstallDidNotFinish()
    {
        if (State == UpdateState.Installing) Fail("The update wasn't installed. You can try again.");
    }

    private async Task Download(HttpClient http, Release release)
    {
        Progress = 0;
        Show(UpdateState.Downloading);
        Directory.CreateDirectory(_folder);
        string part = SetupPath + ".part";

        using (var answer = await http.GetAsync(release.Setup, HttpCompletionOption.ResponseHeadersRead))
        {
            answer.EnsureSuccessStatusCode();
            await using var from = await answer.Content.ReadAsStreamAsync();
            await using var to = File.Create(part);
            var buffer = new byte[81920];
            long done = 0;
            while (true)
            {
                // A slow connection is fine, one that has gone quiet isn't. (HttpClient's own limit ended with the headers.)
                using var stalled = new CancellationTokenSource(StallLimit);
                int read = await Receive(from, buffer, stalled.Token);
                if (read == 0) break;
                done += read;
                if (done > release.Size) throw new DamagedDownloadException();
                await to.WriteAsync(buffer.AsMemory(0, read));

                int progress = (int)(done * 100 / release.Size);
                if (progress == Progress) continue;
                Progress = progress;
                Raise();
            }
        }

        if (!await IsIntact(part, release))
        {
            File.Delete(part);
            throw new DamagedDownloadException();
        }
        File.Move(part, SetupPath, overwrite: true);
    }

    // A connection that drops reports the same kind of error as a full disk, so it's told apart here.
    private static async Task<int> Receive(Stream from, byte[] buffer, CancellationToken stalled)
    {
        try
        {
            return await from.ReadAsync(buffer, stalled);
        }
        catch (IOException ex)
        {
            throw new HttpRequestException("The connection dropped", ex);
        }
    }

    private static async Task<bool> IsIntact(string path, Release release)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != release.Size) return false;
        await using var stream = file.OpenRead();
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream)) == release.Sha256;
    }

    /// <summary>Removes this version's own setup after an update, and older ones. A newer one stays, ready to use.</summary>
    public void ClearInstalled() => Clear(file =>
        Version.TryParse(Path.GetFileNameWithoutExtension(file).Split('-')[^1], out var version) && version <= _current);

    // Setups are 60 MB each, and one that's installed or half downloaded is no use to anyone.
    private void Clear(Func<string, bool> unwanted)
    {
        if (!Directory.Exists(_folder)) return;
        foreach (string file in Directory.EnumerateFiles(_folder, "TaskBarOne-Setup-*").Where(unwanted))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still in use, perhaps by the setup that just ran. The next check gets it.
            }
        }
    }

    private bool Fail(string problem)
    {
        Problem = problem;
        Show(UpdateState.Failed);
        return false;
    }

    private void Show(UpdateState state)
    {
        State = state;
        Raise();
    }

    private void Raise() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    private sealed class DamagedDownloadException : Exception;
}
