using System.Xml.Linq;

namespace Meerkat.Tests;

/// <summary>
/// Which project may build on which. A widget knows the contracts and nothing of the application, of
/// another widget or of a system, which is what lets a plugin be built like one. The projects say so
/// today; these tests keep it that way, so that a reference that crosses a line fails here and not in
/// a review.
/// </summary>
public sealed class ProjectReferencesTests
{
    private const string Contracts = "Meerkat.Abstractions";
    private const string Platform = "Meerkat.Platform";
    private const string Ssh = "Meerkat.Ssh";

    private static readonly string Root = FindRoot();

    /// <summary>What each project of the product may reference. A project that is not listed is not placed yet.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        // What plugins are built against, and what each system implements: both stand on their own.
        [Contracts] = [],
        [Platform] = [],
        ["Meerkat.Platform.Windows"] = [Contracts, Platform],
        ["Meerkat.Platform.Linux"] = [Contracts, Platform],
        ["Meerkat.Platform.MacOS"] = [Contracts, Platform],
        [Ssh] = [Contracts],
        ["Meerkat.Widgets.Docker"] = [Contracts, Ssh],
        ["Meerkat.Widgets.Git"] = [Contracts, Ssh],
        ["Meerkat.Widgets.Notes"] = [Contracts, Ssh],
        ["Meerkat.Widgets.Server"] = [Contracts, Ssh],
        ["Meerkat.Widgets.Services"] = [Contracts, Ssh],
    };

    public static TheoryData<string> Projects() => [.. ProjectsIn("src").Select(project => project.Name)];

    public static TheoryData<string> Samples() => [.. ProjectsIn("samples").Select(project => project.Name)];

    [Theory]
    [MemberData(nameof(Projects))]
    public void AProjectOfTheProduct_ReferencesOnlyWhatItsPlaceAllows(string name)
    {
        // The application puts everything together, so it may know everything.
        if (name == "Meerkat.App")
        {
            return;
        }

        Assert.True(Allowed.TryGetValue(name, out var allowed), $"{name} has no place yet: say in {nameof(ProjectReferencesTests)} what it may reference.");
        var crossing = References(Path.Combine(Root, "src", name, name + ".csproj")).Except(allowed).ToList();

        Assert.True(crossing.Count == 0, $"{name} references {string.Join(", ", crossing)}, which its place does not allow.");
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void ASamplePlugin_IsBuiltAgainstTheContractsAlone(string name)
    {
        // A sample shows what the author of a plugin has: the package of the contracts.
        Assert.Equal([Contracts], References(Path.Combine(Root, "samples", name, name + ".csproj")));
    }

    [Fact]
    public void EveryPlace_BelongsToAProjectThatExists()
    {
        var projects = ProjectsIn("src").Select(project => project.Name).ToList();

        Assert.Empty(Allowed.Keys.Except(projects));
        Assert.Contains("Meerkat.App", projects);
    }

    private static IEnumerable<DirectoryInfo> ProjectsIn(string folder) =>
        new DirectoryInfo(Path.Combine(Root, folder)).EnumerateDirectories()
            .Where(project => File.Exists(Path.Combine(project.FullName, project.Name + ".csproj")))
            .OrderBy(project => project.Name, StringComparer.Ordinal);

    private static List<string> References(string project) =>
        [.. XDocument.Load(project).Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/')))
            .Order(StringComparer.Ordinal)];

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
}
