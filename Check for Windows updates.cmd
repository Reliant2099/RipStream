@echo off
setlocal
pushd "%~dp0" || exit /b 1
powershell.exe -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File ".\Source\Windows\Get-WindowsUpdate.ps1"
if errorlevel 1 (
  echo Opening the private release page. Sign in to GitHub if prompted.
  start "" "https://github.com/Reliant2099/RipStream/releases"
)
popd
pause
