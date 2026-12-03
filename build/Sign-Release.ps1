<#
.SYNOPSIS
    Signs the checksum file of a release, which the updater of Meerkat verifies.

.DESCRIPTION
    Writes SHA256SUMS.txt.sig next to SHA256SUMS.txt, signed with the private key in the environment
    variable UPDATE_SIGNING_KEY (PEM). The signature is checked against the public keys built into
    this version before it is kept.

    Without a private key nothing is signed, which is only accepted while no public key is built in:
    a version that carries one installs signed releases only. See docs/signing-updates.md.

.EXAMPLE
    ./build/Sign-Release.ps1
#>
[CmdletBinding()]
param(
    [string]$ArtifactsDirectory,

    [string]$PublicKeysFile
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $ArtifactsDirectory) {
    $ArtifactsDirectory = Join-Path $repositoryRoot 'artifacts'
}
if (-not $PublicKeysFile) {
    $PublicKeysFile = Join-Path $repositoryRoot 'src/Meerkat.App/Updates/update-signing-keys.pem'
}

$publicKeys = @([regex]::Matches(
    (Get-Content -LiteralPath $PublicKeysFile -Raw),
    '-----BEGIN PUBLIC KEY-----[A-Za-z0-9+/=\s]+-----END PUBLIC KEY-----') | ForEach-Object Value)

if (-not $env:UPDATE_SIGNING_KEY) {
    if ($publicKeys.Count -gt 0) {
        throw 'This version only installs signed updates, but UPDATE_SIGNING_KEY is not set.'
    }

    Write-Host 'Signing is not set up; the release is not signed.'
    return
}

$checksumsFile = (Resolve-Path (Join-Path $ArtifactsDirectory 'SHA256SUMS.txt')).Path
$content = [System.IO.File]::ReadAllBytes($checksumsFile)
$hashAlgorithm = [System.Security.Cryptography.HashAlgorithmName]::SHA256
$format = [System.Security.Cryptography.DSASignatureFormat]::Rfc3279DerSequence

$key = [System.Security.Cryptography.ECDsa]::Create()
try {
    $key.ImportFromPem($env:UPDATE_SIGNING_KEY)
}
catch {
    # Without the original message, which must not end up in a log with parts of the key.
    throw 'UPDATE_SIGNING_KEY is not an unencrypted EC private key in PEM format.'
}
$signature = $key.SignData($content, $hashAlgorithm, $format)

if ($publicKeys.Count -eq 0) {
    Write-Warning 'No public key is built into this version yet, so nothing verifies the signature.'
}
else {
    $verified = $publicKeys | Where-Object {
        $publicKey = [System.Security.Cryptography.ECDsa]::Create()
        $publicKey.ImportFromPem($_)
        $publicKey.VerifyData($content, $signature, $hashAlgorithm, $format)
    }
    if (-not $verified) {
        throw 'UPDATE_SIGNING_KEY does not belong to any public key built into this version.'
    }
}

[System.IO.File]::WriteAllBytes("$checksumsFile.sig", $signature)
Write-Host "Created $checksumsFile.sig"
