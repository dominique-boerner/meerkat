using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Meerkat.Platform.Plugins;

namespace Meerkat.App.Plugins;

/// <summary>Why a plugin could not be installed, in words the settings show.</summary>
public sealed class PluginInstallException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A plugin that was fetched and is what the list names, before anything of it is put in place.</summary>
/// <param name="Zip">The download, whose SHA-256 is the one the list names.</param>
/// <param name="Found">What its code can reach for.</param>
public sealed record FetchedPlugin(PluginDescription Plugin, byte[] Zip, PluginFindings Found)
{
    /// <summary>The list its entry is from, which is noted in its folder; null where that is not known.</summary>
    public Uri? List { get; init; }
}

/// <summary>Fetches what an entry of the list names as its download.</summary>
public interface IPluginDownloadSource
{
    /// <summary>What lies at the address, whole.</summary>
    /// <param name="token">The access token to sign in with; null where nothing is sent along.</param>
    /// <exception cref="HttpRequestException">It could not be fetched, or is more than a plugin is.</exception>
    Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken);
}

/// <param name="handler">Answers the requests in place of the network; left out everywhere but in tests.</param>
public sealed class WebPluginDownloadSource(HttpMessageHandler? handler = null) : IPluginDownloadSource, IDisposable
{
    private readonly HttpClient _client = CreateClient(handler);

    public async Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken)
    {
        if (url.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException("A plugin is only fetched over https.");
        }

        using var request = PluginListTokens.Request(url, token);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _client.Dispose();

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler);
        client.Timeout = TimeSpan.FromMinutes(2);

        // Whatever answers is read into memory, so it may not be more than a plugin is.
        client.MaxResponseContentBufferSize = PluginInstaller.MaxDownloadBytes;
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Meerkat", "1.0"));
        return client;
    }
}

/// <summary>
/// Installs a plugin from the list, when the user asks for it. What is fetched has to be the zip the
/// list names by its SHA-256, so what is installed is what the entry of the registry was merged
/// with. The files are not put into the plugins folder at once: a plugin that is replaced keeps its
/// files open while Meerkat runs. They wait in a folder next to it, and <see cref="PluginChanges"/>
/// moves them in when Meerkat starts the next time.
/// </summary>
/// <param name="stagingDirectory">Where a plugin waits for the next start, a folder for each.</param>
/// <param name="tokens">The access tokens of the lists that need a sign-in; null where nothing is sent along.</param>
/// <param name="pluginsDirectory">Where the plugins that are installed lie, a folder for each; null where that is not known.</param>
public sealed class PluginInstaller(IPluginDownloadSource source, string stagingDirectory, PluginListTokens? tokens = null, string? pluginsDirectory = null)
{
    /// <summary>More than a plugin with its libraries is, and little enough to hold in memory.</summary>
    public const int MaxDownloadBytes = 100 * 1024 * 1024;

    /// <summary>What a zip may unpack to: more would be a zip that was made to fill the disk.</summary>
    public const long MaxUnpackedBytes = 400L * 1024 * 1024;

    public const int MaxFiles = 5000;

    // What marks a folder that is still being filled; never the name of a plugin, which has no such characters at its start.
    private const string UnfinishedPrefix = ".unfinished-";

    public string StagingDirectory { get; } = stagingDirectory;

