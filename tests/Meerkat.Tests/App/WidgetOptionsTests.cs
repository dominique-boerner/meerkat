using Meerkat.Abstractions;
using Meerkat.App.SettingsUi;

namespace Meerkat.Tests.App;

/// <summary>The settings page the shell draws from the options a widget describes.</summary>
public sealed class WidgetOptionsTests
{
    private readonly Scanner _scanner = new();

    [Fact]
    public void Page_ShowsWhatMostSetAtOnce_AndFoldsAwayWhatFewChange()
    {
        var page = new WidgetOptionsViewModel(_scanner);

        Assert.Equal(["Scan images", "Refresh"], page.Options.Select(row => row.Title));
        Assert.Equal(["Warn from", "Scan at", "Only fixable"], page.AdvancedOptions.Select(row => row.Title));
        Assert.Equal("Looks for known vulnerabilities.", page.Options[0].Hint);

        // The heading is in capitals, as those of a section are.
        Assert.Equal("SCAN", page.OptionsTitle);
        Assert.True(page.HasOptionsTitle);
        Assert.False(new WidgetOptionsViewModel(new Scanner { OptionsTitle = null }).HasOptionsTitle);
        Assert.True(page.HasOptions);
        Assert.True(page.HasAdvancedOptions);
        Assert.False(page.HasSection);
        Assert.True(page.HasContent);
        Assert.False(page.Advanced.IsOpen);
        Assert.Equal("(3)", page.Advanced.CountText);
        Assert.Null(page.Advanced.ChangedText);
    }

    [Fact]
    public void ASwitch_StoresAtOnce_AndDecidesWhichOptionsAreThere()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var scan = Assert.IsType<ToggleRowViewModel>(page.Options[0]);
        var threshold = page.AdvancedOptions[0];
        var told = new List<string?>();
        threshold.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.True(scan.Value);
        Assert.True(threshold.IsAvailable);

        scan.Value = false;

        // The details of what is switched off are left out, and the fold counts what is left.
        Assert.False(_scanner.Scan);
        Assert.False(threshold.IsAvailable);
        Assert.NotEmpty(told);
        Assert.False(page.HasAdvancedOptions);
        Assert.Equal("(0)", page.Advanced.CountText);

