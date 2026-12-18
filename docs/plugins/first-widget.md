# Build your first widget

Every setup has something nobody else has: a backup, a machine to wake, a deployment of your own. A
widget for it does not have to become part of Meerkat. You build it in a repository of your own,
copy the result into a folder, and an unchanged Meerkat loads it. This guide goes from an empty
folder to a widget that watches something real, with a status, alerts, a page, settings and an
action.

## How a plugin works

A plugin is a folder that holds an assembly of the same name. Meerkat looks into its plugins folder
when it starts, loads every assembly it finds there, and turns each public class that implements
`IOverlayWidget` into a widget. There is nothing to register and nothing to configure.

A widget gives the shell three things. The shell draws them, decides what is prominent enough to
show, and keeps a widget that fails from taking the others down.

- **A status.** One chip in the status bar: a label, a compact figure such as “6/6”, and a colour.
- **Alerts.** What needs attention right now. An error gets a card in the status bar.
- **A page.** Its place in the panel, where the user looks at details and acts on them.

Everything else is optional: a page in the settings, actions for the action search, global hotkeys,
and a card that stays below the status bar.

The interface comes from a NuGet package, `DominiqueBoerner.Meerkat.Abstractions`. Your project is
built against it; at run time Meerkat brings it itself. The package brings
[Avalonia](https://avaloniaui.net/) along, which Meerkat is built on: the page of a widget is a
control of Avalonia, written in XAML or in code.

## What you need

- **The .NET 10 SDK.** `dotnet --version` tells whether it is there.
- **Meerkat 2.8 or later**, installed from the [latest
  release](https://github.com/dominique-boerner/meerkat/releases/latest). You do not need its
  source.
- **An editor for C#**: Visual Studio, Rider or Visual Studio Code.

The steps are written for Windows. Meerkat also runs on Linux and on macOS, and a plugin is the same
on all three: it targets `net10.0` and names no system. Where a folder or a step differs there, the
guide says so.

> [!NOTE]
> **A plugin for Meerkat 1.x?** Up to 1.19 a widget handed out controls of WPF. Such a plugin is
> not loaded by Meerkat 2; [Moving a plugin to 2.0](moving-to-2.md) says what to change.

## Create the project

A template for `dotnet new` creates the project with a first widget. Install it once:

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
```

Then create your plugin. This guide builds a widget that watches when TLS certificates expire, so it
is called `Acme.Certificates`; put the name of your company or yourself in front instead of Acme.

```powershell
dotnet new meerkat-plugin -n Acme.Certificates
cd Acme.Certificates
```

The name decides what everything is called:

| From `-n Acme.Certificates` | Becomes |
|---|---|
| `Acme.Certificates` | The folder, the project, the assembly and the namespace |
| `CertificatesWidget`, `CertificatesView` | The widget and its page, named after the part behind the last dot |
| `acme-certificates` | The id of the widget |

> [!NOTE]
> **Settle the id now.** Meerkat stores the settings of a widget under its id. Once somebody uses
> the plugin, changing it means their settings are gone.

## Build and try it

Exit Meerkat from its icon in the notification area, then build the plugin and copy it to where
Meerkat looks for plugins. The project brings a target that does both:

```powershell
dotnet build -t:InstallPlugin
```

The plugin now lies in `%LocalAppData%\Meerkat\plugins\Acme.Certificates`. Start Meerkat again, and
you find the widget in three places:

- in the **status bar**, as a chip that says “Certificates ok”
- in the **panel**, with a page that shows when it last looked
- in the **settings**, where it can be switched off, and on the *Plugins* page in the list of
  plugins

> [!WARNING]
> **Exit Meerkat before every install.** A loaded plugin keeps its files open, so they cannot be
> replaced while Meerkat runs. The target says so when it fails for that reason.

This is the loop for everything that follows: exit Meerkat, `dotnet build -t:InstallPlugin`, start
Meerkat.

> [!NOTE]
> **On Linux** the plugins folder is `~/.local/share/Meerkat/plugins`, **on macOS**
> `~/Library/Application Support/Meerkat/plugins`. The target `InstallPlugin` copies the plugin
> there, into a folder `Acme.Certificates`. On a Mac, Meerkat is ended from its icon in the menu
> bar.

## What is in the project

| File | What it is |
|---|---|
| `Acme.Certificates.csproj` | The project, with the reference to the contracts and the target `InstallPlugin` |
| `CertificatesWidget.cs` | The widget: what it reports, and when |
| `CertificatesView.axaml` | Its page in the panel, with its code in `CertificatesView.axaml.cs` |
| `Acme.Certificates.xml` | What the plugin says about itself: its name, its author and what it does. The settings of Meerkat show it |
| `.github/workflows/release.yml` | Publishes the plugin on GitHub; see [Give it to others](#give-it-to-others) |
| `README.md` | For those who will use the plugin |
| `AGENTS.md` | The rules a widget follows, for a coding assistant |

Two lines of the project file are what makes it a plugin:

```xml
<!-- Copies the libraries the plugin uses next to it, where Meerkat looks for them. -->
<EnableDynamicLoading>true</EnableDynamicLoading>

<!-- Meerkat brings the contracts itself, so they are built against but not copied. -->
<PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.7.0" ExcludeAssets="runtime" />
```

Avalonia comes with the contracts, in the version Meerkat uses; do not reference it yourself in
another one. Other NuGet packages are referenced as usual. Their libraries are copied next to the
plugin and belong to it alone, so two plugins may bring different versions of the same library.

In `CertificatesWidget.cs`, note the constructor: it asks for `IOverlayState`, and Meerkat hands it
over. That is how a widget gets all [services of the shell](#what-else-a-plugin-can-do).

## Watch something

Now the widget gets something to watch. The next four steps each add or replace a file or two; the
project builds again after the last of them.

Start with the part that knows nothing of Meerkat: connect to a host, read its certificate, and say
how long it is still valid. Add a file `CertificateCheck.cs`:

**`CertificateCheck.cs`**

```csharp
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Meerkat.Abstractions;

namespace Acme.Certificates;

/// <summary>What was found out about the certificate of one host.</summary>
public sealed record CertificateResult(string Host, DateTimeOffset? ExpiresAt, string? Problem)
{
    public const int WarningDays = 14;

    public int DaysLeft => ExpiresAt is { } expiresAt ? (int)Math.Floor((expiresAt - DateTimeOffset.Now).TotalDays) : 0;

    public WidgetSeverity Severity =>
        Problem is null && DaysLeft < 0 ? WidgetSeverity.Error
        : Problem is not null || DaysLeft < WarningDays ? WidgetSeverity.Warning
        : WidgetSeverity.Ok;

    public string Detail => Problem ?? (DaysLeft < 0 ? $"expired {-DaysLeft} days ago" : $"expires in {DaysLeft} days");
}

public static class CertificateCheck
{
    public static async Task<CertificateResult> RunAsync(string host, CancellationToken stop)
    {
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, 443, stop);

            // Every certificate is accepted, as one that has expired is to be read too. Nothing is sent.
            await using var stream = new SslStream(client.GetStream(), false, (_, _, _, _) => true);
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, stop);

            return stream.RemoteCertificate is X509Certificate2 certificate
                ? new CertificateResult(host, certificate.NotAfter, null)
                : new CertificateResult(host, null, "no certificate");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new CertificateResult(host, null, exception.Message);
        }
    }
}
```

Two things here are worth copying for any widget:

- **A failed check is a result, not an exception.** A host that cannot be reached is something to
  tell the user, so it comes back as a `Problem`. It is kept apart from the bad state itself: a
  certificate that could not be read is a warning, one that has expired is an error.
- **The result knows its severity.** `WidgetSeverity` has three values, and the shell treats them
  very differently; see [the rules](#rules-of-a-good-widget).

## Settings

Which hosts to watch is for the user to say. Settings are a plain class; Meerkat stores it as JSON
in the settings file of the user, under the id of the widget. The page on which the user sets them
is not yours to draw: the widget says what can be set, and Meerkat draws it like every other page of
its settings. Add `CertificatesSettings.cs`:

**`CertificatesSettings.cs`**

```csharp
using Meerkat.Abstractions;

