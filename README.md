<p align="center"><img src="docs/images/banner.jpg" alt="Vivistage - Step into the scene" width="960"></p>

**Vivistage** is a free Windows app that puts you inside a live, animated 3D scene in your video calls.
NVIDIA Broadcast cuts you out of your webcam, Vivistage relights you to match the scene, and the result
appears as a webcam called **"Vivistage Camera"** that you can pick in Teams, Zoom, Meet, Discord or OBS.

## Scenes

<table>
  <tr>
    <td align="center"><img src="docs/images/aurora-lake.jpg" alt="Aurora Lake"><br><b>Aurora Lake</b></td>
    <td align="center"><img src="docs/images/firefly-forest.jpg" alt="Firefly Forest"><br><b>Firefly Forest</b></td>
    <td align="center"><img src="docs/images/neon-city.jpg" alt="Neon City"><br><b>Neon City</b></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/floating-islands.jpg" alt="Floating Islands"><br><b>Floating Islands</b></td>
    <td align="center"><img src="docs/images/underwater.jpg" alt="Underwater"><br><b>Underwater</b></td>
    <td align="center"><img src="docs/images/cozy-room.jpg" alt="Cozy Room"><br><b>Cozy Room</b></td>
  </tr>
</table>

The menu (only in the Vivistage window, never in your call):

<p align="center"><img src="docs/images/menu.jpg" alt="Vivistage menu with scene thumbnails and camera choice" width="720"></p>

## Requirements

- Windows 10 or 11, 64-bit
- An NVIDIA RTX graphics card with [NVIDIA Broadcast](https://www.nvidia.com/broadcast) installed
- A webcam (or use the built-in "Test person" to try it without one)

## Install

Download the latest version from [GitHub Releases](../../releases/latest)
(betas are marked as pre-releases):

- **Installer** (`Vivistage-<version>-setup.exe`): installs the app and registers the virtual camera.
  Uninstall from Windows Settings > Apps.
- **Portable zip** (`Vivistage-<version>-portable.zip`): unzip it somewhere permanent, run `VirtualCamera\Install.bat` once (asks for
  administrator rights), then start `Vivistage.exe`. To remove it, run `VirtualCamera\Uninstall.bat`
  and delete the folder.
- **Linux** (`MatteStudio-<version>-linux.tar.gz`): extract it, run `sh VirtualCamera/install.sh` once
  (creates the "Matte Studio Camera" with [v4l2loopback](https://github.com/umlaeute/v4l2loopback),
  asks for your password), then start the `.x86_64` program in the folder.
- **macOS 12.3+** (`MatteStudio-<version>-mac.zip`): move both apps to Applications, open
  "Matte Studio Camera" and click "Install camera". Until the apps are signed and notarized with an
  Apple Developer ID, macOS won't activate the camera on a normal Mac
  (see [Tools/VirtualCamera/macOS](Tools/VirtualCamera/macOS/README.md)).

Then pick **"Vivistage Camera"** as the camera in your video call app.

| Key | Action |
|---|---|
| Tab / Menu button | Open the menu: scenes, camera and language |
| Left / Right | Previous / next scene |
| P | Show or hide yourself |

Languages: English, Spanish, Portuguese (Brazil) and Simplified Chinese. Vivistage starts in your
Windows language if it's one of these (English otherwise); change it at the top right of the menu.

### Verify your download

Every GitHub Release lists the SHA-256 hash of each file in its release notes and in
`SHA256SUMS.txt`. To check a download, run this in PowerShell and compare the result with the listed hash:

```powershell
Get-FileHash .\Vivistage-<version>-setup.exe -Algorithm SHA256
```

Builds are made by GitHub Actions from tagged commits and published automatically to GitHub Releases
and itch.io ([`.github/workflows/release.yml`](.github/workflows/release.yml)).

## How it works

```
 webcam ──> NVIDIA Broadcast ──> "Camera (NVIDIA Broadcast)"
            (background set to       │  you, on pure green
             pure green by Vivistage) │
                                      v
            Vivistage (Unity): animated 3D scene + remove green + relight you
                                      │  shared memory
                                      v
            "Vivistage Camera" virtual camera (DirectShow filter) ──> Teams / Zoom / Meet / ...
```

Vivistage talks to NVIDIA Broadcast through Broadcast's local server on `127.0.0.1:18100` to list
cameras, choose one and set the green background.

## Privacy & security

- Your video never leaves your PC except through the virtual camera, to the app you choose.
- No accounts, no ads, no analytics in Vivistage's code. The only network traffic Vivistage itself
  makes is to NVIDIA Broadcast on `127.0.0.1` (your own machine).
- Unity's analytics, crash reporting and performance reporting services are off. One note on the
  Unity engine itself is in [SECURITY.md](SECURITY.md#the-unity-engine).
- Everything it touches on your system, and how to report a problem: [SECURITY.md](SECURITY.md).

## Building from source

1. Install **Unity 6000.7.0f1** (Windows Build Support) and [Git LFS](https://git-lfs.com).
2. `git lfs install`, then clone this repository.
3. Open the folder in Unity Hub and press Play (the Editor starts with the test person, so no
   camera is needed).
4. Build with File > Build Profiles > Windows. Official builds are made by
   [`.github/workflows/release.yml`](.github/workflows/release.yml); the installer script is in
   [`installer/`](installer/).

The virtual camera DLL is built from `Tools/VirtualCamera/Source` (see its `build.bat`; needs Visual
Studio with C++). See [CONTRIBUTING.md](CONTRIBUTING.md) for more.

## Credits

Vivistage uses CC0 and CC-BY 3.0 3D models and textures, the Inter and Noto Sans SC fonts and Unity Capture.
Full list of authors, sources and licenses: [CREDITS.md](CREDITS.md).

## License

The code is [MIT](LICENSE) licensed. Third-party assets keep their own licenses (CC0, CC-BY 3.0,
SIL OFL 1.1, MIT), as listed in [CREDITS.md](CREDITS.md).
