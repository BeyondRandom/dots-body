param([switch]$Silent)
$ErrorActionPreference = 'Stop'
if ($Silent) {
    & (Join-Path $PSScriptRoot '../../install-windows.ps1') -InstallerDirectory (Join-Path $PSScriptRoot '../../dist')
} else {
    $installer = Join-Path $PSScriptRoot 'release/DotsBody-Setup.exe'
    if (-not (Test-Path -LiteralPath $installer)) { throw 'Build the native installer with build-installer.ps1 first.' }
    $process = Start-Process -FilePath $installer -ArgumentList '/NORESTART' -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Setup exited with code $($process.ExitCode)." }
}
