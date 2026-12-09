<#
.SYNOPSIS
    Publishes Meerkat for win-x64 and packages the release archives.

.DESCRIPTION
    Produces two zip files plus a SHA-256 checksum file in the output directory:
      - Meerkat-<version>-win-x64.zip                 requires the .NET Runtime
      - Meerkat-<version>-win-x64-self-contained.zip  bundles the runtime
    the setup, which installs the self-contained build and is what winget downloads:
      - Meerkat-<version>-win-x64-setup.exe           needs Inno Setup 6.3 or later to be built
    and the packages a plugin is built against, which carry the version of the contract instead of
    that of the application:
      - DominiqueBoerner.Meerkat.Abstractions.<contract version>.nupkg
      - DominiqueBoerner.Meerkat.Ssh.<contract version>.nupkg
    the template "dotnet new" creates a plugin from, which carries the version of the application:
      - DominiqueBoerner.Meerkat.Templates.<version>.nupkg
    and the packages the application is made of, in the CycloneDX format:
      - Meerkat-<version>-sbom.cdx.json

    The archives for Linux are built on Linux, by Publish-Linux.ps1. With -LinuxArchivesDirectory they
    are taken into the output directory and into the checksum file, so that a release has one. The
    same goes for the disk images for macOS, which Publish-MacOS.sh builds on a Mac, with
    -MacDownloadsDirectory.

.EXAMPLE
    ./build/Publish-Release.ps1 -Version 1.2.0

.EXAMPLE
    ./build/Publish-Release.ps1 -Version 1.2.0 -SkipInstaller
    Leaves the setup out, for a computer without Inno Setup.

.EXAMPLE
    ./build/Publish-Release.ps1 -Version 1.2.0 -LinuxArchivesDirectory linux-archives
    Adds the archives Publish-Linux.ps1 wrote, which were brought here from where it ran.

.EXAMPLE
    ./build/Publish-Release.ps1 -Version 1.2.0 -MacDownloadsDirectory macos-downloads
    Adds the disk images Publish-MacOS.sh wrote, which were brought here from where it ran.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version,

    [string]$OutputDirectory,

    [switch]$SkipInstaller,

    # A folder with the *.tar.gz of Publish-Linux.ps1. It must not lie in the output directory.
    [string]$LinuxArchivesDirectory,

    # A folder with the *.dmg of Publish-MacOS.sh. It must not lie in the output directory.
    [string]$MacDownloadsDirectory
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts'
}
$project = Join-Path $repositoryRoot 'src\Meerkat.App\Meerkat.App.csproj'
$runtime = 'win-x64'

$setupCompiler = $null
if (-not $SkipInstaller) {
    $setupCompiler = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $setupCompiler) {
        throw 'Inno Setup 6 (ISCC.exe) was not found. Install it, for example with "winget install JRSoftware.InnoSetup", or pass -SkipInstaller.'
    }
}

