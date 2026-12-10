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
| `IMeerkatApp.Accounts` | Read the sign-in details of an account the user chose for your widget: a token, a user name and password, an ID and secret, or a key file. See [Accounts](#accounts). |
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

Sign-in details the user has entered once should not be asked for again. On the page *Accounts* of
the settings they keep them, each with a name, and a widget asks which account to use instead of
asking for a token or a password. This needs the contracts 2.5.

An account has one of four kinds, `AccountKind`. The kind says which fields there are, not which
service the account is for:

| Kind | What it holds | Such as |
|---|---|---|
| `Token` | One access token | GitLab, GitHub, most web APIs |
| `UsernameAndPassword` | A user name and a password | A registry of images |
| `IdAndSecret` | An ID that is no secret, and its secret | A service token of Cloudflare Access |
| `KeyFile` | The content of a key file and up to two IDs | App Store Connect: issuer ID, key ID and the `.p8` |

Where Meerkat draws the page, describe a `WidgetAccountOption` with its `Kind` among the
[options](settings.md). On a page or a section the widget draws itself, show the same field:

```xml
<accounts:AccountInput xmlns:accounts="using:Meerkat.Abstractions.Accounts"
                       Kind="KeyFile"
                       IdLabels="{Binding IdLabels}"
                       Purpose="Deployments reads your releases with this account."
                       Accounts="{Binding Accounts}"
                       AccountId="{Binding AccountId}" />
```

`Accounts` is `IMeerkatApp.Accounts`. The field offers the accounts of the kind that is asked for
and a line that adds one on the spot; sign-in details are never typed into the widget itself. For a
key file, `IdLabels` names the IDs that go with it, at most two, such as `["Issuer ID", "Key ID"]`;
an ID that is named has to be entered, unless `OptionalIdLabels` names it too, as
`["Issuer ID"]` does for App Store Connect, where a key of one person has none. This holds for an
account that is added in the field. The field also offers key file accounts that were added on the
page *Accounts* or by another plugin, where an ID can be empty or stand for something else, so
check what `Read` gives you before you use it. Left out, the kind is a token.

Above the field stands "Account" and the kind that is asked for; set `Label` to call it something
else, or to nothing where the field stands beside a title of its own. `Purpose` is a sentence that
says what the account is needed for, and stands below the field while none is chosen.

```csharp
// Stored in the settings of the widget: which account, never the secret.
_settings.AccountId = accountId;
app.Accounts.Uses([accountId]);

// Whenever a request is made.
var account = app.Accounts.Read(_settings.AccountId);
if (account is null)
{
    // No account was chosen, the one that was is gone, or its secret is: say that access is missing.
    return;
}

var privateKey = account.Secret;  // the token, the password, the secret, or the content of the key file
var issuerId = account.Id(0);     // what is no secret, in the order of the labels
var keyId = account.Id(1);
```

- Keep the `Id` of the account, and read its details when they are needed instead of holding on to
  them. The user renews what ran out once, on the page *Accounts*, and the next request has it.
- `Read` returns null when the account was removed or the keyring holds nothing for it. The field
  says so, and where the keyring lost the secret it offers *Enter again …*, which opens the page
  *Accounts* at that account; report it like a missing sign-in, with an alert that says where to choose an account.
  `ReadToken` is `Read` for an account of the kind `Token`.
- An account belongs to no server. Send the secret only where your widget is set up to send it;
  which server that is, the widget knows and the account does not.
- `Uses` says which accounts the plugin uses, so that the page *Accounts* shows "used by" in their
  rows and names the plugin before one is removed. Call it at the start and whenever the account
  changes; each call replaces the last. A `WidgetAccountOption` needs no call, Meerkat reads it.
- `Changed` is raised when an account was added, renamed or removed, or its details were renewed.
- `Add` hands over sign-in details the widget kept for itself before, so that the user does not
  enter them again. Delete your own copy from the secret store once it is taken.
- A key file may hold at most 1200 characters, which is what the keyring of Windows keeps. A `.p8`
  key fits; a longer file is refused with a sentence that says so.
- Choosing the account is the consent of the user: a plugin that was given an account gets its
  details, and the field says so below the choice. Ask for one only for what the plugin says it does.
