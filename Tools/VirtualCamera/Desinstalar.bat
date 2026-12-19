@echo off
rem Quita la camara virtual "Fondo animado". Pide permisos de administrador.
net session >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
regsvr32 /s /u "%~dp0UnityCaptureFilter64.dll"
echo Camara virtual "Fondo animado" eliminada.
timeout /t 3 >nul