# What was built on another system and brought here. Looked at before anything is built, and before
# the output directory is emptied.
function Get-BroughtDownloads([string]$Directory, [string]$Filter, [string]$What) {
    if (-not $Directory) {
        return @()
    }

    $sources = @(Get-ChildItem -LiteralPath $Directory -Filter $Filter -File)
    if ($sources.Count -eq 0) {
        throw "There are no $What in $Directory."
    }

    $sourceDirectory = (Resolve-Path -LiteralPath $Directory).Path.TrimEnd('\', '/')
    $outputPath = [System.IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
    $separator = [System.IO.Path]::DirectorySeparatorChar
    if ("$sourceDirectory$separator".StartsWith("$outputPath$separator", [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "The $What lie in the output directory, which is emptied first. Put them elsewhere."
    }

    $sources
}

$linuxSources = @(Get-BroughtDownloads $LinuxArchivesDirectory '*.tar.gz' 'archives for Linux')
$macSources = @(Get-BroughtDownloads $MacDownloadsDirectory '*.dmg' 'disk images for macOS')

if (Test-Path $OutputDirectory) {
    Remove-Item $OutputDirectory -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path

$variants = @(
    @{ Suffix = ''; SelfContained = 'false' },
    @{ Suffix = '-self-contained'; SelfContained = 'true' }
)

# Build output goes to the host so that only the archive items end up in $archives.
$archives = foreach ($variant in $variants) {
    $name = "Meerkat-$Version-$runtime$($variant.Suffix)"
    $publishDirectory = Join-Path $OutputDirectory $name

    dotnet publish $project `
        --configuration Release `
        --runtime $runtime `
        --self-contained $variant.SelfContained `
        --output $publishDirectory `
        -p:Version=$Version `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $name."
    }

    # The libraries that draw come with the symbols of their native code, which are several times the
    # size of Meerkat and of no use to who runs it. They are not in the setup either: it takes single files.
    Get-ChildItem $publishDirectory -Filter '*.pdb' | Remove-Item -Force

    Copy-Item (Join-Path $repositoryRoot 'LICENSE') $publishDirectory
    Copy-Item (Join-Path $repositoryRoot 'README.md') $publishDirectory

    $archive = Join-Path $OutputDirectory "$name.zip"
    Compress-Archive -Path (Join-Path $publishDirectory '*') -DestinationPath $archive
    Get-Item $archive

    # The setup carries the self-contained build, so that it needs nothing else to be installed first.
    if ($setupCompiler -and $variant.SelfContained -eq 'true') {
        & $setupCompiler /Qp `
            "/DAppVersion=$Version" `
            "/DNumericVersion=$(($Version -split '-')[0])" `
            "/DSourceDir=$publishDirectory" `
            "/DOutputDir=$OutputDirectory" `
            (Join-Path $PSScriptRoot 'installer\Meerkat.iss') | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw 'Building the setup failed.'
        }

        Get-Item (Join-Path $OutputDirectory "Meerkat-$Version-$runtime-setup.exe")
    }

    Remove-Item $publishDirectory -Recurse -Force
}

# The same contracts the archives were built with, for those who build a plugin against this release.
$packages = foreach ($contract in 'Meerkat.Abstractions', 'Meerkat.Ssh') {
    dotnet pack (Join-Path $repositoryRoot "src\$contract\$contract.csproj") `
        --configuration Release `
        --output $OutputDirectory `
        -p:Version=$Version | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet pack failed for $contract."
    }

    # The package carries the name of the publisher in front of that of the project.
    Get-Item (Join-Path $OutputDirectory "DominiqueBoerner.$contract.*.nupkg")
}

# The template for a plugin. It is versioned with the application, so every release brings it anew.
dotnet pack (Join-Path $repositoryRoot 'templates\Meerkat.Templates\Meerkat.Templates.csproj') `
    --configuration Release `
    --output $OutputDirectory `
    -p:Version=$Version | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet pack failed for the template.'
}
$packages = @($packages) + (Get-Item (Join-Path $OutputDirectory "DominiqueBoerner.Meerkat.Templates.$Version.nupkg"))

# The packages the application is made of, for those who have to know before they run it. The tool
# comes from dotnet-tools.json and is looked for from the current folder upwards.
$sbomName = "Meerkat-$Version-sbom.cdx.json"
Push-Location $repositoryRoot
try {
    dotnet tool restore | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet tool restore failed.'
    }

    dotnet dotnet-CycloneDX $project `
        --output $OutputDirectory `
        --filename $sbomName `
        --output-format Json `
        --set-name Meerkat `
        --set-version $Version | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw 'Writing the bill of materials failed.'
    }
}
finally {
    Pop-Location
}
$sbom = Get-Item (Join-Path $OutputDirectory $sbomName)

$linuxArchives = @($linuxSources | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $OutputDirectory -PassThru })

$macDownloads = @($macSources | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $OutputDirectory -PassThru })

$files = @($archives) + $linuxArchives + $macDownloads + @($packages) + @($sbom)
$checksums = $files | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
}
Set-Content -Path (Join-Path $OutputDirectory 'SHA256SUMS.txt') -Value $checksums -Encoding ascii

$files | ForEach-Object { Write-Host "Created $($_.FullName)" }
