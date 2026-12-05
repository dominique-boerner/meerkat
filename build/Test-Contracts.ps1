<#
.SYNOPSIS
    Checks that what plugins are built against only changed together with its version.

.DESCRIPTION
    Compares the public types and members of Meerkat.Abstractions and Meerkat.Ssh with the packages
    on nuget.org, by the ContractVersion in Directory.Build.props:
      - a version that is published already must be exactly what was published: a package on
        nuget.org cannot be replaced, so a plugin would be built against something else than the
        Meerkat that loads it brings
      - a new version with the same minor number, such as 1.4.1 after 1.4.0, must be the same as well
      - a new minor version, such as 1.5.0 after 1.4.0, may add, but not remove or change
      - a new major version may do anything
    It fails when ContractVersion has to be raised, and says what differs.

    Only the signatures are compared. A member that behaves differently than before, and a resource
    of the theme that was renamed, are not found.

.EXAMPLE
    ./build/Test-Contracts.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$properties = New-Object xml
$properties.Load((Join-Path $repositoryRoot 'Directory.Build.props'))
$contractVersion = [string]($properties.Project.PropertyGroup.ContractVersion | Where-Object { $_ } | Select-Object -First 1)
if ($contractVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "ContractVersion in Directory.Build.props is '$contractVersion', but has to look like 1.4.0."
}
$current = [version]$contractVersion

# The packages are only built to be compared, so they go where nothing takes them for a release.
$output = Join-Path ([System.IO.Path]::GetTempPath()) "meerkat-contracts-$([guid]::NewGuid().ToString('N'))"

$failed = @()
try {
    foreach ($contract in 'Meerkat.Abstractions', 'Meerkat.Ssh') {
        $package = "DominiqueBoerner.$contract"

        # A version with a suffix is a preview: it promises nothing, so it is nothing to compare with.
        $published = @()
        try {
            $index = Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$($package.ToLowerInvariant())/index.json"
            $published = @($index.versions | Where-Object { $_ -match '^\d+\.\d+\.\d+$' } | ForEach-Object { [version]$_ } | Sort-Object)
        }
        catch {
            # nuget.org answers 404 for a package it does not know; everything else must not pass for "nothing published".
            $response = $_.Exception.Response
            if (-not $response -or [int]$response.StatusCode -ne 404) {
                throw "Could not ask nuget.org for the versions of ${package}: $($_.Exception.Message)"
            }
        }

        $strict = $false
        if ($published -contains $current) {
            $baseline = $current
            $strict = $true
            $rule = "is published, so it has to be exactly what is on nuget.org"
            $advice = "Raise ContractVersion in Directory.Build.props: the minor number if something was added, the major number if something was removed or changed."
        }
        else {
            $newer = @($published | Where-Object { $_ -gt $current })
            if ($newer) {
                throw "$package $($newer[-1]) is published, so ContractVersion cannot be $contractVersion. Raise it above $($newer[-1])."
            }

            $baseline = $published | Select-Object -Last 1
            if (-not $baseline) {
                Write-Host "$package $contractVersion`: nothing is published yet, so there is nothing to compare with."
                continue
            }
            if ($baseline.Major -lt $current.Major) {
                Write-Host "$package $contractVersion`: a new major version after $baseline, which may change anything."
                continue
            }

            if ($baseline.Minor -eq $current.Minor) {
                $strict = $true
                $rule = "has the minor number of $baseline, so it has to offer exactly the same"
                $advice = "Raise the minor number of ContractVersion if something was added, the major number if something was removed or changed."
            }
            else {
                $rule = "is a new minor version after $baseline, so it may add, but not remove or change"
                $advice = "Raise the major number of ContractVersion, or leave what plugins built against $baseline use as it is."
            }
        }

        Write-Host "$package $contractVersion $rule."
        $arguments = @(
            'pack', (Join-Path $repositoryRoot "src\$contract\$contract.csproj"),
            '--configuration', 'Release',
            '--output', $output,
            '--nologo',
            '-p:EnablePackageValidation=true',
            "-p:PackageValidationBaselineVersion=$baseline"
        )
        if ($strict) {
            $arguments += '-p:EnableStrictModeForBaselineValidation=true'
        }
        if ($baseline -ne $current) {
            # The version of the assembly follows ContractVersion, so it differs whenever that was raised.
            $arguments += '-p:NoWarn=CP0003'
        }

        dotnet @arguments | Out-Host
        if ($LASTEXITCODE -ne 0) {
            $failed += "$package $contractVersion $rule. $advice"
        }
    }
}
finally {
    if (Test-Path $output) {
        Remove-Item $output -Recurse -Force
    }
}

if ($failed) {
    throw "The contracts changed without their version:`n  $($failed -join "`n  ")`nThe lines above that start with 'error CP' say what differs."
}

Write-Host 'The contracts fit their version.'
