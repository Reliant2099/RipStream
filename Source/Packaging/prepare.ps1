# Local Windows + browser candidates only. No restore, signing, upload or feed edits.
[CmdletBinding()]
param([string]$Python, [switch]$Player, [switch]$BrowserQA, [switch]$Upgrade)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$source = Join-Path $root 'Source'
$win = Join-Path $source 'Windows'
$tools = Join-Path $root 'Apps\Windows\tools'
$out = Join-Path $root ('dist\local\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$bin = Join-Path $out 'bin'
$pythonArgs = @('-B')
if (!$Python) { $Python = 'py'; $pythonArgs = @('-3.12','-B') }

function Invoke-RipStreamStep {
    param($Command, [string[]]$Arguments)
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Failed $Command $Arguments" }
}

New-Item -Path $out -ItemType Directory | Out-Null
Write-Host "Local candidate folder $out"
$kit = Join-Path $PSScriptRoot 'windows_kit.py'
Invoke-RipStreamStep $Python ($pythonArgs + @($kit, $out))
Invoke-RipStreamStep node @("$source\Browser\tests\links.cjs")
Invoke-RipStreamStep $Python ($pythonArgs + @("$source\Browser\package.py",'--output',$out,'--submissions'))
Invoke-RipStreamStep $Python ($pythonArgs + @("$source\Manual\build.py","$out\RipStream User Manual.html"))
$options = @()
if ($BrowserQA) {
    Invoke-RipStreamStep node @("$source\Browser\tests\popup.cjs")
    if ($env:RIPSTREAM_TEST_BRAVE) { Invoke-RipStreamStep node @("$source\Browser\tests\brave-load.cjs") }
    Invoke-RipStreamStep node @("$source\Manual\qa.cjs","$out\RipStream User Manual.html",$out)
    $options += '--pdf'
}
& "$win\tests\test.ps1" -ToolsPath $tools
& "$win\build.ps1" -Destination $bin -BuildDir "$out\obj"
if ($Player) {
    & "$win\Build-WatchPlayer.ps1" -Offline -Destination $bin
    $options += '--player'
}
$version = [Reflection.AssemblyName]::GetAssemblyName("$bin\RipStream.exe").Version.ToString(3)
Invoke-RipStreamStep $Python ($pythonArgs + @($kit,$out,'--version',$version) + $options)
& "$win\tests\ui.ps1" -AppPath "$out\installed\RipStream\RipStream.exe"
$lines = Get-ChildItem -LiteralPath $out -File -Filter '*.zip' | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
}
# Written only after the extracted app passes.
$lines | Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Encoding ASCII
if ($Upgrade) {
    Invoke-RipStreamStep $Python ($pythonArgs + @("$PSScriptRoot\upgrade_kit.py", $out))
    Invoke-RipStreamStep $Python ($pythonArgs + @("$PSScriptRoot\test_upgrade_kit.py", $out))
}
Write-Host "Local verification complete. No files published. $out"
