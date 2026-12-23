# Run from any working directory. Supply -GodotPath once if godot.exe isn't on PATH.
param([string]$GodotPath = $env:GODOT4_MONO, [switch]$Smoke)

$ErrorActionPreference = 'Stop'
$client = Join-Path $PSScriptRoot 'src\Transport.Client.Godot'
$cache = Join-Path $client '.godot\local-editor.txt'
if (!$GodotPath -and (Test-Path -LiteralPath $cache)) {
    $GodotPath = Get-Content -LiteralPath $cache -First 1
}
if (!$GodotPath) {
    $GodotPath = (Get-Command godot.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
}
if (!$GodotPath -or !(Test-Path -LiteralPath $GodotPath -PathType Leaf)) {
    if ($Smoke) { throw 'Supply -GodotPath with your Godot .NET executable.' }
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.OpenFileDialog
    $dialog.Title = 'Select the Godot 4.8 .NET executable'
    $dialog.Filter = 'Godot .NET|*mono*win64.exe|Executable|*.exe'
    if ($dialog.ShowDialog() -ne 'OK') { return }
    $GodotPath = $dialog.FileName
    $dialog.Dispose()
}
$GodotPath = (Resolve-Path -LiteralPath $GodotPath).Path
& dotnet build $client --disable-build-servers -m:1
if ($LASTEXITCODE -ne 0) { throw 'Build failed. The old preview was not launched.' }
Set-Content -LiteralPath $cache -Value $GodotPath -Encoding UTF8
if ($Smoke) {
    $log = & $GodotPath --headless --path $client --quit-after 10 -- --smoke | Out-String
    Write-Output $log
    if ($LASTEXITCODE -ne 0 -or $log -notmatch 'Train arrival and return True' -or
        $log -notmatch '3092 / 3163 / 3092, zoom True, reset True') { throw 'Godot smoke test failed.' }
} else {
    & $GodotPath --path $client
}
