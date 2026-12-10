namespace Meerkat.Widgets.Git.Providers;

/// <summary>
/// The page of a provider on which a personal access token is made, filled in with a name and with what
/// the widget needs for all it does, and no more: reading, and retrying a run, which is the one thing it writes.
/// </summary>
public static class GitTokenPage
{
    private const string TokenName = "Meerkat";

    public static Uri For(GitProviderKind kind, Uri serverUrl)
    {
        if (kind == GitProviderKind.GitLab)
        {
            return new Uri(serverUrl, $"/-/user_settings/personal_access_tokens?name={TokenName}&scopes=api");
        }

        // A classic token: a fine-grained one belongs to one owner and so leaves out the repositories of
        // organizations and of others, and where it reads it still cannot retry a run in a repository of somebody else.
        return new Uri(serverUrl, $"/settings/tokens/new?description={TokenName}&scopes=repo");
    }
}
