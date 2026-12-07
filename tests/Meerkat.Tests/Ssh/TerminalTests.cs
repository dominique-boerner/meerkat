using System.ComponentModel;
using System.Diagnostics;
using Meerkat.Ssh;

namespace Meerkat.Tests.Ssh;

/// <summary>Which terminal shows an interactive session.</summary>
public sealed class TerminalTests
{
    private static readonly string[] SshArguments = ["-p", "2222", "build.example.org"];

    // The name of the client is that of the system the tests run on, whichever terminals are asked for.
    private static readonly string Ssh = OperatingSystem.IsWindows() ? "ssh.exe" : "ssh";

    [Fact]
    public void Konsole_ComesFirstAndRunsSsh()
    {
        var commands = OpenSshClient.TerminalCommands(SshArguments, isWindows: false);

        Assert.Equal(["konsole", "x-terminal-emulator", "gnome-terminal", "xterm"], commands.Select(command => command.FileName));
        Assert.Equal("-e", commands[0].Arguments[0]);
        Assert.Equal(["sh", Ssh, .. SshArguments], commands[0].Arguments.Skip(4));
    }

    [Fact]
    public void Windows_KeepsItsTerminals()
    {
        var commands = OpenSshClient.TerminalCommands(SshArguments, isWindows: true);

        Assert.Equal(["wt.exe", Ssh], commands.Select(command => command.FileName));
    }

    [Fact]
    public void ATerminalThatIsNotInstalled_IsPassedOver()
    {
        var tried = new List<string>();

        OpenSshClient.OpenFirst(OpenSshClient.TerminalCommands(SshArguments, isWindows: false), (fileName, _) =>
        {
            tried.Add(fileName);
            if (fileName != "gnome-terminal")
            {
                throw new Win32Exception(2);
            }
        });

        Assert.Equal(["konsole", "x-terminal-emulator", "gnome-terminal"], tried);
        Assert.Throws<Win32Exception>(() => OpenSshClient.OpenFirst(
            OpenSshClient.TerminalCommands(SshArguments, isWindows: false),
            (_, _) => throw new Win32Exception(2)));
    }

    [OnLinuxFact]
    public async Task TheShellThatKeepsTheWindowOpen_NeverReadsTheArgumentsAsItsScript()
    {
        // The same wrapper around a program that prints its arguments instead of connecting anywhere.
        var script = OpenSshClient.TerminalCommands([], isWindows: false)[0].Arguments[3];
        var startInfo = new ProcessStartInfo("sh") { RedirectStandardOutput = true, RedirectStandardInput = true };
        foreach (var argument in (string[])["-c", script, "sh", "printf", "[%s]", "a b", "$(echo no)", "; exit 9"])
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.Equal("[a b][$(echo no)][; exit 9]", output);
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void OnMacOS_TheScriptRemovesItselfAndRunsSsh()
    {
        var script = OpenSshClient.MacTerminalScript(SshArguments);

        var lines = script.Split('\n');
        Assert.Equal("#!/bin/sh", lines[0]);
        Assert.Equal("rm -f -- \"$0\"", lines[1]);
        Assert.StartsWith($"'{Ssh}' '-p' '2222' 'build.example.org' ||", lines[2], StringComparison.Ordinal);
    }

    [OnLinuxOrMacOSFact]
    public async Task OnMacOS_TheShellNeverReadsAnArgumentAsPartOfTheScript()
    {
        string[] arguments = ["a b", "$(echo no)", "; exit 9", "it's"];
        var quoted = string.Join(' ', arguments.Select(OpenSshClient.QuoteForShell));
        var startInfo = new ProcessStartInfo("sh") { RedirectStandardOutput = true };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add($"printf '[%s]' {quoted}");

        using var shell = Process.Start(startInfo)!;
        var output = await shell.StandardOutput.ReadToEndAsync();
        await shell.WaitForExitAsync();

        Assert.Equal("[a b][$(echo no)][; exit 9][it's]", output);
        Assert.Equal(0, shell.ExitCode);
    }
}
