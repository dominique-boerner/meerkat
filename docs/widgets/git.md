# Git

The Git widget shows the pipelines of your GitLab projects or the workflow runs of your GitHub repositories, explains the ones that failed, and lists the reviews that wait for you.

![The Git page with a pipeline that failed in its test stage above the runs that are fine](../images/git-dark.png)

## At a glance

- Shows the pipelines of your GitLab projects or the workflow runs of your GitHub repositories,
  one row per branch, with status and age: the newest ones, the newest of every project and every
  branch whose latest run failed, unless it is merged already or it is a tag and a newer tag succeeded
- Explains failed runs with their stages, a link to the job log and a retry button; a stage of a
  GitLab pipeline that failed in a pipeline it started links to that pipeline
- Lists merge or pull requests waiting for your review and the ones you opened
- Shows the pipeline schedules of your GitLab projects, or the workflows GitHub starts on a
  schedule, with the result of their last run, whoever owns them and whatever ran on the branch
  since
- One layout for both providers; only the vocabulary changes
- Reports failed pipelines and failed scheduled runs as an error and waiting reviews as a hint
- Shares its pipelines with plugins, with the end of the log of the jobs that failed, and shows
  the actions they offer on a run that failed, and what these said, right on its row
- Keeps the last data visible when the token expires or a rate limit is hit, and says so

## Signing in

Open the settings, choose *Git*, pick the provider and choose the account whose personal access
token signs in. An account is a name and a token, entered once on the page *Accounts*; *New account …*
in the field adds one on the spot. The token needs:

| Provider | Token | Needed for |
|---|---|---|
| GitLab | Scope `read_api` | Everything except retrying pipelines, which needs `api` |
| GitHub | Classic token with scopes `repo` and `workflow` | Private repositories and re-running failed jobs |

Choosing the account signs in and loads your projects, as *Test connection* does again later; add the ones to watch with *+ Add a project …*
(*+ Add a repository …* on GitHub). Once signed in, *Change* opens the sign-in again. For a
self-managed GitLab or GitHub Enterprise Server, enter its address as *Server URL* under *Advanced
settings*. Only `https` addresses are accepted, because the token is sent with every request.

An account belongs to no server, so the widget remembers which provider and server you chose it for:
after changing either, it asks for the account again and sends the token nowhere new by itself. A
token that ran out is renewed on the page *Accounts*, and the widget goes on with the new one.
*Sign out* lets go of the account, which stays on the page *Accounts*. Remove the account there,
and the widget says that it lacks access.

## Behind Cloudflare Access

A server that sits behind Cloudflare Access also needs a service
token, which a policy of the application has to allow (action *Service Auth*). Open *Behind
Cloudflare Access* in the Git settings, enter client ID and client secret, and test the connection.
The client ID is saved in `settings.json` as `CloudflareAccessClientId`. The client secret is kept
where the access token is, once a connection proved that it works, under
`Meerkat:git/cloudflare-access/<host>:<port>`, such as
`Meerkat:git/cloudflare-access/git.example.com:443`. The name binds the secret to that server: after
changing the server URL it is not sent to the new one. Both are sent over `https` only. *Sign
out* removes the client secret too.

## Where the token is kept

The access token is stored with its account in the Windows Credential Manager (on Linux in your keyring, on macOS in your
login keychain), never in `settings.json`, which only keeps which account the widget uses. A token
that a version before the accounts stored under `Meerkat:git/...` becomes an account by itself,
named after the server, the first time the widget reads it. The widget only talks to the server you configured, with one exception: where that
server keeps the log of a job elsewhere, as GitHub does, the log is loaded from there over `https`,
without your access token or service token.

## The menu of a row

A click on a row opens it in the browser. Every row has a menu, behind the *⋯* that appears under
the pointer and behind a right click: it opens the row in the browser, copies its link and, for a
pipeline that failed, opens the log of the job or retries it. What plugins offer on a failed run is listed there
as well, under the name of the plugin; the answer is shown below the run.

## What plugins can read

Plugins you installed can read what this widget knows: the
pipelines it shows, and for one that failed its stages, why the provider says a job failed, and the
last 40 lines of the log of up to three jobs that failed. On GitLab that includes the jobs of the pipelines a pipeline started, its
child pipelines and those in other projects, as far as your token reaches them: a job of such a
pipeline is named with the job that started it, as in `deploy · shop › test · unit`. The log is fetched when a plugin asks for it, not before. There is nothing
to switch on for that; up to Meerkat 2.1 there was. What looks like a token or a password in a log is replaced by `[hidden]` before
it is handed on, but a log may still hold what you would not want passed on, and a plugin that
reads it may send it elsewhere.

What a plugin offers on a failed run, such as *Why did it fail?*, is in the menu of the run. Choosing
it hands the report of the run to the plugin, and what the plugin said is shown below the run until
you dismiss it or the run passes.

Of the logs it hands on the last 40 lines, and of what stands before them up to 30 lines that speak
of an error, with the lines around them: the end of a log is often only what was tidied up after
the failure. Where a log cannot be read, the report says so of that job and why, and still holds the
logs of the others.

For plugins: a run that failed is reported with the kind `pipeline-failed`, the list of all runs
with `pipelines`, and a server that cannot be reached or refuses the token with
`git-connection-failed`. A report of the kind `pipeline-failed` is made of these sections, which a
plugin may read one by one:

| Section | Holds |
|---|---|
| `summary` | Which run failed, of which project and branch, and when |
| `stages` | Its stages, or its jobs on GitHub, and how each ended |
| `jobs` | The jobs that failed, and why the provider says they did: the reason GitLab gives, the step on GitHub, or why there is no log |
| `log` | The end of the logs of the jobs that failed |
| `log-errors` | Lines further up in those logs that speak of an error |
