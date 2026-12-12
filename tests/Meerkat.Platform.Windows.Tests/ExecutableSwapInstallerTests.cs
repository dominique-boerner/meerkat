using System.Security.Cryptography;

namespace Meerkat.Platform.Windows.Tests;

public sealed class ExecutableSwapInstallerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));

    public ExecutableSwapInstallerTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Installer_ReplacesTheExecutableAndCleansUpOnTheNextStart()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        var staged = Path.Combine(_directory, "staged.exe");
        File.WriteAllText(installed, "old");
        File.WriteAllText(staged, "new");
        var installer = new ExecutableSwapInstaller(installed, isSingleFile: true);

        installer.Install(staged);

        Assert.Equal("new", File.ReadAllText(installed));
        Assert.Equal("old", File.ReadAllText(installed + ".old"));

        installer.RemoveLeftovers();
        Assert.False(File.Exists(installed + ".old"));
    }

    [Fact]
    public void Installer_RestoresTheExecutableWhenTheNewOneCannotBeCopied()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        File.WriteAllText(installed, "old");
        var installer = new ExecutableSwapInstaller(installed, isSingleFile: true);

        Assert.Throws<FileNotFoundException>(() => installer.Install(Path.Combine(_directory, "missing.exe")));

        Assert.Equal("old", File.ReadAllText(installed));
        Assert.False(File.Exists(installed + ".old"));
    }

    [Fact]
    public void Installer_AsksForAdministratorRightsWhereTheProgramFolderIsProtected()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        var staged = Path.Combine(_directory, "staged.exe");
        File.WriteAllText(installed, "old");
        File.WriteAllText(staged, "new");
        var elevatedCalls = new List<(string FileName, IReadOnlyList<string> Arguments)>();
        var installer = new ExecutableSwapInstaller(
            installed,
            isSingleFile: true,
            runElevated: (fileName, arguments) =>
            {
                // What Windows would start with administrator rights: the installed program, told to swap itself.
                elevatedCalls.Add((fileName, arguments));
                return ExecutableSwapInstaller.TryRunElevatedInstall(arguments, fileName, incoming => File.WriteAllText(incoming, "checked")) ?? -1;
            },
            canWrite: _ => false);
        Assert.True(installer.NeedsAdministrator);

        installer.Install(staged);

        // It is told neither what to install nor what that has to look like: it installs what it checked itself.
        var call = Assert.Single(elevatedCalls);
        Assert.Equal(installed, call.FileName);
        Assert.Equal([ExecutableSwapInstaller.InstallArgument], call.Arguments);
        Assert.Equal("checked", File.ReadAllText(installed));
        Assert.Equal("old", File.ReadAllText(installed + ".old"));
        Assert.False(File.Exists(installed + ".new"));
    }

    [Fact]
    public void ElevatedInstall_TakesNothingFromItsCommandLine()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        var other = Path.Combine(_directory, "other.exe");
        File.WriteAllText(installed, "old");
        File.WriteAllText(other, "something else");
        var asked = 0;

        // As versions up to 2.6.0 were started: with a file to install and the hash it has.
        Assert.Equal(1, ExecutableSwapInstaller.TryRunElevatedInstall([ExecutableSwapInstaller.InstallArgument, other, Hash(other)], installed, _ => asked++));
        Assert.Equal(1, ExecutableSwapInstaller.TryRunElevatedInstall([ExecutableSwapInstaller.InstallArgument, other], installed, _ => asked++));

        Assert.Equal(0, asked);
        Assert.Equal("old", File.ReadAllText(installed));
        Assert.False(File.Exists(installed + ".new"));
        Assert.False(File.Exists(installed + ".old"));

        // Started for anything else, the program is none of the installer's business.
        Assert.Null(ExecutableSwapInstaller.TryRunElevatedInstall([], installed, _ => asked++));
        Assert.Null(ExecutableSwapInstaller.TryRunElevatedInstall(["--something-else"], installed, _ => asked++));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void ElevatedInstall_LeavesTheProgramWhereTheDownloadIsRefused()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        File.WriteAllText(installed, "old");

        var exitCode = ExecutableSwapInstaller.TryRunElevatedInstall(
            [ExecutableSwapInstaller.InstallArgument],
            installed,
            incoming =>
            {
                // Refused only after a part of it was written.
                File.WriteAllText(incoming, "not what was published");
                throw new InvalidDataException("The signature of the release does not match.");
            });

        Assert.Equal(1, exitCode);
        Assert.Equal("old", File.ReadAllText(installed));
        Assert.False(File.Exists(installed + ".new"));
        Assert.False(File.Exists(installed + ".old"));
    }

    [Fact]
    public void Installer_ReportsDeclinedOrFailedElevationWithoutTouchingTheProgram()
    {
        var installed = Path.Combine(_directory, "Meerkat.exe");
        var staged = Path.Combine(_directory, "staged.exe");
        File.WriteAllText(installed, "old");
        File.WriteAllText(staged, "new");
        var declined = new ExecutableSwapInstaller(installed, isSingleFile: true, (_, _) => throw new System.ComponentModel.Win32Exception(1223), _ => false);
        var failed = new ExecutableSwapInstaller(installed, isSingleFile: true, (_, _) => 1, _ => false);

        Assert.Contains("were not granted", Assert.Throws<InvalidOperationException>(() => declined.Install(staged)).Message);
        Assert.Throws<InvalidOperationException>(() => failed.Install(staged));
        Assert.Equal("old", File.ReadAllText(installed));
        Assert.False(new ExecutableSwapInstaller(installed, isSingleFile: true).NeedsAdministrator);
    }

    [Fact]
    public void Installer_RefusesBuildsThatAreNotSingleFile()
    {
        var installer = new ExecutableSwapInstaller(Path.Combine(_directory, "Meerkat.exe"), isSingleFile: false);

        Assert.False(installer.IsSupported);
        Assert.Throws<InvalidOperationException>(() => installer.Install("anything"));
    }

    // The folder is not asked: a Meerkat.dll that was left beside a published Meerkat.exe changes nothing.
    [Fact]
    public void ASingleFileBuild_IsOne_WhateverLiesBesideIt()
    {
        File.WriteAllText(Path.Combine(_directory, "Meerkat.dll"), "left behind by a build from the source");

        Assert.True(ExecutableSwapInstaller.IsSingleFile(string.Empty));
        Assert.True(ExecutableSwapInstaller.IsSingleFile(null));
        Assert.True(new ExecutableSwapInstaller(Path.Combine(_directory, "Meerkat.exe"), ExecutableSwapInstaller.IsSingleFile(string.Empty)).IsSupported);
    }

    [Fact]
    public void ABuildWhoseAssemblyLiesOnDisk_IsNoSingleFile()
    {
        Assert.False(ExecutableSwapInstaller.IsSingleFile(Path.Combine(_directory, "Meerkat.dll")));

        // The tests themselves run from assemblies on disk.
        Assert.False(ExecutableSwapInstaller.ForCurrentProcess().IsSupported);
    }

    private static string Hash(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
