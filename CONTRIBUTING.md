# Contributing to Meerkat

Thank you for wanting to help. Meerkat is maintained by one person in their spare time, so the most
useful contributions are the ones that are easy to understand and to check.

## Ways to help

- **Report a bug.** [Open an issue](https://github.com/dominique-boerner/meerkat/issues/new/choose)
  and say what you did, what you expected and what happened. The version is on the *About* page
  of the settings.
- **Suggest something.** An idea for a widget, an action or a setting is welcome as an issue, also
  when you do not plan to build it yourself.
- **Build a widget.** A widget of your own does not have to become part of Meerkat: it can be a
  plugin in a repository of your own. See [Plugins](docs/plugins/README.md). If your
  plugin does not load, the contracts lack something it needs, or you published one and would like
  it listed, there is an issue form for that: *Building a plugin*.
- **Change the code.** Fixes are welcome as a pull request right away. For anything larger, open an
  issue first, so that nobody builds something that does not fit.

Something that touches security does not belong into a public issue. See [SECURITY.md](SECURITY.md).

## Getting started

Meerkat is built with Avalonia and the .NET 10 SDK, on Windows, on Linux or on a Mac; releases are
made from `main`:

```powershell
git clone https://github.com/dominique-boerner/meerkat.git
cd meerkat
dotnet build Meerkat.slnx
dotnet test Meerkat.slnx
dotnet run --project src/Meerkat.App
```

[Building from source](docs/contributing/building.md) tells what each project is for, how to get a Docker to
try the Docker widget with, and how to fill the Git widget with made-up data.

## What a change should come with

- **Tests** for what it changes, next to the existing ones in `tests/Meerkat.Tests`. A test is named
  after what Meerkat does, such as `AMachine_IsAddedOnceItAnswered`, and must not need the network,
  Docker, SSH or a window: the folders of the tests hold fakes for all of these. What talks to
  Windows itself is in `src/Meerkat.Platform.Windows` and is tested against the real system, in
  `tests/Meerkat.Platform.Windows.Tests`; for Linux it is `src/Meerkat.Platform.Linux` and
  `tests/Meerkat.Platform.Linux.Tests`, for macOS `src/Meerkat.Platform.MacOS` and
  `tests/Meerkat.Platform.MacOS.Tests`. What is the same on every system is tested in
  `tests/Meerkat.Platform.Tests`, which also run on Linux.
- **A build without warnings.** Warnings are errors here, and the code style of `.editorconfig` is
  checked by the build.
- **An entry in [CHANGELOG.md](CHANGELOG.md)** under `Unreleased` when users will notice the change.
  It becomes the text of the release and what Meerkat shows under "What's new", so it is written
  for users, not for developers.
- **The [documentation](docs/README.md)**, where it describes what the change touches. Its pages are
  Markdown files in `docs`, and the website is built from them.
- **Comments that say why**, where the code alone does not. What the code does, it says itself.

A change to `Meerkat.Abstractions` or `Meerkat.Ssh` changes what plugins are built against. Adding
something raises the minor number of `ContractVersion` in `Directory.Build.props`; removing or
changing something a plugin may use raises the major number, and is only done for a good reason.

## Pull requests

- One pull request for one thing. A fix and an unrelated clean-up are two.
- The title says what the change does, as a sentence: "Refuse to control containers on a machine
  that may only be read".
- The description says why the change is needed, what it changes, and how it was tested. If
  something could not be tried, say so.
- The workflow *Check* builds and tests every pull request. It has to pass.
- The workflow *Check on macOS* tests a pull request only when it changes what is particular to macOS, and
  everything once it is on `main`. On a branch of this repository it can be started by hand.

## A widget for Meerkat, or a plugin?

A widget belongs into Meerkat when many developers would use it as it is. One that serves a team or
a company, or needs something only a few have, is better off as a plugin: it can be released when
you want, and does not wait for anyone here.

Either way it is written the same, so a plugin can still become part of Meerkat later.

## License

Meerkat is published under the [MIT license](LICENSE). What you contribute is published under it
as well.