namespace Acme.Certificates;

/// <summary>What Meerkat stores for the widget, as JSON in the settings file of the user.</summary>
public sealed class CertificatesSettings
{
    public List<string> Hosts { get; set; } = [];
}

/// <summary>What can be set. Meerkat draws the page of the settings from it.</summary>
public sealed class CertificatesWidgetSettings(IWidgetSettingsStore store, string widgetId, Action changed) : IWidgetSettings
{
    public string Description => "Which hosts Meerkat reads the certificate of, and warns you before it expires.";

    public IReadOnlyList<WidgetOption> Options =>
    [
        new WidgetTextOption
        {
            Title = "Hosts",
            Hint = "Separated by commas. The certificate on port 443 is checked.",
            Placeholder = "example.com, example.org",
            IsCode = true,
            Get = () => string.Join(", ", store.Load<CertificatesSettings>(widgetId).Hosts),
            Set = Store,
        },
    ];

    // Stores the hosts if all of them are valid; otherwise it says what is wrong and stores nothing.
    private string? Store(string text)
    {
        var hosts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var invalid = hosts.FirstOrDefault(host => Uri.CheckHostName(host) == UriHostNameType.Unknown);
        if (invalid is not null)
        {
            return $"'{invalid}' is not a host name. Nothing was stored.";
        }

        var settings = store.Load<CertificatesSettings>(widgetId);
        settings.Hosts = [.. hosts];
        store.Save(widgetId, settings);
        changed();
        return null;
    }
}
```

An option has a title, a hint that says what it means, and two functions: `Get` reads the value that
is stored, `Set` stores a new one. These are the kinds that set a value:

| Option | Drawn as |
|---|---|
| `WidgetToggleOption` | A switch, for what is on or off |
| `WidgetChoiceOption` | Up to three answers side by side, more as a list |
| `WidgetTextOption` | A field, handed over when the user leaves it or presses Enter |
| `WidgetAccountOption` | The field for an account, for a widget that signs in somewhere |

Two more set no value: a `WidgetActionOption` is a button with its result or a link, and a
`WidgetListOption` is a list the user edits by typing. [Settings of a widget](settings.md) describes
all six.

The settings window of Meerkat has **no save button**, so every change is stored at once:

- Store a value in `Set`, as soon as it arrives.
- Do not store what is not valid. The `Set` of a field returns what is wrong as a sentence, which
  Meerkat shows below the field, and keeps what was stored last.
- Explain an option in its `Hint`, the line below its title. There are no tooltips to find.
- Let the widget follow at once. Here `Store` calls `changed`, and the widget checks again.

What a list of options cannot say, such as a sign-in or a list of machines, a widget draws itself as
a section above the options; the [reference](settings.md) has that, and options that are folded away
as advanced.

> [!NOTE]
> **This needs the contracts 2.4**, which Meerkat brings from 2.8.0 on. Before, a widget drew its
> whole page as an `IWidgetSettingsPage`. Such a page is still shown, but it is marked as
> obsolete.

## The page

The page lists the hosts with what was found. Replace both files of the view the template created:

**`CertificatesView.axaml`**

```xml
<UserControl x:Class="Acme.Certificates.CertificatesView"
             xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:local="using:Acme.Certificates">
    <StackPanel Margin="16">
        <StackPanel x:Name="Empty">
            <TextBlock Theme="{DynamicResource Overlay.Hint}" Text="No hosts yet." />
            <Button Margin="0,10,0,0" HorizontalAlignment="Left" Content="Open settings" Click="OnOpenSettings" />
        </StackPanel>
        <ItemsControl x:Name="Hosts">
            <ItemsControl.ItemTemplate>
                <DataTemplate x:DataType="local:CertificateResult">
                    <Grid Margin="0,0,0,10" ColumnDefinitions="*,Auto">
                        <TextBlock Text="{Binding Host}" Foreground="{DynamicResource Overlay.Text}" />
                        <TextBlock Grid.Column="1"
                                   Text="{Binding Detail}"
                                   FontFamily="{DynamicResource Overlay.MonoFont}"
                                   Foreground="{DynamicResource Overlay.TextMuted}" />
                    </Grid>
                </DataTemplate>
            </ItemsControl.ItemTemplate>
        </ItemsControl>
    </StackPanel>
