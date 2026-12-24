using System.Net;
using System.Security.Cryptography;
using TaskBarOne.Updates;

namespace TaskBarOne.Tests;

public class UpdaterTests : TempFolder
{
    private static readonly byte[] Setup = RandomNumberGenerator.GetBytes(300_000);
    private readonly Network _network = new();

    private Updater UpdaterFor(string current) => new(Version.Parse(current), PathOf("updates"), () => _network);

    private static string Release(string version, string? digest = null, string host = "github.com", string? name = null) => $$"""
        { "tag_name": "v{{version}}", "assets": [
          { "name": "notes.txt", "size": 1, "browser_download_url": "https://github.com/notes.txt" },
          { "name": "{{name ?? $"TaskBarOne-Setup-{version}.exe"}}", "size": {{Setup.Length}},
            "digest": "{{digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(Setup))}}",
            "browser_download_url": "https://{{host}}/dirtbagel/TaskBarOne/releases/download/v{{version}}/setup.exe" } ] }
        """;

    [Fact]
    public async Task A_newer_version_is_downloaded_and_waits()
    {
        _network.Latest = Release("0.10.0");
        var updater = UpdaterFor("0.9.0");

        Assert.True(await updater.CheckAsync());

        Assert.Equal(UpdateState.Ready, updater.State);
        Assert.Equal(new Version(0, 10, 0), updater.NewVersion);
        string? setup = await updater.TakeSetupAsync();
        Assert.Equal(PathOf(Path.Combine("updates", "TaskBarOne-Setup-0.10.0.exe")), setup);
        Assert.Equal(Setup, File.ReadAllBytes(setup!));
    }

    [Theory]
    [InlineData("0.2.0")]
    [InlineData("0.3.0")]
    public async Task The_same_or_an_older_version_is_not_offered(string current)
    {
        _network.Latest = Release("0.2.0");
        var updater = UpdaterFor(current);

        Assert.True(await updater.CheckAsync());

        Assert.Equal(UpdateState.UpToDate, updater.State);
        Assert.Equal(0, _network.Downloads);
    }

    [Fact]
    public async Task A_download_that_does_not_match_is_thrown_away()
    {
        _network.Latest = Release("0.3.0", digest: "sha256:" + new string('0', 64));
        var updater = UpdaterFor("0.2.0");

        Assert.False(await updater.CheckAsync());

        Assert.Equal(UpdateState.Failed, updater.State);
        Assert.Null(await updater.TakeSetupAsync());
        Assert.Empty(Directory.GetFiles(PathOf("updates")));
    }

    [Fact]
    public async Task A_setup_changed_after_the_download_is_not_run()
    {
        _network.Latest = Release("0.3.0");
        var updater = UpdaterFor("0.2.0");
        await updater.CheckAsync();
        string file = Directory.GetFiles(PathOf("updates")).Single();
        byte[] bytes = File.ReadAllBytes(file);
        bytes[^1] ^= 1;
        File.WriteAllBytes(file, bytes);

        Assert.Null(await updater.TakeSetupAsync());
        Assert.Equal(UpdateState.Failed, updater.State);
    }

    [Fact]
    public async Task A_finished_download_is_not_fetched_again()
    {
        _network.Latest = Release("0.3.0");
        await UpdaterFor("0.2.0").CheckAsync();
        var afterRestart = UpdaterFor("0.2.0");
        afterRestart.ClearInstalled();

        await afterRestart.CheckAsync();

        Assert.Equal(UpdateState.Ready, afterRestart.State);
        Assert.Equal(1, _network.Downloads);
    }

    [Fact]
    public async Task The_setup_is_removed_once_installed()
    {
        _network.Latest = Release("0.3.0");
        await UpdaterFor("0.2.0").CheckAsync();

        UpdaterFor("0.3.0").ClearInstalled();

        Assert.Empty(Directory.GetFiles(PathOf("updates")));
    }

    [Fact]
    public async Task No_connection_is_a_plain_message_and_can_be_retried()
    {
        var updater = UpdaterFor("0.2.0");
        Assert.False(await updater.CheckAsync());
        Assert.Equal("Couldn't reach GitHub. Check your connection.", updater.Problem);

        _network.Latest = Release("0.3.0");
        Assert.True(await updater.CheckAsync());
        Assert.Equal(UpdateState.Ready, updater.State);
    }

    [Fact]
    public async Task A_connection_that_drops_half_way_is_not_blamed_on_the_disk()
    {
        _network.Latest = Release("0.3.0");
        _network.Drops = true;
        var updater = UpdaterFor("0.2.0");

        Assert.False(await updater.CheckAsync());
        Assert.Equal("Couldn't reach GitHub. Check your connection.", updater.Problem);

        _network.Drops = false;
        Assert.True(await updater.CheckAsync());
        Assert.Equal(UpdateState.Ready, updater.State);
    }

    [Fact]
    public void Only_a_complete_release_of_this_project_counts()
    {
        Assert.NotNull(Updates.Release.Parse(Release("0.3.0")));
        Assert.Null(Updates.Release.Parse(Release("0.3.0", digest: "")));
        Assert.Null(Updates.Release.Parse(Release("0.3.0", digest: "md5:abc")));
        Assert.Null(Updates.Release.Parse(Release("0.3.0", host: "example.com")));
        Assert.Null(Updates.Release.Parse(Release("0.3.0", name: "TaskBarOne-Setup-0.2.0.exe")));
        Assert.Null(Updates.Release.Parse(Release("0.3")));
        Assert.Null(Updates.Release.Parse(Release("0.3.0-beta")));
        Assert.Null(Updates.Release.Parse("<html>"));
        Assert.Null(Updates.Release.Parse("[]"));
        Assert.Null(Updates.Release.Parse("""{ "tag_name": 3 }"""));
    }

    /// <summary>Stands in for GitHub.</summary>
    private sealed class Network : HttpMessageHandler
    {
        public string? Latest;
        public int Downloads;
        public bool Drops;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (Latest is null) throw new HttpRequestException("offline");
            if (request.RequestUri!.Host == "api.github.com")
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent(Latest) });
            Downloads++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = Drops ? new StreamContent(new DroppingStream()) : new ByteArrayContent(Setup) });
        }

        // The updater lets its connection go after each check; this one is shared by the whole test.
        protected override void Dispose(bool disposing) { }
    }

    private sealed class DroppingStream() : MemoryStream(Setup)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default) =>
            Position > 0 ? throw new IOException("connection reset") : base.ReadAsync(buffer, cancel);
    }
}
