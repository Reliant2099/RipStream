# Run isolated WPF checks against the developer build, with synthetic data.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'bin\RipStream.exe'
if (!(Test-Path -LiteralPath $app -PathType Leaf)) { throw 'Build the app with .\build.ps1 first.' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$out = Join-Path $root 'obj\ui'
New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($suite in 'QueueView','HandoffView') {
    $exe = Join-Path $out "$suite.exe"
    & $csc /nologo /codepage:65001 /platform:x64 /r:System.Xaml.dll "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsBase.dll" "/out:$exe" "$PSScriptRoot\$suite.cs" "$PSScriptRoot\Guard.cs"
    if ($LASTEXITCODE) { throw "Compilation failed for $suite" }
    $fixtures = Join-Path $out $suite
    & $exe $app $fixtures
    if ($LASTEXITCODE) { throw "UI checks failed for $suite" }
}
