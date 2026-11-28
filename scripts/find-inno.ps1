$command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
if ($command) { return $command.Source }

$candidates = @(
    (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 7/ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7/ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe')
)
$compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $compiler) { throw 'Install Inno Setup 7, add ISCC.exe to PATH, or pass -InnoCompiler.' }
return $compiler
