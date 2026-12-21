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
; .matte scene files open with Matte Studio (see [Registry]): Explorer refreshes their icon and handler.
ChangesAssociations=yes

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

[Registry]
; .matte scenes (the Workshop's downloads and the editor's exports) open with Matte Studio, which imports them into
; "My scenes" (Assets/Shared/Scripts/OpenedFiles.cs). HKA: HKLM, as the install is per machine. The uninstaller
; removes the file type, and the extension's default value with it.
Root: HKA; Subkey: "Software\Classes\.matte"; ValueType: string; ValueName: ""; ValueData: "MatteStudio.Scene"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.matte\OpenWithProgids"; ValueType: string; ValueName: "MatteStudio.Scene"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\MatteStudio.Scene"; ValueType: string; ValueName: ""; ValueData: "Matte Studio scene"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\MatteStudio.Scene\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\MatteStudio.Scene\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
; mattestudio:// links: "Open in Matte Studio" on the Workshop admin page. The app only accepts preview links of its
; own API (OpenedFiles.PreviewTicket) and imports them like a file.
Root: HKA; Subkey: "Software\Classes\mattestudio"; ValueType: string; ValueName: ""; ValueData: "URL:Matte Studio"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\mattestudio"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\mattestudio\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\mattestudio\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""

[Run]
; Register the virtual camera. This is not Inno's "regserver" flag on purpose: the camera takes its
; name from "/i:UnityCaptureName=..." on regsvr32's command line, and "regserver" would register it
; as "Unity Video Capture". In 64-bit mode {sys} is the 64-bit System32, so this is the 64-bit regsvr32.
Filename: "{sys}\regsvr32.exe"; Parameters: "/s ""{#CameraDll}"" ""/i:UnityCaptureName={#CameraName}"""; StatusMsg: "Registering the ""{#CameraName}"" virtual camera..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Unregister the camera before its DLL is deleted.
Filename: "{sys}\regsvr32.exe"; Parameters: "/s /u ""{#CameraDll}"""; RunOnceId: "UnregisterCamera"; Flags: runhidden waituntilterminated
