<#
.SYNOPSIS
    Builds the easy installer: a self-contained publish folder, a portable zip, and Gungun-Setup.exe.

.DESCRIPTION
    The MSIX needs a trusted certificate before Windows will install it. This script produces the
    two artifacts that do not: a setup .exe (NSIS, per-user install, desktop and Start-menu
    shortcuts, uninstaller) and a portable zip (extract, run Gungun.exe).

    Both contain the same self-contained build: the .NET runtime and the Windows App SDK travel
    inside, so a target machine needs nothing pre-installed.

.PARAMETER MakensisPath
    Path to makensis.exe. Defaults to build\nsis\nsis-3.11\makensis.exe, then PATH.

.PARAMETER SkipZip
    Skip the portable zip (the setup exe is always built).

.PARAMETER SkipPublish
    Reuse build\installer\payload instead of publishing again — handy when only the .nsi changed.

.EXAMPLE
    .\scripts\package-installer.ps1
#>
[CmdletBinding()]
param(
    [string]$MakensisPath,
    [switch]$SkipZip,
    [switch]$SkipPublish,
    [string]$Thumbprint,
    [string]$Subject = 'CN=Gungun',
    [string]$PfxPath,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Gungun\Gungun.csproj'
$publish = Join-Path $root 'Gungun\bin\publish\win-x64'
$payload = Join-Path $root 'build\installer\payload'
$dist = Join-Path $root 'dist'
$nsi = Join-Path $root 'installer\gungun.nsi'

$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version |
    Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw "Could not read <Version> from $project" }
Write-Output "building Gungun $version (self-contained publish, no certificate needed)"

if (-not $SkipPublish) {
    & dotnet publish $project -c Release -p:PublishProfile=win-x64
    if ($LASTEXITCODE -ne 0) { throw "publish failed with $LASTEXITCODE" }
    if (-not (Test-Path (Join-Path $publish 'Gungun.exe'))) {
        throw "Publish did not produce Gungun.exe under $publish"
    }

    # Stage a clean copy: the publish folder can hold leftovers from earlier configurations.
    if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $payload | Out-Null
    Copy-Item "$publish\*" $payload -Recurse -Force
}
elseif (-not (Test-Path (Join-Path $payload 'Gungun.exe'))) {
    throw "-SkipPublish was used but $payload has no Gungun.exe"
}

$publishBytes = (Get-ChildItem $payload -Recurse -File | Measure-Object -Property Length -Sum).Sum
Write-Output ("payload   : {0:N1} MB in {1} files" -f ($publishBytes / 1MB), (Get-ChildItem $payload -Recurse -File).Count)

New-Item -ItemType Directory -Force -Path $dist | Out-Null

if (-not $SkipZip) {
    $zip = Join-Path $dist "Gungun-$version-win-x64.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path "$payload\*" -DestinationPath $zip -CompressionLevel Optimal

    # Checksum sidecar, written the same way as the installer's: LF and UTF-8 with no BOM so
    # `sha256sum -c` reads the file name without a trailing carriage return.
    $zipHash = (Get-FileHash $zip -Algorithm SHA256).Hash
    $zipSidecar = "$zip.sha256"
    [IO.File]::WriteAllText($zipSidecar, ("{0}  {1}`n" -f $zipHash, (Split-Path $zip -Leaf)), [Text.UTF8Encoding]::new($false))

    # Version-less alias, for the same reason the setup exe has one: the site links to
    # `releases/latest/download/Gungun-Portable.zip` so every release keeps the same URL.
    $portableAlias = Join-Path $dist 'Gungun-Portable.zip'
    Copy-Item $zip $portableAlias -Force
    $portableAliasHash = (Get-FileHash $portableAlias -Algorithm SHA256).Hash
    if ($portableAliasHash -ne $zipHash) {
        throw "The version-less portable alias does not match $zip ($portableAliasHash vs $zipHash)."
    }
    $portableAliasSidecar = "$portableAlias.sha256"
    [IO.File]::WriteAllText($portableAliasSidecar, ("{0}  {1}`n" -f $portableAliasHash, (Split-Path $portableAlias -Leaf)), [Text.UTF8Encoding]::new($false))

    Write-Output ("portable  : {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
    Write-Output ("alias     : {0}" -f $portableAlias)
}

if (-not $MakensisPath) {
    $candidates = @(
        (Join-Path $root 'build\nsis\nsis-3.11\makensis.exe'),
        (Join-Path $root 'build\nsis-3.11\makensis.exe'),
        (Join-Path $root 'build\nsis\makensis.exe')
    )
    $MakensisPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $MakensisPath) {
        $onPath = Get-Command makensis.exe -ErrorAction SilentlyContinue
        if ($onPath) { $MakensisPath = $onPath.Source }
    }
}
if (-not $MakensisPath -or -not (Test-Path $MakensisPath)) {
    throw 'makensis.exe not found. Download the NSIS zip into build\nsis, or pass -MakensisPath.'
}

& $MakensisPath `
    "/DAPP_VERSION=$version" `
    "/DAPP_SOURCE=$payload" `
    "/DOUT_DIR=$dist" `
    "/DICON_FILE=$(Join-Path $root 'Gungun\Assets\gungun.ico')" `
    $nsi
if ($LASTEXITCODE -ne 0) { throw "makensis failed with $LASTEXITCODE" }

$setup = Join-Path $dist "Gungun-Setup-$version.exe"
if (-not (Test-Path $setup)) { throw "Expected $setup to exist" }

# The updater downloads `<installer>.sha256` beside the release asset and deletes a file that does
# not match it, so the checksum has to be an artifact, not a line of console output. It is written
# with the installer's own name in the line so a combined SHA256SUMS file would still parse.
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
$sidecar = "$setup.sha256"
# Written as LF, not CRLF: `Set-Content -Encoding ascii` ends the line with \r\n, which makes GNU
# `sha256sum -c` read the file name with a trailing carriage return and fail to open it. The app's
# own parser trims, so it never noticed; anyone verifying by hand did.
[IO.File]::WriteAllText($sidecar, ("{0}  {1}`n" -f $hash, (Split-Path $setup -Leaf)), [Text.UTF8Encoding]::new($false))

