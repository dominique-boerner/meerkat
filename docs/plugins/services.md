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
