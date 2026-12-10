using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;

namespace Meerkat.App.Plugins;

/// <summary>
/// The access tokens of the lists that are only read after a sign-in, as a team keeps one on a
/// server of its own. The token is the one of an account of the user, which is entered once on the
/// page Accounts: the settings keep which account a list signs in with, the secret store of the
/// system keeps the token. It is sent to the host of its list and to no other: what a list names to fetch may lie
/// anywhere, and a token is nothing to hand to whoever is named there.
/// </summary>
/// <summary>Which account each list signs in with, by the name its token had in the secret store before there were accounts.</summary>
public sealed class PluginListAccounts
{
    public Dictionary<string, string> Lists { get; set; } = [];
}

/// <param name="secrets">Where a version before the accounts kept the token of a list, and where one without accounts still does.</param>
/// <param name="settings">Keeps which account a list signs in with; null where there are no accounts.</param>
/// <param name="accounts">The accounts of the user; null where there are none to choose from.</param>
public sealed class PluginListTokens(IWidgetSecretStore secrets, IWidgetSettingsStore? settings = null, AccountRegistry? accounts = null)
{
    /// <summary>Under this name the settings keep which account a list signs in with.</summary>
    public const string SettingsId = "plugin-list-accounts";

    /// <summary>The accounts a list can sign in with; null where there are none to choose from.</summary>
    public IMeerkatAccounts? Accounts => settings is null ? null : accounts;

    /// <summary>The accounts that lists sign in with, for the page Accounts to say that they are in use.</summary>
    public IEnumerable<(string By, string? AccountId)> Used() =>
        Accounts is null ? [] : [.. settings!.Load<PluginListAccounts>(SettingsId).Lists.Values.Select(id => ("Plugin lists", (string?)id))];

    /// <summary>The token of the list; null if it is read without one. The list of Meerkat never has one.</summary>
    public string? Of(Uri list)
    {
        if (list == PluginList.Address)
        {
            return null;
        }

        if (Accounts is null)
        {
            return Stored(list);
        }

        // An account that was removed leaves the list without a token: it is read as one that does not sign in.
        return AccountOf(list) is { } account && accounts!.ReadToken(account) is { } token && IsToken(token) ? token : null;
    }

    /// <summary>
    /// The account the list signs in with; null if it is read without one, or if its account is gone.
    /// A token that a version before the accounts kept for the list becomes an account on the way.
    /// </summary>
    public string? AccountOf(Uri list)
    {
        if (Accounts is null || list == PluginList.Address)
        {
            return null;
        }

        var chosen = settings!.Load<PluginListAccounts>(SettingsId);
        if (!chosen.Lists.TryGetValue(Key(list), out var id) && TakeOver(list) is { } taken)
        {
            id = taken;
        }

        return accounts!.Find(id)?.Id;
    }

    /// <summary>Says which account the list signs in with from now on; null reads it without a token.</summary>
    public void Choose(Uri list, string? accountId)
    {
        if (Accounts is null || list == PluginList.Address)
        {
            return;
        }

        var chosen = settings!.Load<PluginListAccounts>(SettingsId);
        if (accountId is null)
        {
            chosen.Lists.Remove(Key(list));
        }
        else
        {
            chosen.Lists[Key(list)] = accountId;
        }

        settings.Save(SettingsId, chosen);
    }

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
            Choose(list, null);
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

    private string? Stored(Uri list) => secrets.Read(Key(list))?.Trim() is { Length: > 0 } token && IsToken(token) ? token : null;

    // The token moves: it becomes an account with a name that says where it came from, and the list signs in with that.
    private string? TakeOver(Uri list)
    {
        try
        {
            if (Stored(list) is not { } token)
            {
                return null;
            }

            var name = $"Plugin list ({list.Host})";
            var added = accounts!.Add(name, token);
            for (var number = 2; !added.Succeeded && number < 20; number++)
            {
                added = accounts.Add($"{name} #{number}", token);
            }

            if (added.Account is not { } account)
            {
                return null;
            }

            Choose(list, account.Id);
            secrets.Delete(Key(list));
            return account.Id;
        }
        catch (Exception)
        {
            // A store that does not answer leaves the token where it is, and the list without a sign-in for now.
            return null;
        }
    }

    // An address is nothing to name a secret by, so it is named by what the address hashes to, as its file is.
    private static string Key(Uri list) =>
        "plugin-list/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(list.AbsoluteUri)))[..16];
}
