using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Meerkat.Abstractions;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;
using Meerkat.Widgets.Services.ViewModels;
using Meerkat.Widgets.Services.Views;

namespace Meerkat.Views.Tests.Services;

public class ServicesViewTests
{
    [Fact]
    public Task ServiceInTrouble_ShowsItsCardAndCanBeMuted() => Headless.Run(async () =>
    {
        var store = new FakeStore();
        store.Save("services", new ServicesWidgetSettings { Endpoints = [new() { Name = "GitHub", Url = "https://www.githubstatus.com" }] });
        var overlay = new FakeOverlay();
        var viewModel = new ServicesWidgetViewModel(new FakeChecker(), new ServicesSettingsSource(store), overlay, overlay, TimeProvider.System);
        viewModel.Start();
        var window = Headless.Show(new ServicesWidgetView { DataContext = viewModel });
        var row = window.Classed<Border>("row");
        var card = window.Classed<Border>("card");
        Assert.True(row.IsVisible);
        Assert.False(card.IsVisible);
        Assert.False(window.Classed<StackPanel>("empty").IsVisible);

        viewModel.Services[0].Apply(new ServiceState(WidgetSeverity.Error, "Major Outage"), DateTimeOffset.Now);
        Headless.Settle();

        Assert.False(row.IsVisible);
        Assert.True(card.IsVisible);
        Assert.Contains("error", card.Classes);
        Assert.False(window.Classed<TextBlock>("incident").IsVisible);
        Assert.False(window.Classed<TextBlock>("cardError").IsVisible);
        var mute = window.Classed<Button>("mute");
        Assert.Equal("Mute until resolved", mute.Content);

        window.Click(mute);

        Assert.True(viewModel.Services[0].IsMuted);
        Assert.Equal("Unmute", mute.Content);
        Assert.True(window.Classed<TextBlock>("mutedHint").IsVisible);

        window.Click(window.ButtonWith("Open status page"));
        Assert.Equal(new Uri("https://www.githubstatus.com"), Assert.Single(overlay.Opened));

        viewModel.Services[0].ApplyFailure("No answer in time", DateTimeOffset.Now);
        Headless.Settle();
        Assert.Equal("The last check failed: No answer in time", window.Classed<TextBlock>("cardError").Text);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task Form_IsOpenedByTheLinkAndFollowsTheTemplate() => Headless.Run(() =>
    {
        var model = Settings();
        var window = Headless.Show(new ServicesSettingsView { DataContext = model });
        var form = window.Classed<StackPanel>("form");
        Assert.False(form.IsVisible);

        window.Click(window.ButtonWith("Edit"));

        Assert.True(form.IsVisible);
        Assert.Equal("Edit Wiki", model.FormTitle);
        var segments = window.All<RadioButton>().ToList();
        Assert.Equal([true, false, false], segments.Select(segment => segment.IsChecked == true));
        Assert.Equal(model.Intervals[2], window.All<ComboBox>().Single().SelectedItem);
        Assert.False(window.Classed<StackPanel>("customJson").IsVisible);

        window.Click(segments[2]);

        Assert.Equal(ServiceKind.CustomJson, model.Kind);
        Assert.True(window.Classed<StackPanel>("customJson").IsVisible);

        window.Click(window.ButtonWith("Add to the list"));

        var error = window.Classed<TextBlock>("formError");
        Assert.True(error.IsVisible);
        Assert.StartsWith("Enter where the state is found", error.Text);

        window.Click(window.ButtonWith("Cancel"));
        Assert.False(form.IsVisible);
        Assert.Equal(ServiceKind.StatusPage, model.Endpoints[0].Kind);
        Assert.Equal(900, model.Endpoints[0].IntervalSeconds);
    });

    [Fact]
    public Task TestRequest_ShowsWhatCameBack() => Headless.Run(async () =>
    {
        var model = Settings();
        var window = Headless.Show(new ServicesSettingsView { DataContext = model });
        model.EditEndpointCommand.Execute(model.Endpoints[0]);
        Headless.Settle();
        Assert.False(window.Classed<Border>("testCard").IsVisible);

        await model.TestCommand.ExecuteAsync(null);
        Headless.Settle();

        Assert.True(window.Classed<Border>("testCard").IsVisible);
        Assert.Equal("Result: green · “Reachable”", window.Classed<TextBlock>("testResult").Text);
        Assert.DoesNotContain("error", window.Classed<Ellipse>("testDot").Classes);
    });

    [Fact]
    public Task Removing_LeavesTheInvitationAndOffersThePresetsAgain() => Headless.Run(() =>
    {
        var model = Settings();
        var window = Headless.Show(new ServicesSettingsView { DataContext = model });
        var empty = window.Classed<TextBlock>("noServices");
        Assert.False(empty.IsVisible);

        window.Click(window.ButtonWith("Remove"));

        Assert.Empty(model.Endpoints);
        Assert.True(empty.IsVisible);

        // The well-known services are offered where a service is added, and stay until each is.
        Assert.False(window.Classed<StackPanel>("presets").IsEffectivelyVisible);
        window.Click(window.ButtonWith("+ Add a service …"));
        Assert.True(window.Classed<StackPanel>("presets").IsEffectivelyVisible);
        foreach (var preset in model.Presets.ToList())
        {
            window.Click(window.ButtonWith(preset.Name));
        }

        Assert.Equal(4, model.Endpoints.Count);
        Assert.False(window.Classed<StackPanel>("presets").IsVisible);
        Assert.False(empty.IsVisible);
    });

    private static ServicesSettingsPageViewModel Settings() => new(
        new ServicesWidgetSettings { Endpoints = [new() { Name = "Wiki", Url = "https://wiki.example.com", IntervalSeconds = 900 }] },
        new FakeChecker());
}
