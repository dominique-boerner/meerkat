# A widget built into Meerkat

A widget that is meant to become part of Meerkat is a project in its repository, compiled into the application. It is written like a plugin; only where it lives and how it is registered differ.

## Create a project

Add a class library next to the existing widgets and reference the abstractions:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="..\Meerkat.Abstractions\Meerkat.Abstractions.csproj" />
  </ItemGroup>
</Project>
```

The target framework and code analysis settings are inherited from `Directory.Build.props`.

## Register the widget

Expose an extension method from your project and call it in `App.ConfigureServices` of `Meerkat.App`:

```csharp
public static class DiskWidgetServiceCollectionExtensions
{
    public static IServiceCollection AddDiskWidget(this IServiceCollection services) =>
        services.AddSingleton<IOverlayWidget, DiskWidget>();
}
```

```csharp
services.AddDockerWidget();
services.AddGitWidget();
services.AddDiskWidget();
```

Add a project reference from `Meerkat.App` to the widget project and the widget appears in the status
bar, the panel and the settings.
