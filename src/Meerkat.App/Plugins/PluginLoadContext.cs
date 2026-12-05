using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace Meerkat.App.Plugins;

/// <summary>
/// Loads one plugin. Whatever Meerkat brings itself is shared with the plugin, so that a widget is the
/// same type on both sides; everything else comes from the plugin's own folder and stays its own, so
/// that two plugins may bring different versions of the same library.
/// </summary>
internal sealed class PluginLoadContext(string directory) : AssemblyLoadContext(Path.GetFileName(directory))
{
    private static readonly string NativeDirectory = Path.Combine("runtimes", OperatingSystem.IsWindows() ? "win-x64" : "linux-x64", "native");

    public string Directory { get; } = directory;

    /// <summary>Whether the plugin brings an assembly of that name itself.</summary>
    public bool Brings(AssemblyName name) => FindManaged(name) is not null;

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        try
        {
            // Meerkat first: a copy of the contracts or of WPF in the plugin's folder would be a different type.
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
        foreach (var candidate in NativeFileNames(unmanagedDllName).SelectMany(fileName =>
                     new[] { Path.Combine(Directory, fileName), Path.Combine(Directory, NativeDirectory, fileName) }))
        {
            if (File.Exists(candidate))
            {
                return LoadUnmanagedDllFromPath(candidate);
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>The file names a library that is asked for by this name may have.</summary>
    private static string[] NativeFileNames(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            return [name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll"];
        }

        // On Linux a library is asked for by its full name, or without the "lib" and the ".so".
        return [name, name + ".so", "lib" + name + ".so"];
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
