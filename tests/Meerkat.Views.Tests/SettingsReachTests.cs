using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.App.SettingsUi;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Services.Settings;

namespace Meerkat.Views.Tests;

/// <summary>
/// What the user can set has to be reachable in the settings. A view model keeps working when the
/// markup that showed one of its settings is gone: nothing fails, the setting is just no longer on
/// any page, as happened to the updates and to hiding from screen capture when the windows moved to
/// Avalonia. So the view models are read for what can be set or done, and the markup of their page
/// for what it binds.
/// </summary>
public partial class SettingsReachTests
{
    private static readonly string Root = FindRoot();

    /// <summary>
    /// What is left out on purpose, each with why. An entry that is bound after all, or names nothing a
    /// view model has, fails the test as well, so that the list stays as short as it can be.
    /// </summary>
    private static readonly Dictionary<string, string> NotOnAPage = new()
    {
        ["ProjectOptionViewModel.IsVisible"] = "Set by the search text; what it means for the user is bound through IsOffered.",
        ["ServicesSettingsPageViewModel.Kind"] = "Chosen through IsStatusPage, IsHttpStatus and IsCustomJson, which are bound.",
        ["SettingsViewModel.SelectedChannel"] = "Chosen through IsStableChannel and IsPrereleaseChannel, which are bound.",
        ["SettingsViewModel.Look"] = "Chosen through IsLookSystem, IsLookDark and IsLookLight, which are bound.",
        ["WidgetPageViewModel.IsFromPlugin"] = "Set by the shell, not by the user; it decides under which heading the widget and its hotkeys stand.",
        ["WidgetPageViewModel.PrefersFullScreen"] = "What the widget asks for, not a choice of the user; it is shown through FullScreenInfo and IsFullScreenChanged.",
        ["MachinesPageViewModel.IsFormOpen"] = "Opened and closed by the commands; where the form shows is bound through EditedMachineId, IsAdding and AddForm.",
        ["MachinesPageViewModel.Authentication"] = "Chosen through UsesAgent, UsesKeyFile and UsesPassword, which are bound.",
        ["MachinesPageViewModel.HasStoredPassword"] = "Set by the form when a machine is edited; what it means for the user is shown through ShowStoredPasswordPlaceholder.",
        ["AccountViewModel.Edit"] = "Set by the commands of the row; what the row is busy with is bound through IsIdle, IsRenaming, IsRenewing and IsRemoving.",
        ["AccountViewModel.HasSecret"] = "Read from the keyring; what it means for the user is bound through IsMissing and CanRenew.",
        ["UpdateViewModel.DismissCardCommand"] = "Belongs to the card in the status bar, not to the settings.",
        ["UpdateViewModel.IsCardDismissed"] = "Belongs to the card in the status bar, not to the settings.",
    };

    public static TheoryData<string> Pages => [.. AllPages.Keys];

