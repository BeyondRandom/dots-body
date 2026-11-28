param([string]$InnoCompiler, [switch]$BodyOnly)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
if (-not $InnoCompiler) { $InnoCompiler = & (Join-Path $PSScriptRoot 'find-inno.ps1') }
$dist = Join-Path $repo 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null

& (Join-Path $repo 'projects/dots-screen/build-installer.ps1') -InnoCompiler $InnoCompiler
$files = @('DotsBody-Setup.exe')
Copy-Item -LiteralPath (Join-Path $repo 'projects/dots-screen/release/DotsBody-Setup.exe') -Destination $dist -Force

if (-not $BodyOnly) {
    Push-Location (Join-Path $repo 'projects/dots-net')
    try {
        & npm ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw 'Dots Net dependency installation failed.' }
        & node node_modules/electron/install.js
        if ($LASTEXITCODE -ne 0) { throw 'Electron download failed.' }
        & ./scripts/package.ps1 -InnoCompiler $InnoCompiler
        Copy-Item -LiteralPath 'release/DotsNet-Setup.exe' -Destination $dist -Force
        $files += 'DotsNet-Setup.exe'
    } finally {
        Pop-Location
    }
}

$manifest = foreach ($file in $files) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $dist $file) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $file"
}
$manifest | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Release files are in $dist"
