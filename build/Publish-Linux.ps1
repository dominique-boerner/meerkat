<#
.SYNOPSIS
    Publishes Meerkat for linux-x64 and packages the archives of a release.

.DESCRIPTION
    Produces two archives in the output directory, each with one folder named like the archive:
      - Meerkat-<version>-linux-x64.tar.gz                 requires the .NET Runtime
      - Meerkat-<version>-linux-x64-self-contained.tar.gz  bundles the runtime

    It runs on Linux only: an archive packed on Windows does not say that the program may be run.

    The checksums are not written here. Publish-Release.ps1 takes the archives in with
    -LinuxArchivesDirectory and lists them in the one SHA256SUMS.txt of the release, which is signed.

.EXAMPLE
    ./build/Publish-Linux.ps1 -Version 1.2.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version,

    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'

if (-not $IsLinux) {
    throw 'The archives for Linux are packed on Linux, where a file can be marked as a program.'
}

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDirectory) {
    # Not below "artifacts": Publish-Release.ps1 empties that folder before it takes the archives in.
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts-linux'
}
$project = Join-Path $repositoryRoot 'src/Meerkat.App/Meerkat.App.csproj'
$runtime = 'linux-x64'

if (Test-Path $OutputDirectory) {
    Remove-Item $OutputDirectory -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path

$variants = @(
    @{ Suffix = ''; SelfContained = 'false' },
    @{ Suffix = '-self-contained'; SelfContained = 'true' }
)

# Build output goes to the host so that only the archives end up in $archives.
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

    # As for Windows: the symbols of the native code are of no use to who runs Meerkat.
    Get-ChildItem $publishDirectory -Filter '*.pdb' | Remove-Item -Force

    Copy-Item (Join-Path $repositoryRoot 'LICENSE') $publishDirectory
    Copy-Item (Join-Path $repositoryRoot 'README.md') $publishDirectory

    $program = Join-Path $publishDirectory 'Meerkat'
    if (-not (Test-Path $program)) {
        throw "$name has no program named Meerkat."
    }
    chmod 755 $program
    if ($LASTEXITCODE -ne 0) {
        throw "Marking the program of $name as one failed."
    }

    # With the folder in the archive, so that extracting it leaves one folder and not loose files.
    # Whoever packed it is of no interest to who extracts it.
    $archive = Join-Path $OutputDirectory "$name.tar.gz"
    tar --create --gzip --file $archive --owner=0 --group=0 --numeric-owner --directory $OutputDirectory $name
    if ($LASTEXITCODE -ne 0) {
        throw "Packing $name failed."
    }
    Get-Item $archive

    Remove-Item $publishDirectory -Recurse -Force
}

$archives | ForEach-Object { Write-Host "Created $($_.FullName)" }
