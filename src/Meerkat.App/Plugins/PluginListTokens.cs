using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Meerkat.Abstractions;

namespace Meerkat.App.Plugins;

/// <summary>
/// The access tokens of the lists that are only read after a sign-in, as a team keeps one on a
/// server of its own. A token is kept by the secret store of the system and never in the settings,
/// and it is sent to the host of its list and to no other: what a list names to fetch may lie
/// anywhere, and a token is nothing to hand to whoever is named there.
/// </summary>
public sealed class PluginListTokens(IWidgetSecretStore secrets)
{
    /// <summary>The token of the list; null if it is read without one. The list of Meerkat never has one.</summary>
    public string? Of(Uri list) =>
        list != PluginList.Address && secrets.Read(Key(list)) is { Length: > 0 } token && IsToken(token) ? token : null;

    /// <summary>
    /// The token to send along when something is fetched for a plugin of the list: the one of the
    /// list if what is fetched lies on its host, and none otherwise.
    /// </summary>
    public string? For(Uri list, Uri target) => SameHost(list, target) ? Of(list) : null;

    /// <summary>Keeps the token of a list that was added.</summary>
    /// <returns>False if the secret store of the system did not take it.</returns>
    public bool Keep(Uri list, string token)
    {
        if (list == PluginList.Address || !IsToken(token))
        {
            return false;
        }

        try
        {
            secrets.Write(Key(list), token);
            return true;
        }
        catch (Exception)
        {
            // Every system has a store of its own, and each fails in its own way.
            return false;
        }
    }

    /// <summary>Drops the token of a list that is read without one from now on, or not at all.</summary>
    /// <returns>False if the secret store of the system still holds it.</returns>
    public bool Forget(Uri list)
    {
        try
        {
            secrets.Delete(Key(list));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Whether both lie on the same host, reached the same way: over https and at the same port.</summary>
    public static bool SameHost(Uri list, Uri target) =>
        list.Scheme == Uri.UriSchemeHttps
        && target.Scheme == Uri.UriSchemeHttps
        && list.Port == target.Port
        && string.Equals(list.IdnHost, target.IdnHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the text can be sent as a token: something visible, without a blank or a line break in it.</summary>
    public static bool IsToken(string? text) => text is { Length: > 0 and <= 4096 } && text.All(character => character is > ' ' and <= '~');

    /// <summary>
    /// The request for a list or a plugin, with the token where one is sent along. It is set on the
    /// request and not on the client, so it goes to this address only: where the server answers with
    /// another address to go to, .NET leaves the header out.
    /// </summary>
    /// <exception cref="HttpRequestException">The token is nothing that can be sent.</exception>
    internal static HttpRequestMessage Request(Uri address, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (token is null)
        {
            return request;
        }

        if (!IsToken(token))
        {
            request.Dispose();
            throw new HttpRequestException("The access token has a blank or another character in it that no token has.");
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    // An address is nothing to name a secret by, so it is named by what the address hashes to, as its file is.
    private static string Key(Uri list) =>
        "plugin-list/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(list.AbsoluteUri)))[..16];
}
