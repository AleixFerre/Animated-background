@echo off
rem Install.bat: registers the "Matte Studio Camera" virtual camera for the portable zip. The installer does this by itself.
rem If this window is not running as administrator, reopen this same file elevated (UAC prompt) and stop here.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
rem Register the DLL next to this file as a webcam named "Matte Studio Camera" (/s: no dialog); on failure, say so and stop.
regsvr32 /s "%~dp0UnityCaptureFilter64.dll" "/i:UnityCaptureName=Matte Studio Camera" || (echo Could not register the virtual camera. & pause & exit /b 1)
rem Report success, then close this window after 3 seconds.
echo Virtual camera "Matte Studio Camera" registered. & timeout /t 3 >nul
