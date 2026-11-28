$ErrorActionPreference='Stop'
$pluginProject=$PSScriptRoot
$skillDirectory=Join-Path $pluginProject 'plugins/dots-body/skills/dots-body'
$helperDirectory=Join-Path $skillDirectory 'bin'
New-Item -ItemType Directory -Force $helperDirectory | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /target:exe /platform:x64 /optimize+ "/out:$helperDirectory/DotsBody.Helper.exe" /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll (Join-Path $pluginProject 'src/Helper.cs')
if($LASTEXITCODE -ne 0){throw 'Helper build failed.'}
$assetDirectory=Join-Path $pluginProject 'plugins/dots-body/assets'
New-Item -ItemType Directory -Force $assetDirectory | Out-Null
Copy-Item -LiteralPath (Join-Path $pluginProject '../dots-screen/assets/dots-screen.png') -Destination (Join-Path $assetDirectory 'dots-body.png') -Force
$packageDirectory=Join-Path $pluginProject 'dist/marketplace'
New-Item -ItemType Directory -Force $packageDirectory | Out-Null
foreach($folder in @('.agents','plugins')){Copy-Item -LiteralPath (Join-Path $pluginProject $folder) -Destination $packageDirectory -Recurse -Force}
foreach($file in @('Install-Plugin.ps1','README.md')){Copy-Item -LiteralPath (Join-Path $pluginProject $file) -Destination $packageDirectory -Force}
$releaseDirectory=Join-Path $pluginProject 'release'
New-Item -ItemType Directory -Force $releaseDirectory | Out-Null
$packageEntries=Get-ChildItem -LiteralPath $packageDirectory -Force | Select-Object -ExpandProperty FullName
Compress-Archive -LiteralPath $packageEntries -DestinationPath (Join-Path $releaseDirectory 'DotsBody-Plugin-0.1.24.zip') -Force
Write-Output $packageDirectory
