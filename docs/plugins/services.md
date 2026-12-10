# Services of the shell

What a widget or a plugin needs from Meerkat, it asks for in its constructor.

Request these through constructor injection.

| Service | Use it to |
|---|---|
| `IOverlayState` | Read whether Meerkat is visible and whether the panel is open, and react to changes through `Changed`. |
| `IWidgetSettingsStore` | Load and save a settings object for your widget. It is stored as JSON in the user's settings file. |
| `IWidgetSecretStore` | Keep secrets such as access tokens in the keyring of the system (on Windows the Credential Manager) instead of the settings file. |
| `IOverlayCommands` | Ask the shell to open the settings window, the page of the settings on which machines are entered, a web address in the browser or the page of a widget in the panel. |
| `IPowerStatus` | Read whether the computer runs on battery, to hold back costly work. |
| `IMeerkatApp` | Add to what Meerkat and its widgets show, and read what widgets share, see [Extending Meerkat](extending.md). |
| `IMeerkatApp.Accounts` | Read the access token of an account the user chose for your widget, see [Accounts](#accounts). |
| `IWidgetMachineActions` | Obsolete: read what widgets offer for a machine as the contracts 2.0 had it, see [The earlier way](actions.md#the-earlier-way). |

A widget that needs to reach other machines can reference the `Meerkat.Ssh` project and request
`ISshClient`. It runs commands through the OpenSSH client of the system, so the user's SSH configuration,
agent and `known_hosts` apply, and it never accepts a host key on its own. What the configuration
forwards to a machine, such as the agent or ports, is not forwarded for a command. Poll with
`HostKeyPolicy.Strict`; use `AcceptNew` only for something the user just asked for, as it asks them to
confirm the fingerprint of a host that is not known yet. `ReplaceChanged`, which needs the contracts 2.3, also
asks them about a key that differs from the one that is trusted, and puts it in its place only once they
confirmed it: use it for nothing but a button that says so.

## Secrets

A token does not belong into the settings, which are a readable file. `IWidgetSecretStore` keeps it
in the keyring of the system: the Credential Manager of Windows, the keyring on Linux, the keychain
of macOS.

```csharp
secretStore.Write("acme-certificates/token", token);
var token = secretStore.Read("acme-certificates/token");   // null if there is none
secretStore.Delete("acme-certificates/token");
```

Begin the name with the id of your widget, so that it is yours alone.

## Accounts

A token the user has entered once should not be asked for again. On the page *Accounts* of the
settings they keep their access tokens, each with a name, and a widget asks which of them to use
instead of asking for a token. This needs the contracts 2.5.

Where Meerkat draws the page, describe a `WidgetAccountOption` among the
[options](settings.md). On a page or a section the widget draws itself, show the same field:

```xml
<accounts:AccountInput xmlns:accounts="using:Meerkat.Abstractions.Accounts"
                       Accounts="{Binding Accounts}"
                       AccountId="{Binding AccountId}" />
```

`Accounts` is `IMeerkatApp.Accounts`. The field offers the accounts and *New account …*, which adds
one on the spot; a token is never typed into the widget itself.

```csharp
// Stored in the settings of the widget: which account, never the token.
_settings.AccountId = accountId;

// Whenever a request is made.
var token = app.Accounts.ReadToken(_settings.AccountId);
if (token is null)
{
    // No account was chosen, or the one that was is gone: say that access is missing.
}
```

- Keep the `Id` of the account, and read the token when it is needed instead of holding on to it.
  The user renews a token that ran out once, on the page *Accounts*, and the next request has it.
- `ReadToken` returns null when the account was removed. The field is empty again then; report it
  like a missing sign-in, with an alert that says where to choose an account.
- An account is a name and a token and belongs to no server. Send the token only where your widget
  is set up to send it; which server that is, the widget knows and the account does not.
- `Changed` is raised when an account was added, renamed or removed, or its token was renewed.
- `Add` hands over a token the widget kept for itself before, so that the user does not enter it
  again. Delete your own copy from the secret store once it is taken.
- Choosing the account is the consent of the user: a plugin that was given an account gets its
  token. Ask for one only for what the plugin says it does.
