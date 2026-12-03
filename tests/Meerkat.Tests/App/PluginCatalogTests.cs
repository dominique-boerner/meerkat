using System.Diagnostics;
using System.IO;
using System.Reflection;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using Meerkat.Tests.Git;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Tests.App;

public sealed class PluginCatalogTests : IDisposable
{
    private const string SampleName = "Meerkat.Plugins.Sample";

    // The build puts the sample plugin there, the way a user would install it.
    private static readonly string InstalledPlugins = Path.Combine(AppContext.BaseDirectory, "plugins");

    // A plugin without a widget, which extends what is there.
    private static readonly string InstalledExtensions = Path.Combine(AppContext.BaseDirectory, "extensions");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "meerkat-plugins-" + Guid.NewGuid().ToString("N"));

    /// <summary>A catalog of plugins the user has approved with the files they have now.</summary>
    private PluginCatalog Approved(params string[] roots)
    {
        var approvals = Approvals();
        var found = new PluginCatalog(roots, approvals: approvals);
        foreach (var plugin in found.Plugins)
        {
            found.Approve(plugin);
        }

        return new PluginCatalog(roots, approvals: approvals);
    }

    // Beside the folder that stands for the plugins folder, which must hold plugins only.
    private string ApprovalsDirectory => _root + "-approvals";

    // Read anew each time, as after a restart.
    private PluginApprovals Approvals() => new(Path.Combine(ApprovalsDirectory, "approvals.json"));

    /// <summary>Copies the sample plugin into a folder of this test, where it may be changed.</summary>
    private string InstallSample()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "installed", SampleName)).FullName;
        File.Copy(Path.Combine(InstalledPlugins, SampleName, SampleName + ".dll"), Path.Combine(directory, SampleName + ".dll"));
        return directory;
    }

    [Fact]
    public void APluginThatWasNotApproved_IsNotLoaded()
    {
        var root = Path.GetDirectoryName(InstallSample())!;

        var catalog = new PluginCatalog([root], approvals: Approvals());

        var plugin = Assert.Single(catalog.Plugins);
        Assert.Equal(PluginApproval.Waiting, plugin.Approval);
        Assert.Empty(plugin.Problems);
        Assert.NotNull(plugin.Version);
        Assert.Equal([SampleName + ".dll"], plugin.Files.Keys);
        Assert.Empty(catalog.CreateWidgets(Services(), []));
    }

    [Fact]
    public void WithNowhereToKeepApprovals_NothingIsLoaded()
    {
        var catalog = new PluginCatalog([InstalledPlugins]);

        Assert.Equal(PluginApproval.Waiting, Assert.Single(catalog.Plugins).Approval);
        Assert.False(catalog.CanApprove);
        Assert.Empty(catalog.CreateWidgets(Services(), []));
    }

    [Theory]
    [InlineData("added")]
    [InlineData("changed")]
    [InlineData("removed")]
    public void AnyChangeToTheFiles_AsksForApprovalAgain(string change)
    {
        var directory = InstallSample();
        var extra = Path.Combine(directory, "sub", "settings.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(extra)!);
        File.WriteAllText(extra, "as approved");
        var root = Path.GetDirectoryName(directory)!;
        var first = new PluginCatalog([root], approvals: Approvals());
        first.Approve(Assert.Single(first.Plugins));

        switch (change)
        {
            case "added":
                File.WriteAllText(Path.Combine(directory, "Other.dll"), "new");
                break;
            case "changed":
                File.WriteAllText(extra, "not as approved");
                break;
            default:
                File.Delete(extra);
                break;
        }

        var catalog = new PluginCatalog([root], approvals: Approvals());

        Assert.Equal(PluginApproval.Changed, Assert.Single(catalog.Plugins).Approval);
        Assert.Empty(catalog.CreateWidgets(Services(), []));
    }

    [Fact]
    public void ALibraryThatChangedSinceTheStart_IsNotLoadedLater()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "Late")).FullName;
        var library = Path.Combine(directory, "Late.Library.dll");
        File.WriteAllText(library, "as approved");
        var context = new PluginLoadContext(directory, PluginFiles.Hash(directory));

        File.WriteAllText(library, "replaced");

        var refused = Assert.Throws<FileLoadException>(() => context.LoadApproved(library));
        Assert.Contains("not what was approved", refused.Message);
    }

    [Fact]
    public void TheSettings_ApproveAPluginAndRevokeItAgain()
    {
        var root = Path.GetDirectoryName(InstallSample())!;
        var approvals = Approvals();
        var catalog = new PluginCatalog([root], approvals: approvals);
        var row = new PluginViewModel(Assert.Single(catalog.Plugins), catalog);
        Assert.True(row.CanApprove);
        Assert.True(row.HasProblem);
        Assert.False(row.NeedsRestart);
        Assert.Contains("SHA-256", row.Files);

        row.ApproveCommand.Execute(null);

        Assert.False(row.CanApprove);
        Assert.True(row.CanRevoke);
        Assert.True(row.NeedsRestart);
        Assert.StartsWith("Approved.", row.Detail);
        Assert.NotNull(Approvals().Find(Path.Combine(root, SampleName)));

        row.RevokeCommand.Execute(null);

        Assert.True(row.CanApprove);
        Assert.False(row.NeedsRestart);
        Assert.Null(Approvals().Find(Path.Combine(root, SampleName)));
    }

    [Theory]
    [InlineData("git/gitlab/gitlab.com")]
    [InlineData("GIT/cloudflare-access/example.org")]
    [InlineData("machine/0123")]
    [InlineData("server/0123")]
    [InlineData("docker/0123")]
    public void APlugin_DoesNotGetAtTheSecretsOfMeerkat(string key)
    {
        var secrets = new InMemorySecretStore();
        secrets.Write(key, "s3cret");
        var services = new PluginServices(new ServiceCollection().AddSingleton<IWidgetSecretStore>(secrets).BuildServiceProvider());
        var narrowed = (IWidgetSecretStore)services.GetService(typeof(IWidgetSecretStore))!;

        Assert.Null(narrowed.Read(key));
        Assert.Throws<UnauthorizedAccessException>(() => narrowed.Write(key, "other"));
        Assert.Throws<UnauthorizedAccessException>(() => narrowed.Delete(key));
        Assert.Equal("s3cret", secrets.Read(key));

        // Asking for the services as a whole leads to the same narrowed store.
        var again = (IServiceProvider)services.GetService(typeof(IServiceProvider))!;
        Assert.Null(again.GetRequiredService<IWidgetSecretStore>().Read(key));

        narrowed.Write("acme-deploys/token", "mine");
        Assert.Equal("mine", narrowed.Read("acme-deploys/token"));
        narrowed.Delete("acme-deploys/token");
        Assert.Null(secrets.Read("acme-deploys/token"));
    }

    public void Dispose()
    {
        if (Directory.Exists(ApprovalsDirectory))
        {
            Directory.Delete(ApprovalsDirectory, recursive: true);
        }

        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An assembly that was loaded stays open until the test run ends; the temp folder is left to Windows.
        }
    }

    [Fact]
    public void Plugin_AddsItsWidget()
    {
        var catalog = Approved(InstalledPlugins);

        var widgets = catalog.CreateWidgets(Services(), []);

        var plugin = Assert.Single(catalog.Plugins);
        Assert.Equal(SampleName, plugin.Name);
        // What the assembly states about itself, whatever version this build was given.
        var stated = FileVersionInfo.GetVersionInfo(Path.Combine(plugin.Directory, SampleName + ".dll")).ProductVersion;
        Assert.Equal(stated?.Split('+')[0], plugin.Version);
        Assert.NotNull(plugin.Version);
        Assert.Empty(plugin.Problems);
        Assert.Equal(["Disk"], plugin.Widgets);
        Assert.Equal("sample-disk", Assert.Single(widgets).Id);
    }

    [Fact]
    public void Widget_IsTheTypeMeerkatKnows()
    {
        var catalog = Approved(InstalledPlugins);

        var widget = Assert.Single(catalog.CreateWidgets(Services(), []));

        // Loaded apart from Meerkat, the plugin still has to share the contracts with it.
        Assert.NotSame(typeof(IOverlayWidget).Assembly, widget.GetType().Assembly);
        Assert.IsAssignableFrom<IOverlayWidget>(widget);
    }

    [Fact]
    public void Widget_CannotTakeTheIdOfAnother()
    {
        var catalog = Approved(InstalledPlugins);

        var widgets = catalog.CreateWidgets(Services(), ["sample-disk"]);

        Assert.Empty(widgets);
        var plugin = Assert.Single(catalog.Plugins);
        Assert.Empty(plugin.Widgets);
        Assert.Contains("'sample-disk'", Assert.Single(plugin.Problems));
    }

    [Fact]
    public void Widget_ThatCannotBeCreated_IsReportedInsteadOfThrown()
    {
        var catalog = Approved(InstalledPlugins);

        // Without the service the widget asks for in its constructor.
        var widgets = catalog.CreateWidgets(new ServiceCollection().BuildServiceProvider(), []);

        Assert.Empty(widgets);
        Assert.StartsWith("DiskWidget could not be created", Assert.Single(Assert.Single(catalog.Plugins).Problems));
    }

    [Fact]
    public void FolderWithoutAssemblyOfItsName_IsReported()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Acme.Deploys"));

        var plugin = Assert.Single(new PluginCatalog([_root]).Plugins);

        Assert.Contains("Acme.Deploys.dll", Assert.Single(plugin.Problems));
    }

    [Fact]
    public void FileThatIsNoAssembly_IsReported()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "Broken")).FullName;
        File.WriteAllText(Path.Combine(directory, "Broken.dll"), "not an assembly");

        var plugin = Assert.Single(Approved(_root).Plugins);

        Assert.Equal("Broken.dll is not a .NET assembly.", Assert.Single(plugin.Problems));
    }

    [Fact]
    public void AssemblyWithoutWidget_IsReported()
    {
        // An assembly that is built against the contracts but implements none of them publicly.
        var directory = Directory.CreateDirectory(Path.Combine(_root, "Meerkat.Ssh")).FullName;
        File.Copy(typeof(Meerkat.Ssh.ISshClient).Assembly.Location, Path.Combine(directory, "Meerkat.Ssh.dll"));

        var plugin = Assert.Single(Approved(_root).Plugins);

        Assert.Contains(nameof(IOverlayWidget), Assert.Single(plugin.Problems));
        Assert.Contains(nameof(IMeerkatPlugin), Assert.Single(plugin.Problems));
    }

    [Fact]
    public void PluginWithoutWidget_ThatWasNotApproved_ExtendsNothing()
    {
        var catalog = new PluginCatalog([InstalledExtensions], approvals: Approvals());
        using var services = Services();

        catalog.LoadExtensions(services);

        Assert.Equal(PluginApproval.Waiting, Assert.Single(catalog.Plugins).Approval);
        Assert.Empty(services.GetRequiredService<MeerkatApps>().Describe("Meerkat.Plugins.LogHints"));
    }

    [Fact]
    public void PluginWithoutWidget_ExtendsMeerkat()
    {
        var catalog = Approved(InstalledExtensions);
        using var services = Services();

        var widgets = catalog.CreateWidgets(services, []);
        catalog.LoadExtensions(services);

        var plugin = Assert.Single(catalog.Plugins);
        Assert.Empty(plugin.Problems);
        Assert.Empty(widgets);
        Assert.Empty(plugin.Widgets);

        // What it added is known by the name of the plugin, which the settings show.
        Assert.Equal(["\"Why?\" on reports"], services.GetRequiredService<MeerkatApps>().Describe("Meerkat.Plugins.LogHints"));
    }

    [Fact]
    public void LoadExtensions_LeavesAPluginThatOnlyAddsAWidgetAlone()
    {
        var catalog = Approved(InstalledPlugins);
        using var services = Services();

        catalog.CreateWidgets(services, []);
        catalog.LoadExtensions(services);

        Assert.Empty(Assert.Single(catalog.Plugins).Problems);
        Assert.Empty(services.GetRequiredService<MeerkatApps>().Describe(SampleName));
    }

    [Fact]
    public void SameNameInTwoFolders_UsesTheFirst()
    {
        var second = Directory.CreateDirectory(Path.Combine(_root, SampleName)).FullName;
        File.Copy(Path.Combine(InstalledPlugins, SampleName, SampleName + ".dll"), Path.Combine(second, SampleName + ".dll"));

        var catalog = Approved(InstalledPlugins, _root);

        Assert.Equal(2, catalog.Plugins.Count);
        Assert.Empty(catalog.Plugins[0].Problems);
        Assert.Contains("same name", Assert.Single(catalog.Plugins[1].Problems));
        Assert.Single(catalog.CreateWidgets(Services(), []));
    }

    [Fact]
    public void MissingFolder_MeansNoPlugins() =>
        Assert.Empty(new PluginCatalog([Path.Combine(_root, "nowhere")]).Plugins);

    [Theory]
    [InlineData("1.0", "1.0", null)]
    [InlineData("1.0", "1.3", null)]
    [InlineData("1.4", "1.3", "Update Meerkat")]
    [InlineData("1.0", "2.0", "has to be rebuilt")]
    [InlineData("2.0", "1.3", "has to be rebuilt")]
    public void Contract_FitsWithinAMajorVersionUpToWhatMeerkatBrings(string built, string offered, string? expected)
    {
        var mismatch = PluginContract.FindMismatch(
            [new AssemblyName(PluginContract.WidgetAssemblyName) { Version = Version.Parse(built) }],
            new Dictionary<string, Version> { [PluginContract.WidgetAssemblyName] = Version.Parse(offered) });

        if (expected is null)
        {
            Assert.Null(mismatch);
        }
        else
        {
            Assert.Contains(expected, mismatch);
        }
    }

    [Fact]
    public void Contract_NeedsTheWidgetAssembly()
    {
        var mismatch = PluginContract.FindMismatch([new AssemblyName("System.Runtime")]);

        Assert.Contains("is no plugin for Meerkat", mismatch);
    }

    [Fact]
    public void Contract_HasAVersionOfItsOwn()
    {
        // The version of the application changes with every release; that of the contract must not follow it.
        Assert.All(PluginContract.Offered.Values, version => Assert.Equal(1, version.Major));
        Assert.NotEqual(typeof(PluginCatalog).Assembly.GetName().Version, PluginContract.Offered[PluginContract.WidgetAssemblyName]);
    }

    private static ServiceProvider Services() =>
        new ServiceCollection()
            .AddSingleton<IOverlayState, VisibleOverlay>()
            .AddSingleton(new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"), "error.log")))
            .AddSingleton<WidgetReports>()
            .AddSingleton<MeerkatApps>()
            .BuildServiceProvider();

    private sealed class VisibleOverlay : IOverlayState
    {
        public bool IsVisible => true;

        public bool IsPanelOpen => false;

        public string PanelHotkeyText => "Ctrl+Alt+M";

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }
}
