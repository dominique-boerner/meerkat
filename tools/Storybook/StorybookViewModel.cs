using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Meerkat.Storybook;

/// <summary>Waits for a pause in what is typed, so that the story is not drawn anew with every letter.</summary>
internal interface IPause
{
    /// <summary>Does it once nothing more was asked for a moment; asked again meanwhile, the moment begins anew.</summary>
    void After(Action then);

    void Cancel();
}

internal abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Changed(name!);
        return true;
    }

    protected void Changed(params string[] names)
    {
        foreach (var name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

/// <summary>A line of the list at the left: a component, or the overview of its group.</summary>
internal sealed class EntryViewModel(StorybookViewModel book, StoryGroup group, Component? component) : Observable
{
    private bool _isSelected;
    private bool _isVisible = true;

    public StoryGroup Group => group;

    /// <summary>The component; null for the overview of the group.</summary>
    public Component? Component => component;

    public string Name => component?.Name ?? Stories.Overview;

    /// <summary>What the address of the page names it by: "Group/Component".</summary>
    public string Address => group.Title + "/" + Name;

    public string Xaml => component?.Xaml ?? group.Xaml;

    /// <summary>False while something else is searched for.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => Set(ref _isVisible, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value) && value)
            {
                book.Selected = this;
            }
        }
    }
}

/// <summary>A group of the list at the left, with its heading.</summary>
internal sealed class GroupViewModel(StoryGroup group, IReadOnlyList<EntryViewModel> entries) : Observable
{
    private bool _isVisible = true;

    public string Title => group.Title;

    public string Heading => group.Title.ToUpperInvariant();

    public string Count => group.Components.Count.ToString(CultureInfo.InvariantCulture);

    public IReadOnlyList<EntryViewModel> Entries => entries;

    /// <summary>False while none of its entries is what is searched for.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => Set(ref _isVisible, value);
    }
}

/// <summary>What a box shows in one look.</summary>
internal sealed record StageViewModel(ThemeVariant Look, StorySource Source);

/// <summary>A box of the page in the middle: a line that says what it holds, and the same in every look that is shown.</summary>
internal sealed record BoxViewModel(string Title, IReadOnlyList<StageViewModel> Stages);

/// <summary>A card of an overview, which leads to its component.</summary>
internal sealed record CardViewModel(string Name, string Summary, string Key, StorySource Shown, ICommand Choose)
{
    public bool HasSummary => Summary.Length > 0;
}

/// <summary>The components of a group as cards.</summary>
internal sealed record CardsViewModel(IReadOnlyList<CardViewModel> Cards);

/// <summary>What a key of the theme is in one look.</summary>
internal sealed record TokenValueViewModel(IBrush? Swatch, string Text)
{
    public bool HasSwatch => Swatch is not null;
}

/// <summary>A key of the theme, and what it is in the dark and in the light look.</summary>
internal sealed record TokenViewModel(string Key, IReadOnlyList<TokenValueViewModel> Values);

/// <summary>
/// What the storybook shows: the groups and their components, which story is chosen, the look, what
/// is searched for, the XAML as it is typed, and what that is drawn to. It needs no browser.
/// </summary>
internal sealed class StorybookViewModel : Observable
{
    public const string Dark = "Dark";
    public const string Light = "Light";
    public const string Both = "Both";

    private readonly IPause _pause;
    private readonly Action<StorySource> _check;
    private readonly Func<string, ThemeVariant, object?> _resource;
    private EntryViewModel? _selected;
    private string _look = Both;
    private string _search = string.Empty;
    private string _xaml = string.Empty;
    private string? _problem;
    private IReadOnlyList<object> _content = [];
    private IReadOnlyList<TokenViewModel> _tokens = [];

