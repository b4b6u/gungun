#Requires -Version 5.1
<#
.SYNOPSIS
    Validates every bundled locale against locales/en-US.json and the registry.

.DESCRIPTION
    Eight checks, any of which fails the script:

      1. registry.json parses, lists 32 locales and its default is en-US.
      2. Every registry code has a locales/<code>.json file, and no extra file sits in the folder.
      3. Every file is valid UTF-8 JSON with no BOM.
      4. Key parity with en-US.json, both directions - a missing key means a fallback nobody asked
         for, an extra key means a string no screen uses.
      5. No empty values where English has text, and the same {placeholders} on both sides.
      6. Anti-stub: at most 15% of the non-trivial strings in a translated file may be identical to
         English. (Values of five characters or fewer, and the do-not-translate terms, are exempt.)
      7. Overflow report: short English labels (<= 15 characters) whose translation runs past 26
         characters. A report, not a failure - some languages genuinely need the room - but it is
         the list to shorten.
      8. Prints the total uncompressed size of locales/.

    The script is the gate in CI and in the release checklist; it needs nothing but PowerShell.
#>
[CmdletBinding()]
param(
    [switch]$Quiet,

    # Treat the overflow report as a failure too. Off by default: a long translation is a review
    # note, not a broken build.
    [switch]$FailOnOverflow
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$locales = Join-Path $root 'locales'
$registryPath = Join-Path $locales 'registry.json'
$englishPath = Join-Path $locales 'en-US.json'

$errors = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Fail([string]$message) { $script:errors.Add($message) | Out-Null }

function Read-Locale([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)

    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        Fail "$([System.IO.Path]::GetFileName($path)) starts with a UTF-8 BOM."
    }

    $text = [System.Text.Encoding]::UTF8.GetString($bytes)

    try {
        return $text | ConvertFrom-Json
    }
    catch {
        Fail "$([System.IO.Path]::GetFileName($path)) is not valid JSON: $($_.Exception.Message)"
        return $null
    }
}

function Keys-Of($object) {
    if ($null -eq $object) { return @() }
    return @($object.PSObject.Properties | ForEach-Object { $_.Name })
}

function Placeholders([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return @() }
    return @([regex]::Matches($text, '\{([A-Za-z0-9_.]+)\}') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
}

# Terms that are the same in every language, so an identical value is not a stub.
$doNotTranslate = @('Gungun', 'GUNGUN', 'Pomodoro', 'MCP', 'JSON', 'API', 'URL', 'GitHub', 'Windows',
    'Ctrl', 'Alt', 'Shift', 'Esc', 'Dodo', 'Ko-fi', 'OK')

# ---------------------------------------------------------------- 1. registry

if (-not (Test-Path $registryPath)) {
    Fail 'locales/registry.json is missing.'
    $registry = $null
}
else {
    $registry = Read-Locale $registryPath
}

$codes = @()
if ($registry) {
    $codes = @($registry.locales | ForEach-Object { $_.code })

    if ($codes.Count -ne 32) { Fail "registry.json lists $($codes.Count) locales; 32 are expected." }
    if ($registry.defaultLocale -ne 'en-US') { Fail "registry.json defaultLocale is '$($registry.defaultLocale)'; expected 'en-US'." }

    $dupes = $codes | Group-Object | Where-Object { $_.Count -gt 1 }
    foreach ($dupe in $dupes) { Fail "registry.json lists '$($dupe.Name)' more than once." }

    # Traditional Chinese must come before Simplified, or the bare "zh" prefix wins first.
    $tw = [array]::IndexOf($codes, 'zh-TW')
    $cn = [array]::IndexOf($codes, 'zh-CN')
    if ($tw -lt 0 -or $cn -lt 0 -or $tw -gt $cn) {
        Fail 'registry.json must list zh-TW before zh-CN so Traditional prefixes match first.'
    }

    foreach ($locale in $registry.locales) {
        if ([string]::IsNullOrWhiteSpace($locale.nativeName)) { Fail "registry.json entry '$($locale.code)' has no nativeName." }
        if ($locale.direction -ne 'ltr') { Fail "registry.json entry '$($locale.code)' is not ltr; this build ships LTR only." }
        if ($null -eq $locale.fallbackPrefixes -or @($locale.fallbackPrefixes).Count -eq 0) {
            Fail "registry.json entry '$($locale.code)' has no fallbackPrefixes."
        }
    }
}

if (-not (Test-Path $englishPath)) {
    Fail 'locales/en-US.json is missing.'
    Write-Output ''
    $errors | ForEach-Object { Write-Output "FAIL  $_" }
    exit 1
}

$english = Read-Locale $englishPath
$englishKeys = Keys-Of $english
$englishSet = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($key in $englishKeys) { $englishSet.Add($key) | Out-Null }

if ($englishKeys.Count -eq 0) { Fail 'en-US.json has no keys.' }

# ---------------------------------------------------------------- 2. files

$files = @(Get-ChildItem -Path $locales -Filter '*.json' -File | Where-Object { $_.Name -ne 'registry.json' })
$onDisk = @($files | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_.Name) })

