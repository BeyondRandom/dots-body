param([string]$InnoCompiler)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot
& (Join-Path $PSScriptRoot 'build-assets.ps1')
$runtime=Join-Path $projectRoot 'node_modules/electron/dist'
if(-not(Test-Path -LiteralPath (Join-Path $runtime 'electron.exe'))){throw 'Run npm ci, then node node_modules/electron/install.js first.'}
$outputDirectory=Join-Path $projectRoot 'dist/DotsNet'
New-Item -ItemType Directory -Force $outputDirectory | Out-Null
Copy-Item -Path (Join-Path $runtime '*') -Destination $outputDirectory -Recurse -Force
Move-Item -LiteralPath (Join-Path $outputDirectory 'electron.exe') -Destination (Join-Path $outputDirectory 'DotsNet.exe') -Force
$appDirectory=Join-Path $outputDirectory 'resources/app'
New-Item -ItemType Directory -Force $appDirectory | Out-Null
foreach($folder in @('src','vendor','assets')){Copy-Item -LiteralPath (Join-Path $projectRoot $folder) -Destination $appDirectory -Recurse -Force}
foreach($file in @('package.json','PROVENANCE.md')){Copy-Item -LiteralPath (Join-Path $projectRoot $file) -Destination $appDirectory -Force}
if (-not $InnoCompiler) { $InnoCompiler = & (Join-Path $PSScriptRoot '../../../scripts/find-inno.ps1') }
& $InnoCompiler (Join-Path $projectRoot 'installer/DotsNet.iss')
if($LASTEXITCODE -ne 0){throw 'Dots Net installer build failed.'}
