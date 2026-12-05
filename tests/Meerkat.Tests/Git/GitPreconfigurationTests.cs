using System.Net;
using System.Net.Http;
using System.Runtime.Versioning;
using System.Text;
using Meerkat.App.Settings;
using Meerkat.Platform.Linux;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Tests.Git;

/// <summary>
/// A connection set up without the UI, by writing settings.json and storing the secrets with "secret-tool".
/// Such a connection depends on these names, so they are spelled out here.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class GitPreconfigurationTests : IDisposable
{
    private const string SettingsJson = """
        {
          "WidgetSettings": {
            "git": {
              "Provider": "GitLab",
              "ServerUrl": "https://git.example.com",
              "Projects": [ { "Id": "42", "Name": "group/project" } ],
              "OnlyMyBranches": false,
              "IntervalSeconds": 60,
              "CloudflareAccessClientId": "0123.access"
            }
          }
        }
        """;

    private readonly TemporaryDirectory _directory = new();

    [OnLinuxFact]
    public async Task SettingsFileAndKeyringEntries_MakeTheConnection()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, SettingsJson);
        var keyring = new Keyring
        {
            // As "echo ... | secret-tool store" would leave them: with a line break.
            ["application meerkat key Meerkat:git/gitlab/git.example.com"] = "glpat-token\n",
            ["application meerkat key Meerkat:git/cloudflare-access/git.example.com:443"] = "cf-secret\n",
        };
        using var settingsFile = new SettingsService(path);
        var source = new GitSettingsSource(settingsFile, new SecretServiceSecretStore(runner: keyring));

        var settings = source.Current;

        Assert.Equal(GitProviderKind.GitLab, settings.Provider);
        Assert.Equal([new GitProject("42", "group/project")], settings.Projects);
        Assert.False(settings.OnlyMyBranches);

        var sent = new Capture();
        using var provider = new GitProviderFactory(() => sent)
            .Create(settings, source.ReadToken(settings), source.ReadCloudflareAccess(settings))!;
        await provider.GetUserNameAsync(CancellationToken.None);

        Assert.Equal("https://git.example.com/api/v4/user", sent.Url);
        Assert.Equal("glpat-token", sent.Headers!["PRIVATE-TOKEN"]);
        Assert.Equal("0123.access", sent.Headers["CF-Access-Client-Id"]);
        Assert.Equal("cf-secret", sent.Headers["CF-Access-Client-Secret"]);
    }

    public void Dispose() => _directory.Dispose();

    /// <summary>Knows what "secret-tool lookup" finds for the given attributes.</summary>
    private sealed class Keyring : Dictionary<string, string>, ICommandRunner
    {
        public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? input, TimeSpan timeout) =>
            fileName == "secret-tool" && arguments[0] == "lookup" && TryGetValue(string.Join(' ', arguments.Skip(1)), out var secret)
                ? new CommandResult(0, secret, string.Empty)
                : new CommandResult(1, string.Empty, string.Empty);
    }

    private sealed class Capture : HttpMessageHandler
    {
        public string? Url { get; private set; }

        public Dictionary<string, string>? Headers { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.AbsoluteUri;
            Headers = request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"username":"dev"}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
