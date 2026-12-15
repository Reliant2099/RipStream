# Check the Start menu links in an isolated trial or an installed copy without opening them.
param([Parameter(Mandatory=$true)][string]$Menu, [Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference = 'Stop'
$shell = New-Object -ComObject WScript.Shell
foreach ($pair in @(@('RipStream','RipStream.exe'),
                    @('RipStream user manual','RipStream User Manual.html'),
                    @('RipStream user manual (PDF)','RipStream User Manual.pdf'))) {
    $path = Join-Path $Menu ($pair[0] + '.lnk')
    $expected = Join-Path $Destination $pair[1]
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or
        !(Test-Path -LiteralPath $expected -PathType Leaf) -or
        $shell.CreateShortcut($path).TargetPath -ne $expected) {
        throw "Missing or incorrect shortcut $path"
    }
    "PASS $($pair[0]) shortcut"
}
