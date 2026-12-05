using System.Text;
using Meerkat.Platform.Remote;

namespace Meerkat.Platform.Linux;

/// <summary>The ".desktop" files that tell the desktop about Meerkat, as the XDG specification has them.</summary>
public static class DesktopEntry
{
    /// <summary>Marks the files Meerkat wrote itself; only those it may overwrite.</summary>
    internal const string OwnedMarker = "X-Meerkat-Generated=true";

    /// <summary>
    /// The entry for the start menu. Its actions are the commands that control a running Meerkat, so that
    /// KDE offers each of them for a keyboard shortcut.
    /// </summary>
    public static string ForApplication(string executablePath, string? iconPath = null)
    {
        var program = QuoteExec(executablePath);
        var text = Header(program);
        if (iconPath is not null)
        {
            text.Append("Icon=").Append(EscapeValue(iconPath)).Append('\n');
        }

        text.Append("Categories=Development;Utility;\n");

        // "status" only answers with text, which a shortcut has no use for.
        var commands = RemoteCommands.All.Where(command => command.Command != RemoteCommand.Status).ToList();
        text.Append("Actions=").AppendJoin(';', commands.Select(command => command.Name)).Append(";\n");
        foreach (var command in commands)
        {
            text.Append("\n[Desktop Action ").Append(command.Name).Append("]\n");
            text.Append("Name=").Append(command.Title).Append('\n');
            text.Append("Exec=").Append(program).Append(' ').Append(command.Name).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The entry that starts Meerkat when the user signs in.</summary>
    public static string ForAutostart(string executablePath) => Header(QuoteExec(executablePath)).ToString();

    /// <summary>
    /// Writes the entry for the start menu unless a package already installed one for the whole computer.
    /// The portal for global hotkeys only accepts an application it finds such an entry for.
    /// </summary>
    /// <param name="dataHome">The user's data folder, usually ~/.local/share.</param>
    /// <param name="systemDataDirectories">The folders packages install into, usually from XDG_DATA_DIRS.</param>
    public static void Install(
        string executablePath,
        string? iconPath = null,
        string? dataHome = null,
        IReadOnlyList<string>? systemDataDirectories = null)
    {
        var fileName = LinuxApplication.Id + ".desktop";
        var directories = systemDataDirectories
            ?? (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } configured ? configured : "/usr/local/share:/usr/share")
                .Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (directories.Any(directory => File.Exists(Path.Combine(directory, "applications", fileName))))
        {
            return;
        }

        dataHome ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        var path = Path.Combine(dataHome, "applications", fileName);
        var content = ForApplication(executablePath, iconPath);

        // Somebody's own entry stays as it is, and an unchanged one is not written again.
        if (File.Exists(path) && File.ReadAllText(path) is var existing
            && (existing == content || !existing.Contains(OwnedMarker, StringComparison.Ordinal)))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>
    /// One argument of an "Exec" line. The specification quotes in two layers: first for the command line,
    /// then, like every value of the file, for the backslash.
    /// </summary>
    internal static string QuoteExec(string argument)
    {
        var quoted = new StringBuilder("\"");
        foreach (var character in argument)
        {
            if (character is '"' or '`' or '$' or '\\')
            {
                quoted.Append('\\');
            }

            quoted.Append(character);

            // A single percent sign would start a placeholder such as %f.
            if (character == '%')
            {
                quoted.Append('%');
            }
        }

        return EscapeValue(quoted.Append('"').ToString());
    }

    private static string EscapeValue(string value) => value
        .Replace("\\", @"\\", StringComparison.Ordinal)
        .Replace("\n", @"\n", StringComparison.Ordinal)
        .Replace("\r", @"\r", StringComparison.Ordinal);

    private static StringBuilder Header(string program) => new StringBuilder()
        .Append("[Desktop Entry]\n")
        .Append("Type=Application\n")
        .Append("Name=Meerkat\n")
        .Append("Comment=An unobtrusive desktop overlay for developers\n")
        .Append("Exec=").Append(program).Append('\n')
        .Append("Terminal=false\n")
        .Append(OwnedMarker).Append('\n');
}
