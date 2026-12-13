<#
.SYNOPSIS
    Sends the downloads of a release to VirusTotal and reports what its scanners make of them.

.DESCRIPTION
    Takes every download a user runs from a folder: the setup and the archives for Windows, the
    archives for Linux and the disk images for macOS. Each is uploaded to VirusTotal, the analysis is
    waited for, and the number of scanners that flag the file goes into a report with a link to the
    page of VirusTotal about it.

    The script fails when any scanner flags a file, or when a file could not be scanned. Which of the
    flags are false alarms is looked at by hand; see docs/contributing/releasing.md.

    The key of the API is read from the environment variable VIRUSTOTAL_API_KEY. The free API answers
    four requests a minute, so the script waits between them: seven downloads take some ten minutes.

.EXAMPLE
    gh release download v2.10.0 --pattern 'Meerkat-*' --dir downloads
    $env:VIRUSTOTAL_API_KEY = '...'
    ./build/Scan-Release.ps1 -Directory downloads -Report virustotal.md
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Directory,

    # Where the report is written, as Markdown.
    [Parameter(Mandatory)]
    [string]$Report,

    # Seconds between two requests. The free API allows four requests a minute.
    [int]$Pause = 16,

    # Minutes an analysis may take before the file counts as not scanned.
    [int]$Timeout = 20,

    # The API, for a test against something that stands in for VirusTotal.
    [string]$Api = 'https://www.virustotal.com/api/v3'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

$key = $env:VIRUSTOTAL_API_KEY
if (-not $key) {
    throw 'VIRUSTOTAL_API_KEY is not set. In the workflow it is the secret of that name of the repository.'
}

# What a user runs. The packages, the list of parts and the checksums are not programs.
$patterns = 'Meerkat-*-win-x64-setup.exe', 'Meerkat-*-win-x64*.zip', 'Meerkat-*-linux-x64*.tar.gz', 'Meerkat-*-osx-*.dmg'
$files = @(Get-ChildItem $Directory -File | Where-Object { $name = $_.Name; $patterns | Where-Object { $name -like $_ } } | Sort-Object Name)
if ($files.Count -eq 0) {
    throw "There is no download of a release in $Directory."
}

$client = [System.Net.Http.HttpClient]::new()
$client.Timeout = [TimeSpan]::FromMinutes(30)
$client.DefaultRequestHeaders.Add('x-apikey', $key)
$client.DefaultRequestHeaders.Add('accept', 'application/json')
$script:lastRequest = [datetime]::MinValue

# One request, not sooner than the pause after the one before. An answer that says "too many" is waited out.
function Send-Request([scriptblock]$Create) {
    for ($attempt = 1; ; $attempt++) {
        $wait = $script:lastRequest.AddSeconds($Pause) - [datetime]::UtcNow
        if ($wait -gt [TimeSpan]::Zero) {
            Start-Sleep -Milliseconds ([int]$wait.TotalMilliseconds)
        }

        $request = & $Create
        try {
            $response = $client.SendAsync($request).GetAwaiter().GetResult()
        }
        finally {
            $script:lastRequest = [datetime]::UtcNow
            $request.Dispose()
        }

        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if ([int]$response.StatusCode -eq 429 -and $attempt -lt 5) {
            Write-Host '    VirusTotal says there were too many requests; waiting a minute.'
            Start-Sleep -Seconds ([Math]::Max($Pause, 60))
            continue
        }

        if (-not $response.IsSuccessStatusCode) {
            throw "VirusTotal answered $([int]$response.StatusCode): $text"
        }

        return $text | ConvertFrom-Json
    }
}

function Get-Json([string]$Address) {
    Send-Request { [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, $Address) }
}

# Uploads to an address that was asked for first: the address for files of any size up to 650 MB.
function Send-File([System.IO.FileInfo]$File) {
    $address = (Get-Json "$Api/files/upload_url").data
    $stream = $File.OpenRead()
    try {
        $answer = Send-Request {
            $stream.Position = 0
            # Written out as a browser writes a form. What .NET writes by itself, the boundary in
            # quotes, the name without them and the file name a second time as "filename*",
            # VirusTotal answers with "Malformed multipart body".
            $boundary = [guid]::NewGuid().ToString('N')
            $content = [System.Net.Http.MultipartFormDataContent]::new($boundary)
            $content.Headers.Remove('Content-Type') | Out-Null
            $content.Headers.TryAddWithoutValidation('Content-Type', "multipart/form-data; boundary=$boundary") | Out-Null
            $part = [System.Net.Http.StreamContent]::new($stream)
            $part.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::new('application/octet-stream')
            $part.Headers.TryAddWithoutValidation('Content-Disposition', "form-data; name=`"file`"; filename=`"$($File.Name)`"") | Out-Null
            $content.Add($part)
            $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, $address)
            $request.Content = $content
            $request
        }
    }
    finally {
        $stream.Dispose()
    }

    $answer.data.id
}

$results = foreach ($file in $files) {
    $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $result = [pscustomobject]@{ Name = $file.Name; Hash = $hash; Flagged = $null; Scanners = 0; Error = $null }
    Write-Host "$($file.Name) ($([Math]::Round($file.Length / 1MB, 1)) MB)"
    try {
        $analysis = Send-File $file
        $deadline = [datetime]::UtcNow.AddMinutes($Timeout)
        while ($true) {
            $attributes = (Get-Json "$Api/analyses/$analysis").data.attributes
            if ($attributes.status -eq 'completed') {
                break
            }

            if ([datetime]::UtcNow -gt $deadline) {
                throw "the analysis was not done after $Timeout minutes."
            }

            Write-Host "    $($attributes.status)"
        }

        $stats = $attributes.stats
        $result.Flagged = [int]$stats.malicious + [int]$stats.suspicious
        $result.Scanners = [int]$stats.malicious + [int]$stats.suspicious + [int]$stats.undetected + [int]$stats.harmless
        Write-Host "    $($result.Flagged) of $($result.Scanners) scanners flag it."
    }
    catch {
        $result.Error = $_.Exception.Message
        Write-Host "    not scanned: $($result.Error)"
    }

    $result
}

$client.Dispose()

# A list and no table: the text of a release is also what Meerkat shows as "What's new".
$lines = @('## VirusTotal', '', 'What the scanners of [VirusTotal](https://www.virustotal.com) made of the downloads when they were scanned:', '')
foreach ($result in $results) {
    $link = "[report](https://www.virustotal.com/gui/file/$($result.Hash))"
    $lines += if ($result.Error) {
        "- ``$($result.Name)``: could not be scanned"
    }
    elseif ($result.Flagged -eq 0) {
        "- ``$($result.Name)``: none of $($result.Scanners) scanners flags it ($link)"
    }
    else {
        "- ``$($result.Name)``: **$($result.Flagged) of $($result.Scanners) scanners flag it** ($link)"
    }
}

Set-Content -LiteralPath $Report -Value $lines -Encoding utf8
Write-Host "Wrote the report to $Report."

$flagged = @($results | Where-Object { $_.Flagged -gt 0 })
$failed = @($results | Where-Object { $_.Error })
if ($flagged.Count -gt 0 -or $failed.Count -gt 0) {
    $said = @()
    if ($flagged.Count -gt 0) { $said += "Flagged: $(($flagged | ForEach-Object Name) -join ', ')." }
    if ($failed.Count -gt 0) { $said += "Not scanned: $(($failed | ForEach-Object Name) -join ', ')." }
    throw ($said -join ' ')
}