    /// <param name="groups">The groups of components to show.</param>
    /// <param name="version">The version of the contracts the components are of.</param>
    /// <param name="pause">Waits for a pause in what is typed.</param>
    /// <param name="first">The story to begin with, as "Group/Component", from the address of the page; else the first overview.</param>
    /// <param name="look">The look to begin with: "dark", "light", or both side by side.</param>
    /// <param name="check">Fails for XAML that cannot be drawn; defaults to drawing it.</param>
    /// <param name="resource">What a key of the theme is in a look; defaults to asking the application.</param>
    public StorybookViewModel(
        IReadOnlyList<StoryGroup> groups,
        string version,
        IPause pause,
        string? first = null,
        string? look = null,
        Action<StorySource>? check = null,
        Func<string, ThemeVariant, object?>? resource = null)
    {
        _pause = pause;
        _check = check ?? (source => StoryView.Build(source));
        _resource = resource ?? ((key, variant) => Application.Current!.TryGetResource(key, variant, out var found) ? found : null);
        Version = "Contracts " + version;
        Groups = [.. groups.Select(group => new GroupViewModel(
            group,
            [.. group.Components.Prepend(null).Select(component => new EntryViewModel(this, group, component))]))];
        _look = look switch { "light" => Light, "dark" => Dark, _ => Both };

        var entries = Groups.SelectMany(group => group.Entries).ToList();
        Selected = entries.Find(entry => string.Equals(entry.Address, first, StringComparison.OrdinalIgnoreCase)) ?? entries.FirstOrDefault();
    }

    public IReadOnlyList<GroupViewModel> Groups { get; }

    public string Version { get; }

    /// <summary>What is typed into the search. A group whose name it is stays whole; of the others, the stories that are.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? string.Empty))
            {
                return;
            }

