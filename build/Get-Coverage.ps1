<#
.SYNOPSIS
    Tells how much of the code of Meerkat the tests cover, in percent of its lines.

.DESCRIPTION
    Reads every report in the Cobertura format below a folder and counts a line as covered if any of
    them saw it run. The tests are several projects, each with a report of its own: the views are
    tested apart from the rest, and a line of a view model may be run by both.

    The reports are written by
      dotnet test <project> --settings tests/coverage.runsettings --collect "Code Coverage" --results-directory <folder>

.EXAMPLE
    ./build/Get-Coverage.ps1 -ReportDirectory coverage
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ReportDirectory
)

$ErrorActionPreference = 'Stop'

$reports = @(Get-ChildItem $ReportDirectory -Recurse -Filter *.cobertura.xml)
if ($reports.Count -eq 0) {
    # The tests pass also when the collector fails to write its report, so this is where it shows.
    throw "No coverage report was found below '$ReportDirectory'."
}

$lines = @{}
foreach ($report in $reports) {
    [xml]$xml = Get-Content $report.FullName -Raw
    foreach ($class in $xml.SelectNodes('//class')) {
        foreach ($line in $class.SelectNodes('lines/line')) {
            $key = "$($class.filename):$($line.number)"
            if ([int]$line.hits -gt 0) {
                $lines[$key] = $true
            }
            elseif (-not $lines.ContainsKey($key)) {
                $lines[$key] = $false
            }
        }
    }
}

if ($lines.Count -eq 0) {
    throw "The coverage reports below '$ReportDirectory' hold no lines."
}

$covered = @($lines.Values | Where-Object { $_ }).Count
[math]::Floor(100 * $covered / $lines.Count)
