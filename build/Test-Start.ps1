<#
.SYNOPSIS
    Checks that the built Meerkat starts, shows its windows and does what it is told.

.DESCRIPTION
    Starts the program as a user does, with the real windows, tray and shortcuts of the system, and
    drives it with the commands a second start hands to the first: "status" until Meerkat is up,
    "toggle" for the panel, "search" for the action search, and "quit". After each it asks for the
    status and compares.

    It uses the settings of whoever runs it, and it ends the Meerkat it started. So it refuses to run
    while a Meerkat is running: that one would take the commands, and "quit" with them.

.EXAMPLE
    ./build/Test-Start.ps1
    Checks the Release build of this repository.

.EXAMPLE
    ./build/Test-Start.ps1 -Executable artifacts/Meerkat.exe
#>
[CmdletBinding()]
param(
    [string]$Executable,

    # How long Meerkat may take to come up, in seconds. A build that is not published starts slowly.
    [int]$StartTimeout = 90
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Executable) {
    # The program has the ending of Windows only there.
    $name = if ($env:OS -eq 'Windows_NT') { 'Meerkat.exe' } else { 'Meerkat' }
    $Executable = Join-Path $repositoryRoot "src/Meerkat.App/bin/Release/net10.0/$name"
}
$Executable = (Resolve-Path $Executable).Path

# Starts Meerkat with a command and returns what it printed and how it ended.
function Send-Command([string]$Command) {
    $start = [System.Diagnostics.ProcessStartInfo]::new($Executable)
    $start.Arguments = $Command
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $process = [System.Diagnostics.Process]::Start($start)
    $output = $process.StandardOutput.ReadToEndAsync()
    if (-not $process.WaitForExit(30000)) {
        $process.Kill()
        throw "'$Command' did not come back."
    }

    [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $output.Result }
}

# The lines of the status as a table: "panel: open" becomes panel = open.
function Get-Status {
    $answer = Send-Command 'status'
    if ($answer.ExitCode -ne 0) {
        return $null
    }

    $status = @{}
    foreach ($line in $answer.Output -split "`n") {
        if ($line -match '^([a-z-]+): (.+)$') {
            $status[$Matches[1]] = $Matches[2].Trim()
        }
    }

    $status
}

function Assert-Status([string]$After, [hashtable]$Expected) {
    $status = Get-Status
    if (-not $status) {
        throw "After ${After}: Meerkat gave no status."
    }

    foreach ($name in $Expected.Keys) {
        if ($status[$name] -ne $Expected[$name]) {
            $all = ($status.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name): $($_.Value)" }) -join ', '
            throw "After ${After}: '$name' is '$($status[$name])', expected '$($Expected[$name])'. Status: $all"
        }
    }

    Write-Host "ok  $After"
    $status
}

function Send-Accepted([string]$Command) {
    $answer = Send-Command $Command
    if ($answer.ExitCode -ne 0) {
        throw "'$Command' ended with $($answer.ExitCode): $($answer.Output)"
    }
}

if (Get-Status) {
    throw 'A Meerkat is running. This check would send its commands to it and end it; close it first.'
}

# What Meerkat writes is kept, and shown if the check fails: it is often the only word on why.
$output = Join-Path ([System.IO.Path]::GetTempPath()) "meerkat-start-$PID.out"
$errors = Join-Path ([System.IO.Path]::GetTempPath()) "meerkat-start-$PID.err"
$meerkat = Start-Process $Executable -PassThru -RedirectStandardOutput $output -RedirectStandardError $errors
try {
    # A command that arrives while Meerkat starts waits for it, but not forever; so it is asked again.
    $deadline = [datetime]::UtcNow.AddSeconds($StartTimeout)
    while (-not ($status = Get-Status)) {
        if ($meerkat.HasExited) {
            throw "Meerkat ended while it started, with $($meerkat.ExitCode)."
        }

        if ([datetime]::UtcNow -gt $deadline) {
            throw "Meerkat was not up after $StartTimeout seconds."
        }
    }

    $status = Assert-Status 'the start' @{ visible = 'yes'; panel = 'closed'; search = 'closed'; settings = 'closed' }
    if ($status['status-bar'] -notmatch '^-?\d+,-?\d+ [1-9]\d*x[1-9]\d*$') {
        throw "The status bar has no place and size: '$($status['status-bar'])'."
    }

    if ([int]$status['widgets'] -lt 1) {
        throw 'No widget is running.'
    }

    Send-Accepted 'toggle'
    Assert-Status 'toggle' @{ panel = 'open' } | Out-Null
    Send-Accepted 'toggle'
    Assert-Status 'toggle again' @{ panel = 'closed' } | Out-Null
    Send-Accepted 'search'
    Assert-Status 'search' @{ search = 'open'; panel = 'closed' } | Out-Null

    # A second start without a command leaves the first alone.
    Send-Accepted ''
    Assert-Status 'a second start' @{ visible = 'yes' } | Out-Null

    Send-Accepted 'quit'
    if (-not $meerkat.WaitForExit(30000)) {
        throw 'Meerkat did not end on "quit".'
    }

    if ($meerkat.ExitCode -ne 0) {
        throw "Meerkat ended with $($meerkat.ExitCode)."
    }

    if (Get-Status) {
        throw 'Something still answers after "quit".'
    }

    Write-Host 'ok  quit'
}
catch {
    # What Meerkat wrote down itself says more than that it did not answer.
    # macOS keeps the logs of its apps in a folder of their own.
    $log = if ($IsMacOS) {
        Join-Path $HOME 'Library/Logs/Meerkat/error.log'
    }
    else {
        Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'Meerkat/error.log'
    }
    if (Test-Path $log) {
        Write-Host "--- $log"
        Get-Content $log -Tail 40 | Out-Host
    }

    foreach ($file in $output, $errors) {
        if ((Test-Path $file) -and (Get-Item $file).Length -gt 0) {
            Write-Host "--- what Meerkat wrote ($([System.IO.Path]::GetExtension($file).TrimStart('.'))) ---"
            Get-Content $file -Tail 60 | Out-Host
        }
    }

    throw
}
finally {
    if (-not $meerkat.HasExited) {
        $meerkat.Kill()
    }
}
