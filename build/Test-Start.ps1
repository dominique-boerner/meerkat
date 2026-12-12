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

    With -Plugin it also checks a plugin: the folder is copied into the "plugins" folder beside the
    program, Meerkat has to list it as loaded, and after the quit nothing new in the error log may
    name it. The copy is removed again.

.EXAMPLE
    ./build/Test-Start.ps1 -Executable artifacts/Meerkat.exe

.EXAMPLE
    ./build/Test-Start.ps1 -Plugin unpacked/Acme.Deploys
    Checks that the Release build of this repository loads the plugin in that folder.
#>
[CmdletBinding()]
param(
    [string]$Executable,

    # The folder of an unpacked plugin, named like its Id. It runs the code of whoever wrote it.
    [string]$Plugin,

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

# What Meerkat writes down about what went wrong. macOS keeps the logs of its apps in a folder of their own.
$errorLog = if ($IsMacOS) {
    Join-Path $HOME 'Library/Logs/Meerkat/error.log'
}
else {
    Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'Meerkat/error.log'
}
$errorLogLength = if (Test-Path $errorLog) { (Get-Item $errorLog).Length } else { 0 }

$installedPlugin = $null
if ($Plugin) {
    $Plugin = (Resolve-Path $Plugin).Path
    $pluginName = Split-Path $Plugin -Leaf
    $installedPlugin = Join-Path (Join-Path (Split-Path $Executable) 'plugins') $pluginName
    if (Test-Path $installedPlugin) {
        throw "There is a plugin '$pluginName' beside the program already: $installedPlugin"
    }

    New-Item -ItemType Directory -Force (Split-Path $installedPlugin) | Out-Null
    Copy-Item $Plugin $installedPlugin -Recurse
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

    if ($Plugin) {
        if (($status['plugins'] -split ', ') -notcontains $pluginName) {
            throw "Meerkat did not load the plugin '$pluginName'. Loaded: $($status['plugins']). Problems: $($status['plugin-problems'])"
        }

        Write-Host "ok  the plugin $pluginName is loaded"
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

    if ($Plugin -and (Test-Path $errorLog) -and (Get-Item $errorLog).Length -gt $errorLogLength) {
        # Only what was written during this start. Being offline is written down too, so only what
        # names the plugin counts against it.
        $stream = [System.IO.File]::OpenRead($errorLog)
        try {
            $stream.Position = $errorLogLength
            $written = [System.IO.StreamReader]::new($stream).ReadToEnd()
        }
        finally {
            $stream.Dispose()
        }

        Write-Host "--- written to $errorLog during this start"
        Write-Host $written
        if ($written.Contains($pluginName)) {
            throw "The error log names the plugin '$pluginName'."
        }
    }

    if ($Plugin) {
        Write-Host "ok  nothing in the error log names $pluginName"
    }
}
catch {
    # What Meerkat wrote down itself says more than that it did not answer.
    $log = $errorLog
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
        $meerkat.WaitForExit(10000) | Out-Null
    }

    if ($installedPlugin -and (Test-Path $installedPlugin)) {
        Remove-Item $installedPlugin -Recurse -Force
    }
}
