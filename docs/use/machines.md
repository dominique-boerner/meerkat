# Other machines

A machine is entered once, with the access your own SSH configuration already has, and every widget can use it.

The Docker and Server widgets reach other machines over SSH, through the OpenSSH client of the system,
so your `~/.ssh/config`, the SSH agent and `known_hosts` apply as they do in a terminal. A machine is
entered once on the *Machines* page of the settings; the pages of the widgets then only choose what
the machine is used for.

- Hosts from your `~/.ssh/config` are offered by name; for others enter host name, user and port.
- Meerkat signs in with the keys your SSH agent or configuration provides, with a key file you
  pick, or with a password. A password is stored in the Windows Credential Manager (on Linux in your keyring, on macOS in your login keychain) under
  `Meerkat:machine/...`, never in `settings.json`; where the machine allows it, a key is the safer
  choice. It is kept for the address, port and user it was entered for: change one of them and
  Meerkat asks for it again.
- *Connect and check* verifies the entries with a first connection. For a machine that is not in
  `known_hosts` yet, Meerkat first shows the fingerprint of its key and stores it only once you
  confirmed it. Hosts already known there are connected to without a question. Meerkat only connects
  while the key stays the same.
- Hosts entered in earlier versions, separately for Docker and Server, are moved to this list the
  first time the new version starts; a host both widgets knew becomes one machine.