</UserControl>
```

**`CertificatesView.axaml.cs`**

```csharp
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Acme.Certificates;

public partial class CertificatesView : UserControl
{
    public CertificatesView() => InitializeComponent();

    /// <summary>What the button of the empty page does.</summary>
    public Action? OpenSettings { get; set; }

    public void Show(IReadOnlyList<CertificateResult> results)
    {
        Empty.IsVisible = results.Count == 0;
        Hosts.ItemsSource = results;
    }

    private void OnOpenSettings(object? sender, RoutedEventArgs e) => OpenSettings?.Invoke();
}
```

A binding is checked when the project is built. That is why the `DataTemplate` names what it shows
with `x:DataType`: a property that `CertificateResult` does not have fails the build instead of
showing nothing.

A page looks like the built-in ones when it takes colours, fonts and control themes from the theme
of the shell, with `DynamicResource`. Buttons, text boxes, combo boxes, check boxes, sliders and
scroll bars are styled without doing anything.

| Kind | Keys |
|---|---|
| Brushes | `Overlay.Text` `Overlay.TextMuted` `Overlay.Accent` `Overlay.Success` `Overlay.Warning` `Overlay.Danger` `Overlay.SurfaceRaised` `Overlay.Border` `Overlay.Hover` |
| Fonts | `Overlay.UiFont` `Overlay.MonoFont` `Overlay.IconFont` |
| Control themes | `Overlay.Button` `Overlay.PrimaryButton` `Overlay.IconButton` `Overlay.Chip` `Overlay.Meter` `Overlay.ColumnHeader` `Overlay.Hint` `Overlay.FormLabel` |

A control theme is set with `Theme`, as `Overlay.Hint` is above, and an element has only one. Take
the fonts from the theme instead of naming one such as Segoe UI: the keys also name fonts that Linux
has. The icon of a widget is a glyph of `Overlay.IconFont`, which has the icons the [reference
lists](styling.md#icons) and no others.

The panel provides the background, so a page sets none. It is about 640 pixels wide until the user
drags the panel wider; a page that needs more says so with `MinimumPanelWidth`, and one that is
best seen on the whole screen with `PrefersFullScreen`.

A view has a constructor without parameters, as Avalonia expects of a control written in XAML. What
it needs is handed to it after it was made, here as `OpenSettings`.

The button of the empty page does what the widget hands it as `OpenSettings`. In the next step that
is a method of a second service of the shell: `IOverlayCommands` opens the settings, a web address
in the browser, or the page of a widget.

## The widget

The widget ties it together. Replace `CertificatesWidget.cs`:

**`CertificatesWidget.cs`**

```csharp
using Avalonia.Controls;
using Meerkat.Abstractions;

