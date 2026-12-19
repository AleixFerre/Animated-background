@echo off
setlocal
rem Fondo animado: Unity (Spout) + NVIDIA Broadcast (recorte) + OBS (camara virtual).
rem Lanza solo lo que no este ya abierto.

set "APP=%~dp0Builds\AnimatedBackground\AnimatedBackground.exe"
set "BROADCAST=C:\Program Files\NVIDIA Corporation\NVIDIA Broadcast\NVIDIA Broadcast.exe"
set "OBSDIR=C:\Program Files\obs-studio\bin\64bit"

if not exist "%APP%" (
  echo No encuentro "%APP%". Compila el proyecto en Unity primero.
  pause
  exit /b 1
)

rem 1. Fondo de Unity, minimizado. Emite por Spout como "UnityBackground".
tasklist /fi "imagename eq AnimatedBackground.exe" | find /i "AnimatedBackground.exe" >nul
if errorlevel 1 start "" /min "%APP%"

rem 2. NVIDIA Broadcast: recorta la webcam y la expone como "Camera (NVIDIA Broadcast)".
tasklist /fi "imagename eq NVIDIA Broadcast.exe" | find /i "NVIDIA Broadcast.exe" >nul
if errorlevel 1 start "" /min "%BROADCAST%"

rem Da tiempo a que Spout y la camara de Broadcast esten listos antes de abrir OBS.
timeout /t 5 /nobreak >nul

rem 3. OBS en la bandeja, con la escena "Fondo animado" y la camara virtual encendida.
tasklist /fi "imagename eq obs64.exe" | find /i "obs64.exe" >nul
if errorlevel 1 (
  pushd "%OBSDIR%"
  start "" obs64.exe --startvirtualcam --minimize-to-tray --scene "Fondo animado" --disable-shutdown-check
  popd
) else (
  echo OBS ya estaba abierto: comprueba que la camara virtual esta encendida.
  timeout /t 5 >nul
)

endlocal
