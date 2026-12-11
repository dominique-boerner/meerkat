using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.Views.Tests;

/// <summary>
/// The options the page "Settings of a widget" of the documentation shows, one of each kind. The page prints
/// the lines between two marks word for word, and <see cref="OptionsDocsPicturesTests"/> draws
/// the option they describe as its picture, so an example on the page is one that compiles and
/// looks as shown.
/// </summary>
internal sealed class ComponentOptions(string? accountId)
{
    private readonly Sample _settings = new() { AccountId = accountId };

    /// <summary>The options in the order of their marks; a mark names the picture of what follows it.</summary>
    public IReadOnlyList<WidgetOption> Options =>
    [
        // <toggle>
        new WidgetToggleOption
        {
            Title = "Show stopped containers",
            Hint = "They are listed below the running ones.",
            Get = () => _settings.ShowStopped,
            Set = value => _settings.ShowStopped = value,
            Default = true,
        },
        // <choice>
        new WidgetChoiceOption
        {
            Title = "Refresh",
            Hint = "How often the containers are read.",
            Choices = [new WidgetChoice("fast", "Every 5 s"), new WidgetChoice("normal", "Every 30 s"), new WidgetChoice("slow", "Every 5 min")],
            Get = () => _settings.Refresh,
            Set = value => _settings.Refresh = value,
            Default = "normal",
        },
        // <choices>
        new WidgetChoiceOption
        {
            Title = "Report from",
            Hint = "The least a finding has to be to turn the chip red.",
            Choices =
            [
                new WidgetChoice("low", "Low"),
                new WidgetChoice("medium", "Medium"),
                new WidgetChoice("high", "High"),
                new WidgetChoice("critical", "Critical"),
            ],
            Get = () => _settings.ReportFrom,
            Set = value => _settings.ReportFrom = value,
            Default = "high",
        },
        // <textfield>
        new WidgetTextOption
        {
            Title = "Folder",
            Hint = "Where the notes are kept.",
            Placeholder = "A folder of yours",
            IsCode = true,
            Get = () => _settings.Folder,
            Set = value =>
            {
                if (value.Length == 0)
                {
                    return "The notes need a folder.";
                }

                _settings.Folder = value;
                return null;
            },
        },
        // <account>
        new WidgetAccountOption
        {
            Title = "Sign-in",
            Hint = "Deployments reads your releases with this account.",
            Kind = AccountKind.Token,
            Get = () => _settings.AccountId,
            Set = value => _settings.AccountId = value,
        },
        // <action>
        new WidgetActionOption
        {
            Title = "Connection",
            Hint = "Signs in with the chosen account and reads one repository.",
            Label = "Test connection",
            Run = _ => Task.FromResult(WidgetActionResult.Success("Connected")),
        },
        // <link>
        new WidgetActionOption
        {
            Title = "Where to get a token",
            Hint = "Needs the scope repo.",
            Label = "Create a token on github.com",
            Url = new Uri("https://github.com/settings/tokens/new?scopes=repo"),
        },
        // <list>
        new WidgetListOption
        {
            Title = "Ports to watch",
            Hint = "A dot turns red when nothing answers on the port.",
            Columns = [new WidgetListColumn("Port") { IsCode = true, IsShort = true }, new WidgetListColumn("Name")],
            Get = () => [.. _settings.Ports.Select(port => (IReadOnlyList<string>)[port.Number, port.Name])],
            Add = texts =>
            {
                if (!int.TryParse(texts[0], out var number) || number is < 1 or > 65535)
                {
                    return "Port must be a number between 1 and 65535.";
                }

                _settings.Ports.Add((texts[0], texts[1]));
                return null;
            },
            Remove = index => _settings.Ports.RemoveAt(index),
        },
    ];

    private sealed class Sample
    {
        public bool ShowStopped { get; set; } = true;

        public string Refresh { get; set; } = "normal";

        public string ReportFrom { get; set; } = "high";

        public string Folder { get; set; } = "~/Notes/Work";

        public string? AccountId { get; set; }

        public List<(string Number, string Name)> Ports { get; } = [("5432", "postgres"), ("8080", "orders-api")];
    }
}
