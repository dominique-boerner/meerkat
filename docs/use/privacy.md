# What Meerkat does with your access

Meerkat holds access tokens and reaches your servers, so here is all it does with them.

- **No telemetry, no account.** Nothing about you or your use of Meerkat is sent anywhere.
- **It contacts what you entered, and little else.** GitHub, to look for its own [updates](updates.md);
  the servers and services you configured; the vulnerability database Trivy fetches for the
  [image scan](../widgets/docker.md); and the website of Meerkat for the list of plugins others built,
  once you ask for it. A plugin is fetched from where that list says, when you choose to install it.
  Only if you switch on *Keep plugins up to date* does Meerkat read that list by itself, at startup
  and once a day, and fetch a later version of a plugin you installed from it; see
  [Updates](updates.md#plugins).
- **Secrets are not in the settings file.** Tokens and passwords are kept in the Windows Credential
  Manager, on Linux in your keyring, on macOS in your login keychain.
- **Other machines are read-only** until you allow more for each of them, and an action that changes
  something on another machine asks first. See [Other machines](machines.md).
- **A plugin has your rights.** A plugin you install runs like any program you start and can read
  what the widgets report, so only install those you trust.
- **Meerkat says what a plugin can do before it installs it.** *Install* fetches the plugin and
  reads from its code, without running any of it, what it can reach for: your accounts and their
  secrets, your machines over SSH, your notes, starting programs, native code, loading more code,
  the network and files. Meerkat lists that, with a triangle at what reaches for sign-ins, machines,
  the system or what you wrote, and puts nothing in place before you say so. An update asks only
  when the new version can do more than the one you have, and only such an update is ever fetched
  without a click, where you switched that on. It is what Meerkat found, not what the
  plugin is allowed: nothing can be switched off there, what a plugin reaches through reflection
  is not seen, and a plugin runs with your rights whatever the list says.

How to check that a download is what was published is told under
[Verifying a download](../install/verifying-a-download.md); how to report a vulnerability, in
[SECURITY.md](../../SECURITY.md).