            var wanted = _search.Trim();
            foreach (var group in Groups)
            {
                var whole = group.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase);
                foreach (var entry in group.Entries)
                {
                    entry.IsVisible = whole || entry.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase);
                }

                group.IsVisible = group.Entries.Any(entry => entry.IsVisible);
            }
        }
    }

    /// <summary>The story that is shown.</summary>
    public EntryViewModel? Selected
    {
        get => _selected;
        set
        {
            var before = _selected;
            if (value is null || !Set(ref _selected, value))
            {
                return;
            }

            if (before is not null)
            {
                before.IsSelected = false;
            }

            value.IsSelected = true;
            Changed(nameof(GroupTitle), nameof(Name), nameof(Key), nameof(HasKey), nameof(Heading), nameof(Summary), nameof(HasSummary), nameof(Rules), nameof(HasRules), nameof(Notes));

            // The same text again would not draw the story, so it is drawn here.
            _pause.Cancel();
            _xaml = value.Xaml;
            Changed(nameof(Xaml), nameof(IsChanged));
            Draw();
        }
    }

    public string? GroupTitle => _selected?.Group.Title;

    public string? Name => _selected?.Name;

    /// <summary>The key of the theme the component is; null for an overview and for what needs no theme.</summary>
    public string? Key => _selected?.Component?.Key;

    public bool HasKey => Key is not null;

    public string? Heading => _selected?.Component?.Name ?? _selected?.Group.Title;

    public string? Summary => _selected?.Component?.Summary ?? _selected?.Group.Summary;

    public bool HasSummary => !string.IsNullOrEmpty(Summary);

    /// <summary>The rules for using what is shown.</summary>
    public IReadOnlyList<string> Rules => _selected?.Component?.Rules ?? _selected?.Group.Rules ?? [];

    public bool HasRules => Rules.Count > 0;

    /// <summary>What the group of the story is about, with all its components.</summary>
    public string Notes => _selected?.Group is not { } group
        ? string.Empty
        : string.Join(
            "\n\n",
            [group.Summary, .. group.Rules, .. group.Components.Select(part => part.Name + ": " + string.Join(' ', [part.Summary, .. part.Rules]))]);

    /// <summary>The look the stories are shown in: <see cref="Dark"/>, <see cref="Light"/> or <see cref="Both"/>.</summary>
    public string Look
    {
        get => _look;
        set
        {
            if (Set(ref _look, value))
            {
                Changed(nameof(IsDark), nameof(IsLight), nameof(IsBoth), nameof(PageLook));
                Draw();
            }
        }
    }

    // A button that is switched off says nothing: the one that is switched on says which look it is.
    public bool IsDark
    {
        get => _look == Dark;
        set => Choose(Dark, value);
    }

    public bool IsLight
    {
        get => _look == Light;
        set => Choose(Light, value);
    }

    public bool IsBoth
    {
        get => _look == Both;
        set => Choose(Both, value);
    }

    /// <summary>The look of the page around the stories.</summary>
    public ThemeVariant PageLook => _look == Light ? ThemeVariant.Light : ThemeVariant.Dark;

    /// <summary>The XAML of the story as it stands in the editor.</summary>
    public string Xaml
    {
        get => _xaml;
        set
        {
            if (!Set(ref _xaml, value ?? string.Empty))
            {
                return;
            }

            Changed(nameof(IsChanged));

            // Drawing reads the XAML anew, which takes a moment; while it is being typed, that waits for a pause.
            if (IsChanged)
            {
                _pause.After(Draw);
            }
            else
            {
                _pause.Cancel();
                Draw();
            }
        }
    }

    /// <summary>True while the XAML is not what the story came with.</summary>
    public bool IsChanged => _xaml != _selected?.Xaml;

    /// <summary>Why the XAML cannot be drawn; null while it can.</summary>
    public string? Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value))
            {
                Changed(nameof(HasProblem));
            }
        }
    }

    public bool HasProblem => _problem is not null;

    /// <summary>What the page in the middle shows: boxes, and for an overview the cards of its group.</summary>
    public IReadOnlyList<object> Content
    {
        get => _content;
        private set => Set(ref _content, value);
    }

    /// <summary>The keys the XAML takes from the theme.</summary>
    public IReadOnlyList<TokenViewModel> Tokens
    {
        get => _tokens;
        private set => Set(ref _tokens, value);
    }

    /// <summary>Puts the XAML back to what the story came with.</summary>
    public void Reset() => Xaml = _selected?.Xaml ?? string.Empty;

    /// <summary>Draws the story from the XAML as it stands in the editor. What was drawn last stays while the XAML does not hold.</summary>
    public void Draw()
    {
        if (_selected is not { } entry)
        {
            return;
        }

        var xaml = _xaml;
        try
        {
            var source = new StorySource(xaml, ShowsStates: entry.Component is not null);
            _check(source);
            Content = entry.Component is null
                ? [Box("Example", source), Cards(entry.Group)]
                : [Box(StoryView.HasStates(xaml) ? "States" : "As it looks", source)];
            Tokens = [.. Stories.Keys(xaml).Select(Token)];
            Problem = null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Problem = exception.Message;
        }
    }

    private void Choose(string look, bool isOn)
    {
        if (isOn)
        {
            Look = look;
        }
    }

    private BoxViewModel Box(string title, StorySource source)
    {
        ThemeVariant[] looks = _look switch
        {
            Light => [ThemeVariant.Light],
            Dark => [ThemeVariant.Dark],
            _ => [ThemeVariant.Dark, ThemeVariant.Light],
        };
        return new BoxViewModel(title, [.. looks.Select(look => new StageViewModel(look, source))]);
    }

    private CardsViewModel Cards(StoryGroup group)
    {
        var entries = Groups.Single(known => known.Title == group.Title).Entries;
        return new CardsViewModel([.. entries.Where(entry => entry.Component is not null).Select(entry => new CardViewModel(
            entry.Name,
            entry.Component!.Summary,
            entry.Component.Key ?? "Needs no theme",
            new StorySource(entry.Xaml, ShowsStates: false),
            new Command(() => Selected = entry)))]);
    }

    private TokenViewModel Token(string key)
    {
        var values = new List<TokenValueViewModel>();
        foreach (var look in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            var found = _resource(key, look);
            values.Add(new TokenValueViewModel(found as IBrush, found switch
            {
                ISolidColorBrush brush => $"{look}: {Colour(brush)}",
                ControlTheme theme => $"Control theme for {theme.TargetType?.Name}",
                FontFamily font => "Font: " + font.Name.Split(',')[0],
                null => "Not in the theme",
                _ => found.GetType().Name,
            }));

            // What is no colour is the same in both looks.
            if (found is not IBrush)
            {
                break;
            }
        }

        return new TokenViewModel(key, values);
    }

    private static string Colour(ISolidColorBrush brush)
    {
        var colour = brush.Color;
        var alpha = colour.A / 255d * brush.Opacity;
        var hex = string.Create(CultureInfo.InvariantCulture, $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}");
        return alpha >= 0.995 ? hex : string.Create(CultureInfo.InvariantCulture, $"{hex} at {alpha:P0}");
    }

    private sealed class Command(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}