# The site, the release notes and the download redirect all point at the version-less alias
# `releases/latest/download/Gungun-Setup.exe`. If the packaging step forgets to refresh it, `latest`
# keeps serving the previous release's bytes under this version's number — and nothing downstream
# can tell, because the versioned file is correct. So the alias is built here, checked against the
# versioned installer, and given its own sidecar.
$alias = Join-Path $dist 'Gungun-Setup.exe'
Copy-Item $setup $alias -Force

$aliasHash = (Get-FileHash $alias -Algorithm SHA256).Hash
if ($aliasHash -ne $hash) {
    throw "The version-less alias does not match $setup ($aliasHash vs $hash)."
}

$aliasSidecar = "$alias.sha256"
[IO.File]::WriteAllText($aliasSidecar, ("{0}  {1}`n" -f $aliasHash, (Split-Path $alias -Leaf)), [Text.UTF8Encoding]::new($false))

# ---- Authenticode signing of the setup exe ---------------------------------------------
# The MSIX is signed, but the .exe people actually download was not. Signing it reduces
# SmartScreen warnings and shows a publisher name instead of "Unknown publisher".
# Signing is optional: if no certificate can be found (and none was given), the installer
# is left unsigned and the build still succeeds, matching the previous behaviour.
$signerThumbprint = $null
$shouldSign = $false
if ($Thumbprint -or $PfxPath) {
    $shouldSign = $true
}
else {
    $cert = Get-ChildItem Cert:\CurrentUser\My -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $Subject -and $_.HasPrivateKey } |
        Select-Object -First 1
    if ($cert) { $shouldSign = $true }
}

if ($shouldSign) {
    $signtool = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') `
            -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $signtool) {
        $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    }
    if (-not $signtool) { throw 'signtool.exe not found; install the Windows SDK or restore the project first' }

    $signArgs = @('sign', '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
    if ($Thumbprint) {
        $signArgs += @('/sha1', $Thumbprint, '/s', 'My')
        $signerThumbprint = $Thumbprint
    }
    elseif ($PfxPath) {
        $pfxFile = (Resolve-Path $PfxPath).Path
        $signArgs += @('/f', $pfxFile)
        $pfxPassword = if ($env:GUNGUN_PFX_PASSWORD) { $env:GUNGUN_PFX_PASSWORD } else { '' }
        if ($pfxPassword) { $signArgs += @('/p', $pfxPassword) }

        $pfxCert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
            $pfxFile,
            (ConvertTo-SecureString $pfxPassword -AsPlainText -Force),
            [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
        $signerThumbprint = $pfxCert.Thumbprint
    }
    else {
        $cert = Get-ChildItem Cert:\CurrentUser\My |
            Where-Object { $_.Subject -eq $Subject -and $_.HasPrivateKey } |
            Select-Object -First 1
        if (-not $cert) { throw "No certificate '$Subject' in Cert:\CurrentUser\My. Create one, or pass -PfxPath." }
        $signArgs += @('/sha1', $cert.Thumbprint, '/s', 'My')
        $signerThumbprint = $cert.Thumbprint
    }

    foreach ($file in @($setup, $alias)) {
        & $signtool.FullName @signArgs $file
        if ($LASTEXITCODE -ne 0) { throw "signtool failed for $file with $LASTEXITCODE" }

        $sig = Get-AuthenticodeSignature $file
        if (-not $sig.SignerCertificate) { throw "$file carries no Authenticode signature" }
        if ($sig.SignerCertificate.Thumbprint -ne $signerThumbprint) {
            throw "$file signed by $($sig.SignerCertificate.Thumbprint), expected $signerThumbprint"
        }
        Write-Output ("signed     : {0} ({1})" -f (Split-Path $file -Leaf), $sig.SignerCertificate.Subject)
    }

    # Re-hash after signing: the signature changes the file bytes.
    $hash = (Get-FileHash $setup -Algorithm SHA256).Hash
    [IO.File]::WriteAllText($sidecar, ("{0}  {1}`n" -f $hash, (Split-Path $setup -Leaf)), [Text.UTF8Encoding]::new($false))

    $aliasHash = (Get-FileHash $alias -Algorithm SHA256).Hash
    [IO.File]::WriteAllText($aliasSidecar, ("{0}  {1}`n" -f $aliasHash, (Split-Path $alias -Leaf)), [Text.UTF8Encoding]::new($false))
}
else {
    Write-Output 'signing   : skipped (no code-signing certificate found)'
}

Write-Output ''
Write-Output ("setup     : {0}" -f $setup)
Write-Output ("size      : {0:N1} MB" -f ((Get-Item $setup).Length / 1MB))
Write-Output ("sha256    : {0}" -f $hash)
Write-Output ("checksum  : {0}" -f $sidecar)
Write-Output ("alias     : {0}" -f $alias)
Write-Output ("checksum  : {0}" -f $aliasSidecar)
Write-Output ''
Write-Output "Installs per user to %LOCALAPPDATA%\Programs\Gungun — no administrator rights."