    /// <summary>The names of the plugins that wait to be moved in when Meerkat starts.</summary>
    public IReadOnlyList<string> Staged()
    {
        try
        {
            return Directory.Exists(StagingDirectory)
                ? [.. Directory.EnumerateDirectories(StagingDirectory).Select(Path.GetFileName).OfType<string>().Where(IsStagedName)]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Takes back an installation that has not been moved in yet.</summary>
    public void Discard(string id)
    {
        if (!IsStagedName(id))
        {
            return;
        }

        try
        {
            var directory = Path.Combine(StagingDirectory, id);
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PluginInstallException($"What was fetched could not be deleted: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Fetches the plugin, checks it against what the list names, and unpacks it to where it waits
    /// for the next start.
    /// </summary>
    /// <exception cref="PluginInstallException">It could not be fetched, is not what the list names, or is no plugin.</exception>
    public Task StageAsync(PluginDescription plugin, CancellationToken cancellationToken) => StageAsync(plugin, null, cancellationToken);

    /// <summary>
    /// Fetches the plugin as <see cref="StageAsync(PluginDescription, CancellationToken)"/> does, and
    /// signs in with the token of its list where what is fetched lies on the host of that list.
    /// </summary>
    /// <param name="list">The list the entry is from; null where that is not known, and nothing is sent along then.</param>
    /// <exception cref="PluginInstallException">It could not be fetched, is not what the list names, or is no plugin.</exception>
    public async Task StageAsync(PluginDescription plugin, Uri? list, CancellationToken cancellationToken) =>
        Stage(await FetchAsync(plugin, list, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// What the code of the plugin that is installed can reach for, read from its folder; null where
    /// no plugin of that id is installed from a folder Meerkat knows.
    /// </summary>
    public PluginFindings? InstalledFindings(string id)
    {
        if (pluginsDirectory is null || !PluginChanges.IsPluginName(id))
        {
            return null;
        }

        var directory = Path.Combine(pluginsDirectory, id);
        return Directory.Exists(directory) ? PluginFindings.ReadFolder(directory, id) : null;
    }

    /// <summary>
    /// The list the plugin that is installed was installed from; null for one that was copied into
    /// the folder by hand, for one that is not installed, and where the folder is not known.
    /// </summary>
    public Uri? InstalledFrom(string id)
    {
        if (pluginsDirectory is null || !PluginChanges.IsPluginName(id))
        {
            return null;
        }

        var directory = Path.Combine(pluginsDirectory, id);
        return Directory.Exists(directory) ? PluginOrigin.Read(directory, id) : null;
    }

    /// <summary>
    /// Fetches the plugin, checks it against what the list names, and reads from its code what it can
    /// reach for. Nothing is unpacked and nothing of the plugin runs: what is returned is held in
    /// memory until <see cref="Stage"/> puts it where it waits for the next start, or it is dropped.
    /// </summary>
    /// <param name="list">The list the entry is from; null where that is not known, and nothing is sent along then.</param>
    /// <exception cref="PluginInstallException">It could not be fetched, or is not what the list names.</exception>
    public async Task<FetchedPlugin> FetchAsync(PluginDescription plugin, Uri? list, CancellationToken cancellationToken)
    {
        if (plugin.Download is not { } download || !PluginChanges.IsPluginName(plugin.Id) || !IsStagedName(plugin.Id))
        {
            throw new PluginInstallException("The list names nothing to fetch for this plugin.");
        }

        var token = list is null ? null : tokens?.For(list, download.Url);
        byte[] zip;
        try
        {
            zip = await source.ReadAsync(download.Url, token, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new PluginInstallException(
                token is not null
                    ? $"{download.Url.Host} did not take the access token of the list. Nothing was installed."
                    : list is not null && PluginListTokens.SameHost(list, download.Url)
                        ? $"{download.Url.Host} asks for a sign-in. Enter an access token at the list the plugin is from."
                        : $"{download.Url.Host} asks for a sign-in, and the access token of a list is only sent to the host of that list.",
                exception);
        }
        catch (HttpRequestException exception)
        {
            throw new PluginInstallException($"It could not be fetched from {download.Url.Host}: {exception.Message}", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PluginInstallException($"{download.Url.Host} did not answer in time.", exception);
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(zip));
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(hash), System.Text.Encoding.ASCII.GetBytes(download.Sha256)))
        {
            throw new PluginInstallException("What was fetched is not what the list names: its SHA-256 differs. Nothing was installed.");
        }

        return new FetchedPlugin(plugin, zip, PluginFindings.ReadZip(zip, plugin.Id, MaxUnpackedBytes)) { List = list };
    }

    /// <summary>Unpacks what was fetched to where it waits for the next start.</summary>
    /// <exception cref="PluginInstallException">It is no plugin, or could not be unpacked.</exception>
    public void Stage(FetchedPlugin fetched)
    {
        var plugin = fetched.Plugin;
        var unfinished = Path.Combine(StagingDirectory, UnfinishedPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            Unpack(fetched.Zip, unfinished);
            if (!File.Exists(Path.Combine(unfinished, plugin.Id + ".dll")))
            {
                throw new PluginInstallException($"What was fetched holds no {plugin.Id}.dll at its top, so it is no plugin of that name. Nothing was installed.");
            }

            // Noted before it is in place, so that the note moves in with the plugin and goes with it.
            PluginOrigin.Note(unfinished, plugin.Id, fetched.List);

            var staged = Path.Combine(StagingDirectory, plugin.Id);
            if (Directory.Exists(staged))
            {
                Directory.Delete(staged, recursive: true);
            }

            Directory.Move(unfinished, staged);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new PluginInstallException($"What was fetched could not be unpacked: {exception.Message}", exception);
        }
        finally
        {
            TryDelete(unfinished);
        }
    }

    // A name the staging folder holds a plugin under: that of a plugin, and not one of the folders that are still being filled.
    private static bool IsStagedName(string name) => PluginChanges.IsPluginName(name) && !name.StartsWith('.');

    private static void Unpack(byte[] zip, string target)
    {
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        if (archive.Entries.Count > MaxFiles)
        {
            throw new PluginInstallException("What was fetched holds more files than a plugin does. Nothing was installed.");
        }

        long unpacked = 0;
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            // A name in a zip is whatever its maker wrote: nothing is written outside the folder it is unpacked to.
            var path = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!path.StartsWith(root, StringComparison.Ordinal))
            {
                throw new PluginInstallException("What was fetched names a file outside the folder of the plugin. Nothing was installed.");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith((char)92))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = entry.Open();
            using var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            int read;
            while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
            {
                // Counted as it is unpacked: the size a zip states about a file is not what it has to unpack to.
                unpacked += read;
                if (unpacked > MaxUnpackedBytes)
                {
                    throw new PluginInstallException("What was fetched unpacks to more than a plugin is. Nothing was installed.");
                }

                to.Write(buffer, 0, read);
            }
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left for the next start, which clears what was not finished.
        }
    }
}