    private static Dictionary<string, (Type ViewModel, string[] Markup)> AllPages => new()
    {
        ["Meerkat"] = (typeof(SettingsViewModel), ["src/Meerkat.App/SettingsUi/SettingsWindow.axaml", "src/Meerkat.App/SettingsUi/MachinesView.axaml", "src/Meerkat.App/SettingsUi/MachineFormView.axaml", "src/Meerkat.App/SettingsUi/AccountsView.axaml"]),
        ["Docker"] = (typeof(DockerSettingsPageViewModel), ["src/Meerkat.Widgets.Docker/Views/DockerSettingsView.axaml", "src/Meerkat.Widgets.Docker/Settings/DockerSettingsPage.cs"]),
        ["Git"] = (typeof(GitSettingsPageViewModel), ["src/Meerkat.Widgets.Git/Views/GitSettingsView.axaml", "src/Meerkat.Widgets.Git/Settings/GitSettingsPage.cs"]),
        ["Notes"] = (typeof(NotesSettingsPageViewModel), ["src/Meerkat.Widgets.Notes/Views/NotesSettingsView.axaml", "src/Meerkat.Widgets.Notes/Settings/NotesSettingsPage.cs"]),
        ["Server"] = (typeof(ServerSettingsPageViewModel), ["src/Meerkat.Widgets.Server/Views/ServerSettingsView.axaml", "src/Meerkat.Widgets.Server/Settings/ServerSettingsPage.cs"]),
        ["Services"] = (typeof(ServicesSettingsPageViewModel), ["src/Meerkat.Widgets.Services/Views/ServicesSettingsView.axaml"]),
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void WhatCanBeSetOrDone_IsBoundOnItsPage(string page)
    {
        var (viewModel, markup) = AllPages[page];
        var bound = Bound(markup);

        var missing = Offered(viewModel)
            .Where(member => !bound.Contains(member.Name) && !NotOnAPage.ContainsKey(Key(member)))
            .Select(Key)
            .Order()
            .ToList();

        Assert.True(missing.Count == 0, $"Nothing on the page binds: {string.Join(", ", missing)}. Bind it, or name it in {nameof(NotOnAPage)} with the reason.");
    }

    [Fact]
    public void WhatIsLeftOutOnPurpose_IsStillLeftOut()
    {
        var offered = AllPages.Values
            .SelectMany(page => Offered(page.ViewModel).Select(member => (Key: Key(member), IsBound: Bound(page.Markup).Contains(member.Name))))
            .ToLookup(member => member.Key, member => member.IsBound);

        var stale = NotOnAPage.Keys.Where(key => !offered.Contains(key) || offered[key].All(isBound => isBound)).Order().ToList();

        Assert.True(stale.Count == 0, $"No longer left out, or no longer there: {string.Join(", ", stale)}. Take it from {nameof(NotOnAPage)}.");
    }

    [Fact]
    public void TheCheck_FindsWhatItIsFor()
    {
        // The two that 2.0.0 had lost are what this is about: they are seen, and seen as bound.
        var offered = Offered(typeof(SettingsViewModel)).Select(Key).ToList();
        var bound = Bound(AllPages["Meerkat"].Markup);

        Assert.Contains("SettingsViewModel.HideFromScreenCapture", offered);
        Assert.Contains("UpdateViewModel.CheckNowCommand", offered);
        Assert.Contains("HideFromScreenCapture", bound);
        Assert.DoesNotContain("NothingBindsThis", bound);

        // Not only a word somewhere in the file: what a comment or a text names is not bound by it.
        Assert.DoesNotContain("Meerkat", bound);
    }

    private static string Key(MemberInfo member) => $"{member.DeclaringType!.Name}.{member.Name}";

    /// <summary>
    /// What a page offers: the properties the user can change and the commands, of its view model and of
    /// every view model that one hands out, such as the rows of a list.
    /// </summary>
    private static List<PropertyInfo> Offered(Type root)
    {
        var seen = new HashSet<Type>();
        var pending = new Queue<Type>([root]);
        var offered = new List<PropertyInfo>();
        while (pending.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                // A delegate is how the shell wires a view model to what it can do, not something offered to the user.
                var isWiring = typeof(Delegate).IsAssignableFrom(property.PropertyType);
                if (typeof(ICommand).IsAssignableFrom(property.PropertyType) || (property.SetMethod is { IsPublic: true } && !isWiring))
                {
                    offered.Add(property);
                }

                foreach (var handedOut in ViewModelsIn(property.PropertyType))
                {
                    pending.Enqueue(handedOut);
                }
            }
        }

        return offered;
    }

    /// <summary>The view models of Meerkat a property hands out: itself, or what a list of it holds.</summary>
    private static IEnumerable<Type> ViewModelsIn(Type type)
    {
        var candidates = type.IsArray ? [type.GetElementType()!] : type.IsGenericType ? type.GetGenericArguments().Append(type) : [type];
        return candidates.Where(candidate =>
            typeof(ObservableObject).IsAssignableFrom(candidate)
            && candidate.Assembly.GetName().Name!.StartsWith("Meerkat", StringComparison.Ordinal));
    }

    /// <summary>Every name the markup binds, and every member its code-behind or the code of a page of options reaches for.</summary>
    private static HashSet<string> Bound(IEnumerable<string> markup)
    {
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relative in markup)
        {
            var file = Path.Combine(Root, relative);
            var text = File.ReadAllText(file);
            foreach (var binding in Bindings(text))
            {
                bound.UnionWith(Name().Matches(binding).Select(match => match.Value));
            }

            // A page of options has no markup for them: the shell draws what the code of the page says an option reads and sets.
            if (relative.EndsWith(".cs", StringComparison.Ordinal))
            {
                bound.UnionWith(Reached().Matches(text).Select(match => match.Groups[1].Value));
            }

            // A view may set or run something from its code, as for what a pointer does.
            if (File.Exists(file + ".cs"))
            {
                bound.UnionWith(Reached().Matches(File.ReadAllText(file + ".cs")).Select(match => match.Groups[1].Value));
            }
        }

        return bound;
    }

    /// <summary>The binding expressions of a file, each from its opening brace to the one that closes it.</summary>
    private static IEnumerable<string> Bindings(string markup)
    {
        foreach (Match start in BindingStart().Matches(markup))
        {
            var depth = 0;
            for (var index = start.Index; index < markup.Length; index++)
            {
                depth += markup[index] == '{' ? 1 : markup[index] == '}' ? -1 : 0;
                if (depth == 0)
                {
                    yield return markup[start.Index..(index + 1)];
                    break;
                }
            }
        }
    }

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Meerkat.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The tests do not run from within the repository.");
    }

    [GeneratedRegex(@"\{(?:Binding|CompiledBinding|ReflectionBinding)\b")]
    private static partial Regex BindingStart();

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Name();

    [GeneratedRegex(@"\.([A-Z][A-Za-z0-9_]*)")]
    private static partial Regex Reached();
}
