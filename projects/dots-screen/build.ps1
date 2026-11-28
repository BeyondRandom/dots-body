$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
& (Join-Path $projectRoot 'build-assets.ps1')
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) { throw 'The Windows .NET Framework C# compiler is required.' }
$outputDirectory = Join-Path $projectRoot 'dist'
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
& node (Join-Path $projectRoot '../dots-net/scripts/export-tools.js') (Join-Path $outputDirectory 'dots-net-tools.json')
if ($LASTEXITCODE -ne 0) { throw 'Browser schema export failed.' }
$sources = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$metadataPath = Get-ChildItem 'C:/Program Files (x86)/Windows Kits/10/UnionMetadata' -Filter Windows.winmd -Recurse | Where-Object { $_.Directory.Name -match '^10\.' } | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
if (-not $metadataPath) { throw 'Windows SDK metadata (Windows.winmd) is needed to build local OCR.' }
$frameworkPath = Split-Path $compilerPath
$ocrReferences = @("/r:$metadataPath", "/r:$frameworkPath/System.Runtime.WindowsRuntime.dll", "/r:$frameworkPath/System.Runtime.dll", "/r:$frameworkPath/System.Collections.dll", "/r:$frameworkPath/System.ObjectModel.dll")
$changelog = Join-Path $projectRoot 'CHANGELOG.md'
$releaseVersion = Select-String -LiteralPath (Join-Path $projectRoot 'src/ReleaseNotes.cs') -Pattern 'const string Version = "(\d+\.\d+\.\d+)";' | Select-Object -First 1
$latestRelease = Select-String -LiteralPath $changelog -Pattern '^## (\d+\.\d+\.\d+)\b' | Select-Object -First 1
if (-not $releaseVersion -or -not $latestRelease -or $releaseVersion.Matches[0].Groups[1].Value -ne $latestRelease.Matches[0].Groups[1].Value) {
    throw 'Add a changelog entry for the current release before building Dots Body.'
}
$changelogResource = "/resource:$changelog,DotsBody.Changelog.md"
& $compilerPath /nologo /target:winexe /main:DotsScreen.Program /platform:x64 /optimize+ "/resource:$projectRoot/benchmark/order.html,DotsBenchmark.Order.html" "/resource:$projectRoot/assets/recipes.json,DotsScreen.Recipes.json" $changelogResource "/win32icon:$projectRoot/assets/dots-screen.ico" "/out:$outputDirectory/DotsScreen.exe" "/win32manifest:$projectRoot/app.manifest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll $ocrReferences $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
& $compilerPath /nologo /target:exe /main:DotsScreen.McpEntry /platform:x64 /optimize+ "/resource:$projectRoot/benchmark/order.html,DotsBenchmark.Order.html" "/resource:$projectRoot/assets/recipes.json,DotsScreen.Recipes.json" $changelogResource "/out:$outputDirectory/DotsScreen.Mcp.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll $ocrReferences $sources
if ($LASTEXITCODE -ne 0) { throw 'MCP build failed.' }
& $compilerPath /nologo /target:winexe /main:DotsScreen.SetupEntry /platform:x64 /optimize+ "/resource:$projectRoot/benchmark/order.html,DotsBenchmark.Order.html" "/win32icon:$projectRoot/assets/dots-screen.ico" "/out:$outputDirectory/DotsScreen.SetupTools.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll $ocrReferences $sources
if ($LASTEXITCODE -ne 0) { throw 'Setup tools build failed.' }
Write-Output "Built $outputDirectory/DotsScreen.exe"
