@echo off
setlocal
rem Fondo animado: NVIDIA Broadcast (recorte de la webcam) + Unity (escena + persona), que sale
rem como la camara "Fondo animado". Elige esa camara en Teams. Lanza solo lo que no este abierto.
rem La camara virtual se registra una vez con Tools\VirtualCamera\Instalar.bat.

set "APP=%~dp0Builds\AnimatedBackground\AnimatedBackground.exe"
set "BROADCAST=C:\Program Files\NVIDIA Corporation\NVIDIA Broadcast\NVIDIA Broadcast.exe"

if not exist "%APP%" (
  echo No encuentro "%APP%". Compila el proyecto en Unity primero.
  pause
  exit /b 1
)

rem 1. NVIDIA Broadcast: recorta la webcam y la expone como "Camera (NVIDIA Broadcast)".
tasklist /fi "imagename eq NVIDIA Broadcast.exe" | find /i "NVIDIA Broadcast.exe" >nul
if errorlevel 1 (
  start "" /min "%BROADCAST%"
  rem Da tiempo a que la camara de Broadcast este lista antes de que Unity la abra.
  timeout /t 5 /nobreak >nul
)

rem 2. Fondo de Unity, minimizado: compone a la persona y la envia a la camara "Fondo animado".
tasklist /fi "imagename eq AnimatedBackground.exe" | find /i "AnimatedBackground.exe" >nul
if errorlevel 1 start "" /min "%APP%"

endlocal