namespace Acme.Certificates;

public sealed class CertificatesWidget(
    IOverlayState overlayState,
    IWidgetSettingsStore settingsStore,
    IOverlayCommands commands) : IOverlayWidget
{
    private const string WidgetId = "acme-certificates";

    private readonly Dictionary<string, DateTimeOffset> _since = [];
    private IReadOnlyList<CertificateResult> _results = [];
    private CertificatesView? _view;
    private CancellationTokenSource? _stop;
    private Task _loop = Task.CompletedTask;
    private bool _refreshing;

    public event EventHandler? StatusChanged;

    public string Id => WidgetId;

    public string Title => "Certificates";

    public string Icon => "";

    public Control View
    {
        get
        {
            if (_view is null)
            {
                _view = new CertificatesView { OpenSettings = commands.OpenSettings };
                _view.Show(_results);
            }

            return _view;
        }
    }

    public IWidgetSettings Settings => new CertificatesWidgetSettings(settingsStore, WidgetId, () => _ = RefreshAsync(CancellationToken.None));

    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public IReadOnlyList<WidgetAction> Actions =>
    [
        new()
        {
            Id = "check-now",
            Title = "Check certificates now",
            Hint = _results.Count == 0 ? null : $"{_results.Count} hosts",
            Run = async (_, stop) =>
            {
                await RefreshAsync(stop);
                var open = _results.Count(result => result.Severity != WidgetSeverity.Ok);
                return WidgetActionResult.Success(open == 0 ? "All certificates are fine" : $"{open} of {_results.Count} need attention");
            },
        },
    ];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        settingsStore.Reloaded += OnSettingsReloaded;
        _stop = new CancellationTokenSource();
        _loop = RunAsync(_stop.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        settingsStore.Reloaded -= OnSettingsReloaded;
        _stop?.Cancel();
        await _loop;
        _stop?.Dispose();
        _stop = null;
    }

    private void OnSettingsReloaded(object? sender, EventArgs e) => _ = RefreshAsync(CancellationToken.None);

    private async Task RunAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        try
        {
            do
            {
                // Keep reporting while the panel is closed. Only when Meerkat is hidden nobody sees it.
                if (overlayState.IsVisible)
                {
                    await RefreshAsync(stop);
                }
            }
            while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException)
        {
            // The widget was stopped.
        }
    }

    private async Task RefreshAsync(CancellationToken stop)
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var hosts = settingsStore.Load<CertificatesSettings>(WidgetId).Hosts;
            var results = new List<CertificateResult>();
            foreach (var host in hosts)
            {
                results.Add(await CertificateCheck.RunAsync(host, stop));
            }

            _results = results;
            Publish();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void Publish()
    {
        var alerts = new List<WidgetAlert>();
        foreach (var result in _results.Where(result => result.Severity != WidgetSeverity.Ok))
        {
            var title = result.Problem is not null ? $"Certificate of {result.Host} could not be checked"
                : result.DaysLeft < 0 ? $"Certificate of {result.Host} has expired"
                : $"Certificate of {result.Host} expires soon";

            // The moment it was first seen, kept for as long as the alert says the same.
            if (!_since.TryGetValue(title, out var since))
            {
                _since[title] = since = DateTimeOffset.Now;
            }

            alerts.Add(new WidgetAlert(result.Severity, title, result.Detail, since));
        }

        foreach (var gone in _since.Keys.Except(alerts.Select(alert => alert.Title)).ToList())
        {
            _since.Remove(gone);
        }

        // Nothing to report before a host was entered: no chip, and no alert either.
        Status = _results.Count == 0
            ? null
            : new WidgetStatus(
                "Certificates",
                $"{_results.Count(result => result.Severity == WidgetSeverity.Ok)}/{_results.Count}",
                _results.Max(result => result.Severity));
        Alerts = alerts;
        _view?.Show(_results);

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
```

### The loop

`StartAsync` is called when the widget is switched on, `StopAsync` when it is switched off and when
Meerkat ends. Both run on the UI thread and have to return quickly, so `StartAsync` only starts the
loop and does not wait for it.

The loop itself never blocks: connecting and reading the certificate are awaited, and after each
`await` the code is back on the UI thread. That is why the widget may touch its view and its fields
without any locking. Work that has no asynchronous form, such as reading a large file or starting a
process, belongs into `Task.Run`.

`StopAsync` cancels the loop and waits until it has ended. The shell stops waiting after a few
seconds.

### The status

`Status` is the chip in the status bar: a label, a figure that is read at a glance, and the worst
severity there is. While no host is entered it is `null`, and the widget takes no place at all. A
widget that is not set up yet has nothing to report, and certainly nothing to warn about.

### The alerts

An alert has a severity, a title, a detail and the moment it was first seen. Two things keep it
calm:

- **The title stays the same** for as long as the alert says the same thing. A card the user put
  away returns when its title changes, so what changes from check to check, such as the days that
  are left, goes into the detail.
- **`Since` stays the same** across checks. The shell shows it as the age of the alert and orders
  the cards by it, so the widget remembers when it first saw each one.

### Telling the shell

The shell reads `Status` and `Alerts` again when `StatusChanged` is raised, so raise it after every
check. It may be raised from any thread.

### The action

`Actions` is what the widget does on request. The shell offers the actions of all widgets in a
search that opens above any window, with <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>A</kbd>. The list is
read every time the search opens, so the hint may follow the state of the widget.

Write the title as a request (“Check certificates now”), keep the id, and report how the action
really ended: `Run` awaits the check and only then answers. `Success` says a sentence that is shown
for a moment, `Failure` stays until it was read, and `Done` closes the search without a word.

## See it work

Exit Meerkat, install, start it again:

```powershell
dotnet build -t:InstallPlugin
```

1. The chip is gone: without hosts there is nothing to report. Open the panel, go to *Certificates*,
   and choose *Open settings*.
2. On the page of the widget, enter two hosts and press <kbd>Enter</kbd>:

   ```text
   example.com, expired.badssl.com
   ```

   The second is a public test host whose certificate has expired on purpose.
3. The status bar now shows *Certificates 1/2* in red, and a card says that the certificate of expired.badssl.com has expired.
4. Press <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>A</kbd>, type “cert”, and run *Check certificates now*.
5. Enter something that is no host name, such as `not a host`. The page says so below the field and stores nothing.

That is a complete widget in five files.

## Rules of a good widget

Meerkat is meant to be quiet. The status bar is always in view, so the shell is strict about what
reaches it, and a widget should be too.

| Severity | Status bar | Panel | Use it for |
|---|---|---|---|
| `Ok` | Green chip | No badge | Everything as it should be |
| `Warning` | Yellow chip; the alert is only counted | Yellow badge | What is worth knowing and can wait |
| `Error` | Red chip and a card | Red badge | What is broken and cannot wait |

- **No alert for a state the user chose**, such as something they stopped themselves, and none for a
  widget that is not set up yet.
- **Show the same problem on your page**, with what can be done about it. A click on a card only
  opens the page.
- **Keep reporting while the panel is closed.** The status bar depends on it. Only stop while
  `IOverlayState.IsVisible` is `false`, which means the user has hidden Meerkat.
- **Keep the UI thread free.** `StartAsync`, `StopAsync` and all code of a view run on it.
- **Fail loudly.** If `View` or `StartAsync` throws, the shell suspends the widget, writes the
  exception to the error log, says so in the status bar and offers a restart. That is better than
  catching what cannot be handled.
- **Read only, unless the user says otherwise.** A widget that changes something on another machine
  asks first; see `Confirm` below.

## What else a plugin can do

The widget of this guide uses a part of what Meerkat offers. The reference has the rest:

- [Actions](actions.md) that ask for a target in a second step, ask before they change something, or
  are offered on the card of an alert; and actions for a machine, in the menu of every machine the
  user entered.
- [Settings](settings.md) with switches and choices, options that are folded away as advanced, and a
  section the widget draws itself.
- [Services of the shell](services.md): secrets in the keyring of the system, whether the computer
  runs on battery, and other machines over SSH.
- [Hotkeys and a card that stays in view](widget.md#status-cards-and-hotkeys).
- [Extending Meerkat](extending.md): a plugin without a widget, which adds to what Meerkat and its
  widgets show, such as an entry in the menu of a note.
- [Reports](reports.md): letting plugins read what a widget knows, and offering actions on what
  another widget reports.
- [Styling](styling.md): the colours, fonts, control themes and icons of the shell, for both looks.
- [Storybook](https://dominique-boerner.github.io/meerkat/storybook/): what buttons, fields, meters and colours look like, live in the
  browser, with the XAML that draws them.

## Give it to others

Build for release and hand over the output folder, for example as a zip file; whoever uses the
plugin copies it into a folder named like the assembly, below their plugins folder. The project from
the template can do more: pushed to GitHub with a tag, it publishes a release, and with an entry in
the registry of Meerkat the plugin is installed from the settings, with *Install*. [Giving a plugin
to others](publishing.md) goes through every step, and [The project of a
plugin](project.md#versions) says which version of the contracts to build against so that an older
Meerkat still loads it.

> [!WARNING]
> **A plugin runs with all rights of the user.** Say where the source of your plugin is, so that
> those who install it can decide whether to trust it.

## Where to go on

- [Building widgets](widget.md) is the reference: every member of the interface, and what the shell
  does with it.
- The built-in widgets are written the same way, and their source is the best example of a larger
  one: [Services](../../src/Meerkat.Widgets.Services) polls web addresses,
  [Git](../../src/Meerkat.Widgets.Git) talks to a web API with a token,
  [Server](../../src/Meerkat.Widgets.Server) reaches machines over SSH, and
  [Notes](../../src/Meerkat.Widgets.Notes) brings hotkeys and a card.
- Something of the contracts does not do what it says, or lacks what your widget needs? [Say
  so](https://github.com/dominique-boerner/meerkat/issues/new/choose), with the form *Building a
  plugin*.
