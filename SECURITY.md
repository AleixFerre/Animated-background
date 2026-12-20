# Security

## Reporting a problem

Please report security issues privately through GitHub:
**Security > Report a vulnerability** on this repository (private vulnerability reporting).
Don't open a public issue for them. Include what you found, how to reproduce it and the Matte Studio
version. You'll get an answer as soon as possible; fixes ship as a new release.

Only the latest release is supported.

## What Matte Studio does on your system

### Installs

- **Virtual camera**: registers `UnityCaptureFilter64.dll` (a DirectShow filter from
  [Unity Capture](https://github.com/schellingb/UnityCapture), MIT) with `regsvr32` as a webcam named
  "Matte Studio Camera". This writes COM registration entries and needs administrator rights once.
  The installer does it for you; in the portable zip it's `VirtualCamera\Install.bat`.
  Uninstalling (or `VirtualCamera\Uninstall.bat`) unregisters it.
- The app files, in the install folder you choose (or wherever you unzip the portable version).

### While running

| What | Where |
|---|---|
| Reads video | Only from "Camera (NVIDIA Broadcast)", NVIDIA Broadcast's output. Frames stay in memory. |
| Sends video | Only to the "Matte Studio Camera" virtual camera, through local shared memory, while an app has it open. |
| Network | Only HTTP to `127.0.0.1:18100`, NVIDIA Broadcast's local server: lists cameras, sets the one you pick, and sets Background Replacement to a green image. Nothing goes to the internet. |
| Starts | NVIDIA Broadcast, if it is installed and not already running. |
| Writes files | Only Unity's `Player.log`, in `%USERPROFILE%\AppData\LocalLow\YuukoGames\Matte Studio`. The green image for NVIDIA Broadcast ships with the app (`MatteStudio_Data\StreamingAssets\green-screen.png`). |
| Settings | Last scene and camera choice, in Unity's PlayerPrefs (`HKEY_CURRENT_USER\Software\YuukoGames\Matte Studio`). |

No accounts, no ads, no update checks and no analytics code. You can check all of this in the source:
network calls are in `Assets/Shared/Scripts/BroadcastCameras.cs` and `BroadcastGreenScreen.cs`.

### The Unity engine

Unity Analytics, Cloud Diagnostics (crash reporting) and Performance Reporting are disabled in
`ProjectSettings/UnityConnectSettings.asset`, and the "hardware statistics" option
(`submitAnalytics` in `ProjectSettings/ProjectSettings.asset`) is off. With a Unity Personal license
that last option may not be honoured, so the engine may still send Unity anonymous hardware
statistics (no video, no personal files). If that matters to you, block the app in your firewall:
it only needs `127.0.0.1`.

## Release integrity

Releases are built by GitHub Actions from tagged commits
([`.github/workflows/release.yml`](.github/workflows/release.yml)), never on a personal PC. Each release
lists SHA-256 hashes in its notes and in `SHA256SUMS.txt`; see
[Verify your download](README.md#verify-your-download). Deploy credentials are GitHub encrypted
secrets, never stored in the repository ([`.github/SECRETS.md`](.github/SECRETS.md)).
