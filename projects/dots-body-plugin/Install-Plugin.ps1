param([string]$CodexPath,[switch]$Remove)
$ErrorActionPreference='Stop'
$pluginRoot=$PSScriptRoot
trap {
    @{installed=$false;error=$_.Exception.Message;updatedUtc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pluginRoot 'plugin-status.json') -Encoding UTF8
    Write-Error $_ -ErrorAction Continue
    exit 1
}
if(-not $CodexPath){
    $command=Get-Command codex.exe -ErrorAction SilentlyContinue
    if($command){$CodexPath=$command.Source}
    else {
        $codexBin=Join-Path $env:LOCALAPPDATA 'OpenAI/Codex/bin'
        if(Test-Path -LiteralPath $codexBin){$CodexPath=Get-ChildItem -LiteralPath $codexBin -Filter codex.exe -Recurse | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1 -ExpandProperty FullName}
    }
}
if(-not $CodexPath -or -not(Test-Path -LiteralPath $CodexPath)){throw 'Codex CLI was not found. Install the desktop app, then rerun this script with -CodexPath if needed.'}
$listed = & $CodexPath plugin marketplace list --json
if($LASTEXITCODE -ne 0){throw 'Could not inspect existing marketplaces.'}
$existing = ($listed | ConvertFrom-Json).marketplaces | Where-Object name -eq 'dots-body-local'
if($existing){
    $registeredRoot=[IO.Path]::GetFullPath($existing.root).TrimEnd('\')
    $expectedRoot=[IO.Path]::GetFullPath($pluginRoot).TrimEnd('\')
    if($registeredRoot -ne $expectedRoot){throw 'dots-body-local already belongs to another folder. Its registration was preserved; remove that marketplace explicitly before migrating.'}
}
if($Remove){
    if($existing){
        & $CodexPath plugin remove 'dots-body@dots-body-local'
        if($LASTEXITCODE -ne 0){throw 'Could not remove the owned plugin.'}
        & $CodexPath plugin marketplace remove 'dots-body-local'
        if($LASTEXITCODE -ne 0){throw 'Could not remove the owned marketplace.'}
    }
    @{installed=$false;removed=$true;updatedUtc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pluginRoot 'plugin-status.json') -Encoding UTF8
    exit 0
}
& $CodexPath plugin marketplace add $pluginRoot --json
if($LASTEXITCODE -ne 0){throw 'Could not register the Dots Body marketplace.'}
& $CodexPath plugin add 'dots-body@dots-body-local' --json
if($LASTEXITCODE -ne 0){throw 'Could not install Dots Body plugin.'}
@{installed=$true;plugin='dots-body@dots-body-local';root=$pluginRoot;updatedUtc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pluginRoot 'plugin-status.json') -Encoding UTF8
Write-Output 'Dots Body plugin installed. Existing dots-body MCP was retained. Refresh/restart the desktop app for skill discovery; resident Dot discovery still requires verification.'
