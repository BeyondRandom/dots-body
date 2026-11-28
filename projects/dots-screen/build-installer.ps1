param([string]$InnoCompiler)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
& (Join-Path $PSScriptRoot '../dots-body-plugin/build.ps1')
if (-not $InnoCompiler) {
    $InnoCompiler = & (Join-Path $PSScriptRoot '../../scripts/find-inno.ps1')
}
if (-not $InnoCompiler) {throw 'Inno Setup compiler not found. Supply -InnoCompiler with ISCC.exe.'}
& $InnoCompiler (Join-Path $PSScriptRoot 'installer/DotsScreen.iss')
if ($LASTEXITCODE -ne 0) {throw 'Installer build failed.'}
Write-Output (Join-Path $PSScriptRoot 'release/DotsBody-Setup.exe')
