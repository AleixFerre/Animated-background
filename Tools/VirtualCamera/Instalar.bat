@echo off
rem Registra la camara virtual "Fondo animado" (filtro DirectShow de Unity Capture, 64 bits).
rem Solo hace falta una vez. Pide permisos de administrador.
net session >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
regsvr32 /s "%~dp0UnityCaptureFilter64.dll" "/i:UnityCaptureName=Fondo animado"
if errorlevel 1 (echo No se pudo registrar la camara virtual. & pause & exit /b 1)
echo Camara virtual "Fondo animado" registrada.
timeout /t 3 >nul
