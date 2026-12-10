# DominiqueBoerner.Meerkat.Templates

A template for `dotnet new` that creates a widget for
[Meerkat](https://github.com/dominique-boerner/meerkat) as a plugin. Meerkat is a desktop overlay
for developers on Windows, Linux and macOS, built from widgets; a plugin is a widget of your own, in a repository of
your own, that an unchanged Meerkat loads.

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
dotnet new meerkat-plugin -n Acme.Deploys
cd Acme.Deploys
dotnet build -t:InstallPlugin
```

The first line is needed once. The second creates the folder `Acme.Deploys` with a project of that
name, a widget `DeploysWidget` with the id `acme-deploys`, and its page `DeploysView`. The last
builds the plugin and copies it to where Meerkat looks for plugins; exit Meerkat before, and start
it afterwards.

The project references the contracts as the package `DominiqueBoerner.Meerkat.Abstractions`, in the
version the template was published with.

[Building widgets](https://github.com/dominique-boerner/meerkat/blob/main/docs/building-widgets.md)
describes the interface, the services of the shell and the theme.
