@echo off
setlocal
pushd "%~dp0" || exit /b 1
powershell.exe -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File ".\Source\Windows\Get-WindowsUpdate.ps1"
if errorlevel 1 (
  echo Could not verify the installer. Opening the Windows download page.
  start "" "https://reliant2099.github.io/RipStream-Site/#windows"
)
popd
pause
