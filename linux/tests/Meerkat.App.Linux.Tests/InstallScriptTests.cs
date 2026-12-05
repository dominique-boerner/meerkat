using System.Diagnostics;
using Meerkat.Platform;
using Meerkat.Platform.Startup;

namespace Meerkat.App.Linux.Tests;

/// <summary>linux/install.sh, run for a home folder of its own with a build that only looks like one.</summary>
public sealed class InstallScriptTests : IDisposable
{
    private const string EntryName = LinuxApplication.Id + ".desktop";

    private readonly TemporaryFolder _folder = new();

    public InstallScriptTests()
    {
        // The characters a shell and a desktop entry each have their own way with.
        Home = _folder.Combine("home of `a` 100% $user");
        Build = _folder.Combine("build");
        Directory.CreateDirectory(Home);
        Directory.CreateDirectory(Build);
        File.WriteAllText(Path.Combine(Build, "Meerkat"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(Build, "Meerkat.dll"), "first");
        File.WriteAllText(Path.Combine(Build, "meerkat.svg"), "<svg/>");
    }

    private string Home { get; }

    private string Build { get; }

    private string Target => Path.Combine(Home, ".local", "opt", "meerkat");

    private string Link => Path.Combine(Home, ".local", "bin", "meerkat");

    private string Entry => Path.Combine(Home, ".local", "share", "applications", EntryName);

    private string AutostartDirectory => Path.Combine(Home, ".config", "autostart");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void TheScript_InstallsForTheUserAndAgainOverItself()
    {
        Assert.Equal(0, Run(Build));
        File.WriteAllText(Path.Combine(Build, "Meerkat.dll"), "second");
        Assert.Equal(0, Run(Build));

        Assert.Equal("second", File.ReadAllText(Path.Combine(Target, "Meerkat.dll")));
        Assert.Equal(Path.Combine(Target, "Meerkat"), new FileInfo(Link).LinkTarget);
        Assert.Equal(["meerkat"], Directory.GetDirectories(Path.GetDirectoryName(Target)!).Select(Path.GetFileName));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(Path.Combine(Target, "Meerkat")).HasFlag(UnixFileMode.UserExecute));
        }

        // Meerkat writes the entry itself when it starts; both must agree, or it is rewritten every time.
        Assert.Equal(
            DesktopEntry.ForApplication(Path.Combine(Target, "Meerkat"), Path.Combine(Target, "meerkat.svg")),
            File.ReadAllText(Entry));
    }

    [Fact]
    public void Uninstalling_RemovesWhatBelongsToItAndKeepsTheSettings()
    {
        Assert.Equal(0, Run(Build));
        new XdgAutostart(Path.Combine(Target, "Meerkat"), AutostartDirectory).SetEnabled(true);
        var settings = Path.Combine(Home, ".config", "Meerkat", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllText(settings, "{}");

        Assert.Equal(0, Run("--uninstall"));
        Assert.Equal(0, Run("--uninstall"));

        Assert.False(Directory.Exists(Target));
        Assert.False(File.Exists(Link));
        Assert.False(File.Exists(Entry));
        Assert.False(File.Exists(Path.Combine(AutostartDirectory, EntryName)));
        Assert.True(File.Exists(settings));
    }

    [Fact]
    public void WhatSomebodyElseMade_Stays()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
        File.WriteAllText(Entry, "[Desktop Entry]\nName=Mine\n");
        var autostart = new XdgAutostart("/somewhere/else/Meerkat", AutostartDirectory);
        autostart.SetEnabled(true);

        Assert.Equal(0, Run(Build));
        Assert.Equal(0, Run("--uninstall"));

        Assert.Equal("[Desktop Entry]\nName=Mine\n", File.ReadAllText(Entry));
        Assert.True(autostart.IsEnabled);
    }

    [Fact]
    public void AForeignProgramOfTheSameName_IsNotReplaced()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Link)!);
        File.WriteAllText(Link, "something else");

        Assert.NotEqual(0, Run(Build));

        Assert.Equal("something else", File.ReadAllText(Link));
        Assert.False(Directory.Exists(Target));
    }

    [Fact]
    public void ThePluginsOfTheBuild_GoIntoThePluginsFolderOfTheUser()
    {
        var built = Path.Combine(Build, "user-plugins", "Acme.Plugin");
        Directory.CreateDirectory(built);
        File.WriteAllText(Path.Combine(built, "Acme.Plugin.dll"), "first");
        File.WriteAllText(Path.Combine(built, "Library.dll"), "needed by it");
        Directory.CreateDirectory(Path.Combine(Build, "user-plugins", "not a plugin"));
        var plugins = Path.Combine(Home, ".local", "share", "Meerkat", "plugins");
        var installed = Path.Combine(plugins, "Acme.Plugin");
        Directory.CreateDirectory(Path.Combine(plugins, "Somebody.Else"));
        Assert.Equal(0, Run(Build));
        Assert.Equal("first", File.ReadAllText(Path.Combine(installed, "Acme.Plugin.dll")));

        // The next build of the plugin replaces the folder: a file it no longer brings does not linger.
        File.WriteAllText(Path.Combine(built, "Acme.Plugin.dll"), "second");
        File.Delete(Path.Combine(built, "Library.dll"));
        Assert.Equal(0, Run(Build));

        Assert.Equal(["Acme.Plugin.dll"], Directory.GetFiles(installed).Select(Path.GetFileName));
        Assert.Equal("second", File.ReadAllText(Path.Combine(installed, "Acme.Plugin.dll")));
        Assert.Equal(
            ["Acme.Plugin", "Somebody.Else"],
            Directory.GetDirectories(plugins).Select(Path.GetFileName).Order());
        Assert.Equal(["plugins"], Directory.GetDirectories(Path.GetDirectoryName(plugins)!).Select(Path.GetFileName));

        Assert.Equal(0, Run("--uninstall"));
        Assert.True(File.Exists(Path.Combine(installed, "Acme.Plugin.dll")));
    }

    [Fact]
    public void AFolderWithoutABuild_IsRefused() => Assert.NotEqual(0, Run(Home));

    private int Run(string argument)
    {
        var start = new ProcessStartInfo("sh") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "install.sh"));
        start.ArgumentList.Add(argument);
        start.Environment["HOME"] = Home;
        start.Environment["XDG_RUNTIME_DIR"] = _folder.Path;
        start.Environment.Remove("XDG_DATA_HOME");
        start.Environment.Remove("XDG_CONFIG_HOME");
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }
}
