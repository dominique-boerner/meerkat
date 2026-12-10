<#
.SYNOPSIS
    Checks that the template for plugins still creates a project that builds, and that the code of
    the guide for plugins does.

.DESCRIPTION
    Packs templates/Meerkat.Templates, creates a plugin from the package the way "dotnet new
    meerkat-plugin" does, and builds it. The plugin is built against the contracts as a package, as
    a plugin outside this repository is: from nuget.org, or packed from this repository where their
    version is not published yet, as on the way to a release that raises ContractVersion.

    The guide, docs/plugins/first-widget.md, builds a widget step by step. Every file it shows is
    written into a second plugin from the template, as somebody who follows the guide does, and that
    plugin is built as well. A guide that fell behind the contracts fails here.

    The template is installed into a folder of its own, so the templates of the user are left alone.

.EXAMPLE
    ./build/Test-Template.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
# Outside the repository, so that the plugin does not inherit Directory.Build.props.
$work = Join-Path ([System.IO.Path]::GetTempPath()) "meerkat-template-$([guid]::NewGuid().ToString('N'))"
$hive = Join-Path $work 'hive'
$name = 'Contoso.Deploys'
$plugin = Join-Path $work $name

function Invoke-Dotnet {
    dotnet @args | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args[0]) $($args[1]) failed."
    }
}

try {
    Invoke-Dotnet pack (Join-Path $repositoryRoot 'templates\Meerkat.Templates\Meerkat.Templates.csproj') `
        --configuration Release --output $work --nologo
    $package = Get-Item (Join-Path $work 'DominiqueBoerner.Meerkat.Templates.*.nupkg')

    Invoke-Dotnet new install $package.FullName --debug:custom-hive $hive
    Invoke-Dotnet new meerkat-plugin --name $name --output $plugin --debug:custom-hive $hive

    # The names of the project decide what the widget and its id are called.
    $widget = Join-Path $plugin 'DeploysWidget.cs'
    foreach ($file in "$name.csproj", "$name.xml", 'DeploysWidget.cs', 'DeploysView.axaml', 'DeploysView.axaml.cs') {
        if (-not (Test-Path (Join-Path $plugin $file))) {
            throw "The template did not create $file."
        }
    }
    # The workflow that publishes the plugin is named after the project as well.
    $workflow = Join-Path $plugin '.github\workflows\release.yml'
    if (-not (Test-Path $workflow)) {
        throw 'The template did not create .github/workflows/release.yml.'
    }
    if (-not [System.IO.File]::ReadAllText($workflow).Contains("PLUGIN: $name")) {
        throw "The workflow does not build $name."
    }

    $source = [System.IO.File]::ReadAllText($widget)
    foreach ($expected in "namespace $name;", 'class DeploysWidget', '"contoso-deploys"') {
        if (-not $source.Contains($expected)) {
            throw "DeploysWidget.cs does not hold '$expected'."
        }
    }

    # The template names the contracts in the version of ContractVersion. Until a release brought that
    # version to nuget.org it only exists here, so the packages of this repository are offered as well.
    $contracts = Join-Path $work 'contracts'
    foreach ($project in 'Meerkat.Abstractions', 'Meerkat.Ssh') {
        Invoke-Dotnet pack (Join-Path $repositoryRoot "src\$project\$project.csproj") `
            --configuration Release --output $contracts --nologo
    }

    # Found by the plugin as it lies in the folder above it, and adds to the sources of the user.
    Set-Content -Path (Join-Path $work 'nuget.config') -Encoding utf8 -Value @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="contracts-of-this-repository" value="contracts" />
  </packageSources>
</configuration>
'@

    # Packages are kept in a folder of this run: a version packed here must not stay in the cache of
    # the user, where it would later be taken for the one that was published under the same number.
    # Without build servers: one that stays behind holds the build tasks of Avalonia in the folder of
    # this run, which then cannot be removed.
    Invoke-Dotnet build $plugin --configuration Release --nologo -warnaserror --disable-build-servers `
        "-p:RestorePackagesPath=$(Join-Path $work 'packages')"

    $output = Join-Path $plugin 'bin\Release\net10.0'
    if (-not (Test-Path (Join-Path $output "$name.dll"))) {
        throw "The build did not write $name.dll."
    }
    # Meerkat brings the contracts itself; a copy next to the plugin would only be ignored.
    if (Test-Path (Join-Path $output 'Meerkat.Abstractions.dll')) {
        throw 'The build copied Meerkat.Abstractions.dll next to the plugin.'
    }

    # The guide names each file in bold above the block that holds it.
    $guideName = 'Acme.Certificates'
    $guidePlugin = Join-Path $work $guideName
    Invoke-Dotnet new meerkat-plugin --name $guideName --output $guidePlugin --debug:custom-hive $hive

    $guide = [System.IO.File]::ReadAllText((Join-Path $repositoryRoot 'docs\plugins\first-widget.md')) -replace "`r`n", "`n"
    $files = [regex]::Matches($guide, '(?ms)^\*\*`(?<file>[^`]+)`\*\*\n\n```\w*\n(?<code>.*?)\n```')
    if ($files.Count -lt 5) {
        throw "The guide shows $($files.Count) files; it is expected to show the five of its widget."
    }
    foreach ($file in $files) {
        [System.IO.File]::WriteAllText((Join-Path $guidePlugin $file.Groups['file'].Value), $file.Groups['code'].Value + "`n")
    }

    Invoke-Dotnet build $guidePlugin --configuration Release --nologo -warnaserror --disable-build-servers `
        "-p:RestorePackagesPath=$(Join-Path $work 'packages')"
}
finally {
    if (Test-Path $work) {
        Remove-Item $work -Recurse -Force
    }
}

Write-Host 'The template creates a plugin that builds, and so does the guide.'
