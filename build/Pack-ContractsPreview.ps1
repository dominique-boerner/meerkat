<#
.SYNOPSIS
    Packs the contracts as a preview of the version they are about to get.

.DESCRIPTION
    Between two releases of Meerkat the contracts can change in a way plugins have to follow, above
    all with a new major version. A preview lets plugin authors build against what is on main before
    a Meerkat that brings it is released:
      - DominiqueBoerner.Meerkat.Abstractions.<contract version>-<suffix>.nupkg
      - DominiqueBoerner.Meerkat.Ssh.<contract version>-<suffix>.nupkg
    Only the version of the packages gets the suffix. The assemblies keep the version of the
    contract, which is what Meerkat checks a plugin against.

.EXAMPLE
    ./build/Pack-ContractsPreview.ps1 -Suffix preview.1
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-z]+\.[0-9]+$')]
    [string] $Suffix,

    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Resolve-Path (Join-Path $PSScriptRoot '..')

$abstractions = Join-Path $repositoryRoot 'src\Meerkat.Abstractions\Meerkat.Abstractions.csproj'
$contractVersion = (dotnet msbuild $abstractions -getProperty:ContractVersion).Trim()
if ($contractVersion -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') {
    throw "ContractVersion is '$contractVersion', which is not a version."
}

$version = "$contractVersion-$Suffix"
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

foreach ($contract in 'Meerkat.Abstractions', 'Meerkat.Ssh') {
    # The same version for both: Meerkat.Ssh then asks for the preview of Meerkat.Abstractions.
    dotnet pack (Join-Path $repositoryRoot "src\$contract\$contract.csproj") `
        --configuration Release --output $OutputDirectory --nologo "-p:PackageVersion=$version"
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet pack failed for $contract."
    }

    if (-not (Test-Path (Join-Path $OutputDirectory "DominiqueBoerner.$contract.$version.nupkg"))) {
        throw "The package of $contract was not written as version $version."
    }
}

Write-Host "Packed the contracts as $version."
