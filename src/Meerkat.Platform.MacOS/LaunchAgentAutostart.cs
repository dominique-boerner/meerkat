using System.Security;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// Starts Meerkat on sign-in through a launch agent in ~/Library/LaunchAgents. System Settings lists it under
/// General → Login Items, where the user can switch it off as well.
/// </summary>
/// <param name="executablePath">The program to start, usually <see cref="MacApplication.ExecutablePath"/>.</param>
/// <param name="bundlePath">The app the program is part of; it is opened as an app, so that it starts as one.</param>
public sealed class LaunchAgentAutostart(string executablePath, string? bundlePath, string? agentsDirectory = null) : IAutostart
{
    private readonly string _path = Path.Combine(
        agentsDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
            "Library",
            "LaunchAgents"),
        MacApplication.Id + ".plist");

    // As on the other systems, the entry counts as set wherever it points to.
    public bool IsEnabled => File.Exists(_path);

    public void SetEnabled(bool isEnabled)
    {
        if (isEnabled)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, Describe(executablePath, bundlePath));
        }
        else if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    /// <summary>The launch agent: run once at sign-in, and not again when Meerkat ends.</summary>
    internal static string Describe(string executablePath, string? bundlePath)
    {
        string[] arguments = bundlePath is not null ? ["/usr/bin/open", "-a", bundlePath] : [executablePath];
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key>
              <string>{MacApplication.Id}</string>
              <key>ProgramArguments</key>
              <array>
            {string.Concat(arguments.Select(argument => $"    <string>{SecurityElement.Escape(argument)}</string>\n"))}  </array>
              <key>RunAtLoad</key>
              <true/>
              <key>ProcessType</key>
              <string>Interactive</string>
            </dict>
            </plist>

            """;
    }
}
