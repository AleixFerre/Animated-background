@echo off
rem Uninstall.bat: removes the "Matte Studio Camera" virtual camera registered by Install.bat.
rem If this window is not running as administrator, reopen this same file elevated (UAC prompt) and stop here.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
rem Unregister the DLL next to this file (/u: unregister, /s: no dialog).
regsvr32 /s /u "%~dp0UnityCaptureFilter64.dll"
rem Report it, then close this window after 3 seconds.
echo Virtual camera "Matte Studio Camera" removed. & timeout /t 3 >nul
