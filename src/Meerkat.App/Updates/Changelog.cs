using System.Reflection;

namespace Meerkat.App.Updates;

/// <summary>
/// The changelog Meerkat was built with. It says what the version that runs brought, also to a build
/// that cannot ask GitHub, and without asking anybody.
/// </summary>
public static class Changelog
{
    private const string ResourceName = "CHANGELOG.md";
    private const string VersionHeading = "## [";

    private static readonly Lazy<string> Embedded = new(ReadEmbedded);

    /// <summary>What the changelog says about a version, as Markdown; empty if it does not name the version.</summary>
    public static string Of(string version) => Section(Embedded.Value, version);

    /// <summary>The part of a changelog below the heading of a version, up to the heading of the one before it.</summary>
    public static string Section(string changelog, string version)
    {
        var heading = $"{VersionHeading}{version}]";
        var lines = new List<string>();
        var isInside = false;
        foreach (var rawLine in changelog.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.StartsWith(VersionHeading, StringComparison.Ordinal))
            {
                if (isInside)
                {
                    break;
                }

                isInside = line.StartsWith(heading, StringComparison.Ordinal);
                continue;
            }

            if (isInside)
            {
                lines.Add(line);
            }
        }

        return string.Join('\n', lines).Trim();
    }

    private static string ReadEmbedded()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
