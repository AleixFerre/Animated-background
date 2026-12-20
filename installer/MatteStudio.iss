; Matte Studio installer (Inno Setup 6).
; Do not compile this file by hand: installer\package.ps1 stages the files first and then runs
; ISCC with /DAppVersion=... /DFullVersion=... /DSourceDir=... /DOutputDir=... (locally and in GitHub Actions).

; AppVersion is numeric (X.Y.Z), as Windows expects; FullVersion may be a beta (X.Y.Z-beta.N).
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef FullVersion
  #define FullVersion AppVersion
#endif
; Staged folder with MatteStudio.exe, VirtualCamera\, LICENSES.txt and CREDITS.txt (made by package.ps1).
#ifndef SourceDir
  #define SourceDir "..\Builds\release\MatteStudio"
#endif
#ifndef OutputDir
  #define OutputDir "..\Builds\release"
#endif

#define AppName "Matte Studio"
; File names have no space: MatteStudio.exe, MatteStudio-<version>-setup.exe.
#define FileName "MatteStudio"
#define AppExe FileName + ".exe"
#define RepoUrl "https://github.com/AleixFerre/MatteStudio"
; The virtual camera: Unity Capture DirectShow filter (MIT), built from Tools\VirtualCamera\Source.
#define CameraDll "{app}\VirtualCamera\UnityCaptureFilter64.dll"
#define CameraName "Matte Studio Camera"

[Setup]
; Never change AppId: Windows uses it to recognise upgrades and the uninstaller.
AppId={{C8B8E3CA-913D-457F-97E1-2FDA5C3E8CD6}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#FullVersion}
AppPublisher=YuukoGames
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#AppVersion}
; Per machine, in Program Files\Matte Studio. Admin rights are needed anyway to register the camera.
PrivilegesRequired=admin
DefaultDirName={autopf}\{#AppName}
; Up to 1.0.0 the app was called Vivistage and lived in Program Files\Vivistage: an upgrade moves it
; to the new folder (see [InstallDelete]) instead of reusing the old one.
UsePreviousAppDir=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Wizard pages: licenses (accept), then the credits of the third-party 3D models and textures.
LicenseFile={#SourceDir}\LICENSES.txt
InfoBeforeFile={#SourceDir}\CREDITS.txt
; The setup.exe's own icon; the app, its shortcuts and the uninstall entry take theirs from the app exe.
; Made from Tools\Icon\MatteStudioIcon.svg by Tools\Icon\render_icon.py.
SetupIconFile=MatteStudio.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir={#OutputDir}
OutputBaseFilename={#FileName}-{#FullVersion}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Close a running Matte Studio before replacing its files.
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Leftovers of the old name (1.0.0): its folder and shortcuts. Same AppId, so the uninstall entry is reused.
Type: filesandordirs; Name: "{autopf}\Vivistage"
Type: files; Name: "{autoprograms}\Vivistage.lnk"
Type: files; Name: "{autodesktop}\Vivistage.lnk"

[Files]
; The app. The portable-only files (README.txt and the camera .bat files) are left out: the installer
; registers the camera itself.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "\README.txt,\VirtualCamera\*.bat,\VirtualCamera\UnityCaptureFilter64.dll"; Flags: ignoreversion recursesubdirs createallsubdirs
; The camera DLL may be in use by a video call app: then it is replaced on the next restart.
Source: "{#SourceDir}\VirtualCamera\UnityCaptureFilter64.dll"; DestDir: "{app}\VirtualCamera"; Flags: ignoreversion restartreplace uninsrestartdelete

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Register the virtual camera. This is not Inno's "regserver" flag on purpose: the camera takes its
; name from "/i:UnityCaptureName=..." on regsvr32's command line, and "regserver" would register it
; as "Unity Video Capture". In 64-bit mode {sys} is the 64-bit System32, so this is the 64-bit regsvr32.
Filename: "{sys}\regsvr32.exe"; Parameters: "/s ""{#CameraDll}"" ""/i:UnityCaptureName={#CameraName}"""; StatusMsg: "Registering the ""{#CameraName}"" virtual camera..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Unregister the camera before its DLL is deleted.
Filename: "{sys}\regsvr32.exe"; Parameters: "/s /u ""{#CameraDll}"""; RunOnceId: "UnregisterCamera"; Flags: runhidden waituntilterminated

[Code]
// Matte Studio needs NVIDIA Broadcast to cut the person out of the webcam. Warn (without blocking)
// if it is not at its standard install path.
function InitializeSetup(): Boolean;
begin
  Result := True;
  if not FileExists(ExpandConstant('{commonpf64}\NVIDIA Corporation\NVIDIA Broadcast\NVIDIA Broadcast.exe')) then
    Result := SuppressibleMsgBox(
      'Matte Studio needs NVIDIA Broadcast (NVIDIA RTX graphics card) to cut you out of your webcam, ' +
      'and it is not installed. You can get it from https://www.nvidia.com/broadcast' + #13#10#13#10 +
      'Install Matte Studio anyway?', mbConfirmation, MB_YESNO, IDYES) = IDYES;
end;
