# DominiqueBoerner.Meerkat.Ssh

SSH access and the shared list of machines for widgets of
[Meerkat](https://github.com/dominique-boerner/meerkat), a desktop overlay for developers on
Windows, Linux and macOS. Reference it next to `DominiqueBoerner.Meerkat.Abstractions` when a widget you build as a
plugin has to reach other computers.

```xml
<ItemGroup>
  <!-- Meerkat brings both itself, so they are built against but not copied. -->
  <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.4.0" ExcludeAssets="runtime" />
  <PackageReference Include="DominiqueBoerner.Meerkat.Ssh" Version="2.4.0" ExcludeAssets="runtime" />
</ItemGroup>
```

The constructor of a widget may then ask for:

- `ISshClient`, which runs commands through the OpenSSH client of the system. The user's SSH
  configuration, agent and `known_hosts` apply, and it never accepts a host key on its own.
- `MachineRegistry`, the machines the user entered in Meerkat. Store the ids of those you use
  instead of keeping addresses yourself.

[Building widgets](https://github.com/dominique-boerner/meerkat/blob/main/docs/building-widgets.md)
describes how a plugin is built and installed.
