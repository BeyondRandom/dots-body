param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version,
    [string]$InstallerDirectory,
    [switch]$IncludeBrowser,
    [switch]$SkipCodexRegistration,
    [switch]$StartAtSignIn
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'Dots Body requires 64-bit Windows.'
}
if ($Version -and $InstallerDirectory) { throw 'Use -Version or -InstallerDirectory separately.' }

$files = @('DotsBody-Setup.exe')
if ($IncludeBrowser) { $files += 'DotsNet-Setup.exe' }
$required = @('SHA256SUMS.txt') + $files
if ($InstallerDirectory) {
    $source = (Resolve-Path -LiteralPath $InstallerDirectory).Path
} else {
    $source = Join-Path ([IO.Path]::GetTempPath()) ('dots-body-release-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $source | Out-Null
    $releaseApi = 'https://api.github.com/repos/BeyondRandom/dots-body/releases'
    $releaseUrl = if ($Version) { "$releaseApi/tags/$Version" } else { "$releaseApi/latest" }
    $release = Invoke-RestMethod -Uri $releaseUrl -Headers @{ Accept = 'application/vnd.github+json' }
    $assetRoot = "https://github.com/BeyondRandom/dots-body/releases/download/$($release.tag_name)/"
    foreach ($name in $required) {
        $asset = $release.assets | Where-Object { $_.name -ceq $name } | Select-Object -First 1
        if (-not $asset -or $asset.browser_download_url -cne "$assetRoot$name") {
            throw "Release asset is missing or has an unexpected URL: $name"
        }
        Invoke-WebRequest -UseBasicParsing -Uri $asset.browser_download_url -OutFile (Join-Path $source $name)
    }
}

# Verify all requested installers before launching any of them.
$manifest = Get-Content -LiteralPath (Join-Path $source 'SHA256SUMS.txt')
foreach ($name in $files) {
    $pattern = '^([0-9a-fA-F]{64})  ' + [regex]::Escape($name) + '$'
    $entries = @($manifest | Where-Object { $_ -match $pattern })
    if ($entries.Count -ne 1) { throw "Missing or ambiguous SHA-256 entry for $name." }
    $expected = [regex]::Match($entries[0], $pattern).Groups[1].Value
    $actual = (Get-FileHash -LiteralPath (Join-Path $source $name) -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "SHA-256 verification failed for $name." }
}

$tasks = @()
if (-not $SkipCodexRegistration) { $tasks += 'connector','plugin' }
if ($StartAtSignIn) { $tasks += 'startup' }
$common = '/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
foreach ($name in $files) {
    $arguments = $common
    if ($name -eq 'DotsBody-Setup.exe') { $arguments += (' /TASKS="' + ($tasks -join ',') + '"') }
    $process = Start-Process -FilePath (Join-Path $source $name) -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if ($process.ExitCode -ne 0) { throw "$name exited with code $($process.ExitCode)." }
}

$body = Join-Path $env:USERPROFILE 'Applications/DotsScreen'
if (Test-Path -LiteralPath (Join-Path $body 'DotsScreen.exe')) {
    Write-Output "Dots Body installed in $body"
} else {
    Write-Output 'Dots Body installed. Check the installation directory if you selected a custom path.'
}
if (-not $SkipCodexRegistration) {
    foreach ($registration in @(
        @{ Path = 'connector-status.json'; Key = 'connected' },
        @{ Path = 'plugin/plugin-status.json'; Key = 'installed' }
    )) {
        $file = Join-Path $body $registration.Path
        $state = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw | ConvertFrom-Json }
        if (-not $state -or -not $state.($registration.Key)) {
            Write-Warning "Codex setup needs attention. See $file or the manual setup in README.md."
        }
    }
}
Write-Output 'Open Dots Body, then refresh MCP servers or start a new local Codex chat.'
