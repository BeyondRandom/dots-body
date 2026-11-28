$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$out=Join-Path $project 'verification/chaining-current'
New-Item -ItemType Directory -Force $out | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework=Split-Path $compiler
$metadata=Get-ChildItem 'C:/Program Files (x86)/Windows Kits/10/UnionMetadata' -Filter Windows.winmd -Recurse | Where-Object {$_.Directory.Name -match '^10\.'} | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
$refs=@('/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',"/r:$metadata","/r:$framework/System.Runtime.WindowsRuntime.dll","/r:$framework/System.Runtime.dll","/r:$framework/System.Collections.dll","/r:$framework/System.ObjectModel.dll")
$sources=Get-ChildItem (Join-Path $project 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$resources=@("/resource:$project/benchmark/order.html,DotsBenchmark.Order.html","/resource:$project/assets/recipes.json,DotsScreen.Recipes.json","/resource:$project/CHANGELOG.md,DotsBody.Changelog.md")
foreach($test in @('AutomationChecks','ChainingChecks','RecipeChecks','TimingChecks','ActivityChecks','BenchmarkRecordingChecks','ToolkitChecks','WatcherChecks')){
 & $compiler /nologo /target:exe "/main:$test" /platform:x64 /optimize+ "/out:$out/$test.exe" $refs $resources $sources (Join-Path $PSScriptRoot "$test.cs")
 if($LASTEXITCODE -ne 0){throw "$test compile failed"}
 & (Join-Path $out "$test.exe")
 if($LASTEXITCODE -ne 0){throw "$test failed"}
}
foreach($target in @(@{Name='DotsScreen.exe';Main='DotsScreen.Program';Kind='winexe'},@{Name='DotsScreen.Mcp.exe';Main='DotsScreen.McpEntry';Kind='exe'})){
 & $compiler /nologo "/target:$($target.Kind)" "/main:$($target.Main)" /platform:x64 /optimize+ "/out:$out/$($target.Name)" $refs $resources $sources
 if($LASTEXITCODE -ne 0){throw "$($target.Name) build failed"}
}
Copy-Item -LiteralPath (Join-Path $project '../dots-body-plugin/plugins/dots-body/skills/dots-body/SKILL.md') -Destination (Join-Path $out 'SKILL.md') -Force
Copy-Item -LiteralPath (Join-Path $project '../dots-body-plugin/plugins/dots-body/skills/dots-body/references/flows.md') -Destination (Join-Path $out 'flows.md') -Force
Write-Output "Staged the tested app, MCP and guidance in $out."
