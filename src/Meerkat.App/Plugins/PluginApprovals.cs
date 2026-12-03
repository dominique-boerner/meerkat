using System.IO;
using System.Text.Json;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Plugins;

/// <summary>
/// The plugins the user approved, each with the files it consisted of at that moment. Kept apart from
/// the settings: approving is a decision about this computer, and the settings roam between computers.
/// </summary>
public sealed class PluginApprovals
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly ErrorLog? _errorLog;
    private readonly Dictionary<string, Dictionary<string, string>> _plugins;

    public PluginApprovals(string filePath, ErrorLog? errorLog = null)
    {
        _filePath = filePath;
        _errorLog = errorLog;
        _plugins = new Dictionary<string, Dictionary<string, string>>(Read(), PluginFiles.PathComparer);
    }

    /// <summary>The files of the plugin in this folder as approved, by name; null if it never was.</summary>
    public IReadOnlyDictionary<string, string>? Find(string directory) =>
        _plugins.TryGetValue(Path.GetFullPath(directory), out var files)
            ? new Dictionary<string, string>(files, PluginFiles.PathComparer)
            : null;

    public void Approve(string directory, IReadOnlyDictionary<string, string> files)
    {
        _plugins[Path.GetFullPath(directory)] = new Dictionary<string, string>(files);
        Write();
    }

    public void Revoke(string directory)
    {
        if (_plugins.Remove(Path.GetFullPath(directory)))
        {
            Write();
        }
    }

    private Dictionary<string, Dictionary<string, string>> Read()
    {
        try
        {
            return File.Exists(_filePath)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(_filePath), Format) ?? []
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Nothing counts as approved then, which the user can put right in the settings.
            _errorLog?.Write("Reading the approved plugins failed", exception);
            return [];
        }
    }

    private void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_filePath))!);

        // Written beside it first, so that an interrupted write does not lose what was approved.
        var temporary = _filePath + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_plugins, Format));
        File.Move(temporary, _filePath, overwrite: true);
    }
}
