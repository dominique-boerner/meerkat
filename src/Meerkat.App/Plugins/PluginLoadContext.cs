using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Meerkat.App.Plugins;

/// <summary>
/// Loads one plugin. Whatever Meerkat brings itself is shared with the plugin, so that a widget is the
/// same type on both sides; everything else comes from the plugin's own folder and stays its own, so
/// that two plugins may bring different versions of the same library.
/// </summary>
internal sealed class PluginLoadContext(string directory) : AssemblyLoadContext(Path.GetFileName(directory))
{
    public string Directory { get; } = directory;

    /// <summary>Whether the plugin brings an assembly of that name itself.</summary>
    public bool Brings(AssemblyName name) => FindManaged(name) is not null;

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        try
        {
            // Meerkat first: a copy of the contracts or of Avalonia in the plugin's folder would be a different type.
            t_isAskingHost = true;
            return Default.LoadFromAssemblyName(assemblyName);
        }
        catch (Exception exception) when (exception is FileNotFoundException or FileLoadException)
        {
            return FindManaged(assemblyName) is { } path ? LoadFromAssemblyPath(path) : null;
        }
        finally
        {
            t_isAskingHost = false;
        }
    }

    /// <summary>
    /// Whether a plugin is asking on this thread what Meerkat brings. Meerkat must not answer that by
    /// asking the plugins in turn, or the two would ask each other forever.
    /// </summary>
    public static bool IsAskingHost => t_isAskingHost;

    [ThreadStatic]
    private static bool t_isAskingHost;

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var candidate = NativeCandidates(Directory, unmanagedDllName, OperatingSystem.IsWindows(), RuntimeInformation.ProcessArchitecture, OperatingSystem.IsMacOS())
            .FirstOrDefault(File.Exists);
        return candidate is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(candidate);
    }

    /// <summary>
    /// Where a native library of the plugin may be, the first that exists being the one: beside the plugin,
    /// then where a build puts the libraries of one system, such as "runtimes/linux-x64/native".
    /// </summary>
    internal static IEnumerable<string> NativeCandidates(string directory, string name, bool isWindows, Architecture architecture, bool isMacOS = false)
    {
        // Windows asks for "sqlite3" and means "sqlite3.dll". Elsewhere a library is asked for by its full
        // name, or without the "lib" in front and the ".so" or, on macOS, the ".dylib" behind.
        var extension = isMacOS ? ".dylib" : ".so";
        string[] fileNames = isWindows
            ? [name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll"]
            : [name, name + extension, "lib" + name + extension];
        var system = isWindows ? "win" : isMacOS ? "osx" : "linux";
        var native = Path.Combine("runtimes", $"{system}-{architecture.ToString().ToLowerInvariant()}", "native");
        return fileNames.SelectMany(fileName => new[] { Path.Combine(directory, fileName), Path.Combine(directory, native, fileName) });
    }

    private string? FindManaged(AssemblyName name)
    {
        if (name.Name is null)
        {
            return null;
        }

        // Translations of a library lie in a folder named after their language.
        var folder = string.IsNullOrEmpty(name.CultureName) ? Directory : Path.Combine(Directory, name.CultureName);
        var path = Path.Combine(folder, name.Name + ".dll");
        return File.Exists(path) ? path : null;
    }
}
