using System.ComponentModel;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Processes;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Tests.Docker;

/// <summary>The Docker of the computer itself, where there is no WSL.</summary>
public sealed class NativeDockerTests
{
    private readonly FakeProcessRunner _runner = new();

    [Fact]
    public async Task Containers_AreAskedFromTheDockerCommandItself()
    {
        var provider = new NativeCliContainerProvider(_runner);

        await provider.ListAsync(CancellationToken.None);
        await provider.RestartAsync("web", CancellationToken.None);
        _runner.StreamLines.Add(new ProcessOutputLine("2026-11-27T12:14:03.5Z boom", IsError: true));
        var lines = new List<LogLine>();
        await foreach (var line in provider.StreamLogsAsync("web", CancellationToken.None))
        {
            lines.Add(line);
        }

        Assert.All(_runner.Calls, call => Assert.Equal("docker", call.FileName));
        Assert.Equal(["ps", "-a", "--format", "json"], _runner.Calls[0].Arguments);
        Assert.Equal(["restart", "web"], _runner.Calls[1].Arguments);
        Assert.Equal(["logs", "-f", "--timestamps", "--tail", "200", "web"], _runner.Calls[2].Arguments);
        Assert.Equal("boom", Assert.Single(lines).Text);
    }

    [Theory]
    [InlineData("Cannot connect to the Docker daemon at unix:///var/run/docker.sock. Is the docker daemon running?", ContainerFailureKind.LocalDaemonUnavailable)]
    [InlineData("failed to connect to the docker API at unix:///var/run/docker.sock; check if the path is correct and if the daemon is running: dial unix /var/run/docker.sock: connect: no such file or directory", ContainerFailureKind.LocalDaemonUnavailable)]
    [InlineData("permission denied while trying to connect to the docker API at unix:///var/run/docker.sock", ContainerFailureKind.LocalPermissionDenied)]
    [InlineData("Got permission denied while trying to connect to the Docker daemon socket", ContainerFailureKind.LocalPermissionDenied)]
    [InlineData("unknown flag: --format", ContainerFailureKind.Other)]
    public async Task Failures_AreToldApartByWhatDockerSays(string error, ContainerFailureKind kind)
    {
        _runner.Result = new ProcessResult(1, string.Empty, error + "\n");

        var failure = await Assert.ThrowsAsync<ContainerProviderException>(
            () => new NativeCliContainerProvider(_runner).ListAsync(CancellationToken.None));

        Assert.Equal((kind, "docker ps -a", 1), (failure.Kind, failure.Command, failure.ExitCode));
    }

    [Fact]
    public async Task NoDockerCommand_MeansDockerIsNotInstalled()
    {
        _runner.StartFailure = new Win32Exception(2);

        var failure = await Assert.ThrowsAsync<ContainerProviderException>(
            () => new NativeCliContainerProvider(_runner).ListAsync(CancellationToken.None));

        Assert.Equal(ContainerFailureKind.LocalDockerNotInstalled, failure.Kind);
    }

    [OnLinuxTheory]
    [InlineData(ContainerFailureKind.LocalDaemonUnavailable, "Docker daemon is not running")]
    [InlineData(ContainerFailureKind.LocalDockerNotInstalled, "Docker not found")]
    [InlineData(ContainerFailureKind.LocalPermissionDenied, "Not allowed to use Docker")]
    [InlineData(ContainerFailureKind.DockerNotInstalled, "Docker not found")]
    [InlineData(ContainerFailureKind.SshUnavailable, "SSH client not found")]
    public void FailureCards_SpeakOfNeitherWslNorWindows(ContainerFailureKind kind, string title)
    {
        var card = ContainerFailureViewModel.From(new ContainerProviderException(kind, "docker ps -a", 1, "details"), "This computer");

        Assert.Equal(title, card.Title);
        Assert.Null(card.SettingsAction);
        Assert.DoesNotContain("WSL", card.Message);
        Assert.DoesNotContain("Windows", card.Message);
        Assert.DoesNotContain(".exe", card.Message);
    }

    [OnLinuxFact]
    public void TheLocalSource_IsThisComputer_WhateverDistributionTheSettingsHold()
    {
        var store = new InMemoryWidgetSettingsStore();
        store.Save(DockerWidget.WidgetId, new DockerWidgetSettings { Distribution = "Ubuntu-24.04" });

        var options = ContainerSourceOptions.ForLocal(new DockerSettingsSource(store));

        Assert.Equal("This computer", options.Label());
        Assert.Equal("docker logs -f --tail 200 web", options.DescribeLogCommand("web"));
    }

    [OnLinuxFact]
    public async Task TheSettings_OfferNoDistributionAndKeepTheStoredOne()
    {
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings { Distribution = "Debian" });

        await page.LoadDistributionsAsync(new NoWslDistributionCatalog());

        Assert.False(page.OffersDistributionChoice);
        Assert.Equal("Debian", page.ToSettings().Distribution);
    }

    [OnLinuxFact]
    public void TheApplication_IsGivenTheDockerOfTheComputer()
    {
        var services = new ServiceCollection();
        services.AddDockerWidget();
        services.AddSingleton<IProcessRunner>(_runner);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<NativeCliContainerProvider>(provider.GetRequiredService<IContainerProvider>());
        Assert.IsType<NoWslDistributionCatalog>(provider.GetRequiredService<IWslDistributionCatalog>());
        Assert.IsType<NativeDockerShell>(new DockerShellFactory(_runner, null!, null!).ForLocal(() => "Ubuntu"));
    }

    [Fact]
    public async Task Scripts_AreHandedToTheShellAsTheyAre()
    {
        _runner.Result = new ProcessResult(2, "out", "err");

        var result = await new NativeDockerShell(_runner).RunAsync("echo \"$HOME\"\r\nls", CancellationToken.None);

        Assert.Equal(new ShellResult(2, "out", "err"), result);
        var (fileName, arguments) = Assert.Single(_runner.Calls);
        Assert.Equal("sh", fileName);
        Assert.Equal(["-c", "echo \"$HOME\"\nls"], arguments);
    }

    [OnLinuxFact]
    public async Task AScript_RunsInARealShell()
    {
        var shell = new NativeDockerShell(new SystemProcessRunner());

        var result = await shell.RunAsync("set -e\r\nx='a b'\r\necho \"$x\"\r\nexit 5", CancellationToken.None);

        Assert.Equal((5, "a b\n"), (result.ExitCode, result.Output));
    }

    [Fact]
    public async Task AShellThatCannotBeStarted_IsAFailureOfTheDockerShell()
    {
        _runner.StartFailure = new Win32Exception(2);

        await Assert.ThrowsAsync<DockerShellException>(() => new NativeDockerShell(_runner).RunAsync("ls", CancellationToken.None));
    }
}