foreach ($code in $codes) {
    if ($onDisk -notcontains $code) { Fail "locales/$code.json is missing." }
}

foreach ($name in $onDisk) {
    if ($codes -notcontains $name) { Fail "locales/$name.json is not in registry.json." }
}

# ---------------------------------------------------------------- 3-7. per file

$totalBytes = ($files | Measure-Object -Property Length -Sum).Sum
$passing = 0

foreach ($code in $codes) {
    $path = Join-Path $locales "$code.json"
    if (-not (Test-Path $path)) { continue }

    $before = $errors.Count
    $data = Read-Locale $path
    if ($null -eq $data) { continue }

    $keys = Keys-Of $data
    $keySet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($key in $keys) { $keySet.Add($key) | Out-Null }

    $missing = @($englishKeys | Where-Object { -not $keySet.Contains($_) })
    $extra = @($keys | Where-Object { -not $englishSet.Contains($_) })

    if ($missing.Count -gt 0) {
        Fail "$code.json is missing $($missing.Count) key(s), first: $($missing[0..([Math]::Min(4, $missing.Count - 1))] -join ', ')"
    }

    if ($extra.Count -gt 0) {
        Fail "$code.json has $($extra.Count) key(s) en-US.json does not, first: $($extra[0..([Math]::Min(4, $extra.Count - 1))] -join ', ')"
    }

    $identical = 0
    $comparable = 0
    $empty = 0
    $placeholderMismatch = 0

    foreach ($key in $englishKeys) {
        $en = [string]$english.$key
        if (-not $keySet.Contains($key)) { continue }

        $value = [string]$data.$key

        if ([string]::IsNullOrWhiteSpace($value) -and -not [string]::IsNullOrWhiteSpace($en)) {
            $empty++
            Fail "$code.json has an empty value for '$key'."
            continue
        }

        $enPlaceholders = Placeholders $en
        $valuePlaceholders = Placeholders $value

        if (($enPlaceholders -join ',') -ne ($valuePlaceholders -join ',')) {
            $placeholderMismatch++
            Fail "$code.json placeholder mismatch in '$key': en=[$($enPlaceholders -join ', ')] $code=[$($valuePlaceholders -join ', ')]"
        }

        # Anti-stub accounting: long enough to be a real sentence fragment, and not a term that is
        # deliberately the same everywhere.
        if ($en.Length -gt 5 -and $doNotTranslate -notcontains $en.Trim()) {
            $comparable++
            if ($value -eq $en) { $identical++ }
        }

        # Overflow report.
        if ($code -ne 'en-US' -and $en.Length -le 15 -and $value.Length -gt 26) {
            $warnings.Add("$code '$key': '$en' -> '$value' ($($value.Length) chars)") | Out-Null
        }
    }

    if ($code -ne 'en-US' -and $comparable -gt 0) {
        $share = [Math]::Round(100.0 * $identical / $comparable, 1)
        if ($share -gt 15.0) {
            Fail "$code.json looks like a stub: $identical of $comparable strings ($share%) are identical to English."
        }
    }

    if ($errors.Count -eq $before) { $passing++ }

    if (-not $Quiet) {
        $state = if ($errors.Count -eq $before) { 'ok  ' } else { 'FAIL' }
        Write-Output ("{0} {1,-6} {2,4} keys  {3,6:N1} KB  identical {4,3}/{5,-3}" -f
            $state, $code, $keys.Count, ((Get-Item $path).Length / 1KB), $identical, $comparable)
    }
}

# ---------------------------------------------------------------- 8. summary

if ($warnings.Count -gt 0) {
    if (-not $Quiet) {
        Write-Output ''
        Write-Output "Overflow report ($($warnings.Count)):"
        $warnings | Select-Object -First 40 | ForEach-Object { Write-Output "  $_" }
        if ($warnings.Count -gt 40) { Write-Output "  ... $($warnings.Count - 40) more" }
    }

    if ($FailOnOverflow) { Fail "$($warnings.Count) translation(s) overflow their English label." }
}

Write-Output ''
Write-Output ("locales/ total: {0} files, {1:N0} bytes ({2:N1} KB) uncompressed" -f $files.Count, $totalBytes, ($totalBytes / 1KB))
Write-Output ("keys in en-US.json: {0}" -f $englishKeys.Count)
Write-Output ("locales passing: {0}/{1}" -f $passing, $codes.Count)

if ($errors.Count -gt 0) {
    Write-Output ''
    Write-Output "FAILED with $($errors.Count) error(s):"
    $errors | Select-Object -First 60 | ForEach-Object { Write-Output "  $_" }
    if ($errors.Count -gt 60) { Write-Output "  ... $($errors.Count - 60) more" }
    exit 1
}

Write-Output 'All locale checks passed.'
exit 0
