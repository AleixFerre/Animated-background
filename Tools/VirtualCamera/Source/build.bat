@echo off
rem Compila UnityCaptureFilter64.dll (con la pantalla de espera art\idle.png incrustada) y la
rem deja en Tools\VirtualCamera. Necesita Visual Studio con las herramientas de C++.
rem Para cambiar la imagen: python art\make_idle.py art\islands.png art\idle.png
setlocal EnableDelayedExpansion
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
cd /d "%~dp0"
for /f "usebackq delims=" %%i in (`"!VSWHERE!" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS (echo No encuentro Visual Studio con C++. & exit /b 1)
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1 || exit /b 1
if not exist obj mkdir obj
rc /nologo /fo obj\UnityCaptureFilter.res UnityCaptureFilter.rc || exit /b 1
cl /nologo /O2 /GL /Gw /GS- /GR- /MT /utf-8 /W3 /wd4996 /D NDEBUG /D _WINDOWS /D _USRDLL /D Win32 /Foobj\ ^
   UnityCaptureFilter.cpp streams.cpp obj\UnityCaptureFilter.res ^
   /LD /Fe:obj\UnityCaptureFilter64.dll ^
   /link /LTCG /DEF:UnityCaptureFilter.def /OPT:REF /OPT:ICF ^
   ole32.lib oleaut32.lib uuid.lib user32.lib gdi32.lib advapi32.lib strmiids.lib winmm.lib || exit /b 1
echo Compilado: obj\UnityCaptureFilter64.dll