        // Setting it to what it is asks nothing of the widget.
        var stored = _scanner.Stored;
        scan.Value = false;
        Assert.Equal(stored, _scanner.Stored);
    }

    [Fact]
    public void AChoice_IsDrawnSideBySideForFewAnswers_AndAsAListForMore()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var refresh = Assert.IsType<ChoiceRowViewModel>(page.Options[1]);
        var threshold = Assert.IsType<ChoiceRowViewModel>(page.AdvancedOptions[0]);
        Assert.True(refresh.IsSideBySide);
        Assert.True(threshold.IsList);
        Assert.Equal([false, true, false], refresh.Choices.Select(choice => choice.IsSelected));

        // An answer only reacts to being chosen; that the others are not follows from it.
        refresh.Choices[0].IsSelected = true;
        refresh.Choices[1].IsSelected = false;

        Assert.Equal("fast", _scanner.Refresh);
        Assert.Equal([true, false, false], refresh.Choices.Select(choice => choice.IsSelected));

        threshold.Selected = threshold.Choices[3];
        Assert.Equal("critical", _scanner.Threshold);
        Assert.Equal("Critical", threshold.Selected?.Title);

        // A list that is rebuilt reports nothing in between, which is not an answer.
        threshold.Selected = null;
        Assert.Equal("critical", _scanner.Threshold);
    }

    [Fact]
    public void WhatIsTyped_IsHandedOverWhenTheFieldIsLeft_AndStaysThereWhenItIsRefused()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);
        Assert.Equal(("03:00", "hh:mm", true), (time.Text, time.Placeholder, time.IsCode));

        time.Text = "half past three";
        Assert.Equal("03:00", _scanner.Time);
        time.CommitCommand.Execute(null);

        Assert.Equal("03:00", _scanner.Time);
        Assert.Equal("Enter the time as hh:mm.", time.Error);
        Assert.True(time.HasError);

        // Another option changing does not take away what is being corrected.
        Assert.IsType<ToggleRowViewModel>(page.Options[0]).Value = false;
        Assert.IsType<ToggleRowViewModel>(page.Options[0]).Value = true;
        Assert.Equal("half past three", time.Text);

        time.Text = "04:30";
        time.CommitCommand.Execute(null);

        Assert.Equal("04:30", _scanner.Time);
        Assert.Null(time.Error);
        Assert.True(time.IsChanged);
    }

    [Fact]
    public void TheFold_SaysWhatWasChangedInIt_AndSetsItBack()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var scan = Assert.IsType<ToggleRowViewModel>(page.Options[0]);
        var fixable = Assert.IsType<ToggleRowViewModel>(page.AdvancedOptions[2]);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);

        fixable.Value = true;
        time.Text = "04:30";
        time.CommitCommand.Execute(null);
        _scanner.Refresh = "fast";

        Assert.Equal("2 changed", page.Advanced.ChangedText);
        Assert.True(fixable.IsChanged);

        // What is in view at once is not marked, and not what is set back.
        Assert.False(page.Options[1].IsChanged);
        Assert.True(page.Options[1].DiffersFromDefault);
        Assert.False(scan.IsChanged);

        page.Advanced.ResetCommand.Execute(null);

        Assert.Equal((false, "03:00", "fast"), (_scanner.OnlyFixable, _scanner.Time, _scanner.Refresh));
        Assert.Equal("03:00", time.Text);
        Assert.False(fixable.Value);
        Assert.Null(page.Advanced.ChangedText);
    }

    [Fact]
    public void Page_FollowsWhatTheWidgetChangedByItself()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var fixable = Assert.IsType<ToggleRowViewModel>(page.AdvancedOptions[2]);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);

        _scanner.OnlyFixable = true;
        _scanner.Time = "06:00";
        _scanner.Tell();

        Assert.True(fixable.Value);
        Assert.Equal("06:00", time.Text);
        Assert.Equal("2 changed", page.Advanced.ChangedText);
    }

    [Fact]
    public void AWidgetThatNamesNothing_HasNoPage()
    {
        Assert.False(new WidgetOptionsViewModel(new Nothing()).HasContent);
    }

    /// <summary>What a widget that scans images would let the user set.</summary>
    private sealed class Scanner : IWidgetSettings
    {
        public event EventHandler? Changed;

        public bool Scan { get; set; } = true;

        public string Refresh { get; set; } = "normal";

        public string Threshold { get; set; } = "high";

        public string Time { get; set; } = "03:00";

        public bool OnlyFixable { get; set; }

        /// <summary>How often the widget was asked to store something.</summary>
        public int Stored { get; private set; }

        public string Description => "Which images are scanned.";

        public string? OptionsTitle { get; init; } = "Scan";

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetToggleOption
            {
                Title = "Scan images",
                Hint = "Looks for known vulnerabilities.",
                Default = true,
                Get = () => Scan,
                Set = value => Store(() => Scan = value),
            },
            new WidgetChoiceOption
            {
                Title = "Refresh",
                Choices = [new("fast", "Fast"), new("normal", "Normal"), new("economical", "Economical")],
                Default = "normal",
                Get = () => Refresh,
                Set = value => Store(() => Refresh = value),
            },
            new WidgetChoiceOption
            {
                Title = "Warn from",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Choices = [new("low", "Low"), new("medium", "Medium"), new("high", "High"), new("critical", "Critical")],
                Default = "high",
                Get = () => Threshold,
                Set = value => Store(() => Threshold = value),
            },
            new WidgetTextOption
            {
                Title = "Scan at",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Placeholder = "hh:mm",
                IsCode = true,
                Default = "03:00",
                Get = () => Time,
                Set = value =>
                {
                    if (!TimeOnly.TryParseExact(value, "HH:mm", out _))
                    {
                        return "Enter the time as hh:mm.";
                    }

                    Store(() => Time = value);
                    return null;
                },
            },
            new WidgetToggleOption
            {
                Title = "Only fixable",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Get = () => OnlyFixable,
                Set = value => Store(() => OnlyFixable = value),
            },
        ];

        public void Tell() => Changed?.Invoke(this, EventArgs.Empty);

        private void Store(Action store)
        {
            store();
            Stored++;
        }
    }

    private sealed class Nothing : IWidgetSettings;
}
