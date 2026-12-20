<p align="center"><img src="docs/images/banner.jpg" alt="Vivistage - Step into the scene" width="960"></p>

**Vivistage** is a free Windows app that puts you inside a live, animated 3D scene in your video calls.
Vivistage cuts you out of your webcam on your own computer, relights you to match the scene, and the result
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
- A graphics card with compute shaders: any recent NVIDIA, AMD or Intel GPU (integrated ones too)
- A webcam (or use the built-in "Test person" to try it without one)

## Install

Download the latest version from [GitHub Releases](../../releases/latest)
(betas are marked as pre-releases):

- **Installer** (`Vivistage-<version>-setup.exe`): installs the app and registers the virtual camera.
  Uninstall from Windows Settings > Apps.
- **Portable zip** (`Vivistage-<version>-portable.zip`): unzip it somewhere permanent, run `VirtualCamera\Install.bat` once (asks for
  administrator rights), then start `Vivistage.exe`. To remove it, run `VirtualCamera\Uninstall.bat`
  and delete the folder.

Then pick **"Vivistage Camera"** as the camera in your video call app.

| Key | Action |
|---|---|
| Tab / Menu button | Open the menu: scenes, camera and language |
| Left / Right | Previous / next scene |
| P | Show or hide yourself |

Languages: English, Spanish, Portuguese (Brazil) and Simplified Chinese. Vivistage starts in your
Windows language if it's one of these (English otherwise); change it at the top right of the menu.

Closing the window (X or Alt+F4) only minimizes Vivistage, so your call keeps its camera. To quit,
use **Quit** at the top right of the menu or the Vivistage icon in the notification area (click:
show; right-click: Quit Vivistage). To make the X quit instead, change "When the window is closed"
at the bottom of the menu.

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
 webcam ──> Vivistage (Unity, all on the GPU):
              person segmentation (small neural network, 256x144)
              + edge refinement with the full-resolution image
              + animated 3D scene + relight you
                                      │  shared memory
                                      v
            "Vivistage Camera" virtual camera (DirectShow filter) ──> Teams / Zoom / Meet / ...
```

The cut-out is [MediaPipe Selfie Segmentation](https://ai.google.dev/edge/mediapipe/solutions/vision/image_segmenter)
(Google, Apache 2.0), run with Unity's Inference Engine on your graphics card. It only runs while
the scene is being drawn, once per new camera frame, and your video never leaves your computer.

## Privacy & security

- Your video never leaves your PC except through the virtual camera, to the app you choose.
- No accounts, no ads, no analytics in Vivistage's code, and Vivistage itself makes no network
  connections: cutting you out of the webcam happens on your computer.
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

Vivistage uses CC0 and CC-BY 3.0 3D models and textures, the Inter and Noto Sans SC fonts, Unity Capture
and Google's MediaPipe Selfie Segmentation model.
Full list of authors, sources and licenses: [CREDITS.md](CREDITS.md).

## License

The code is [MIT](LICENSE) licensed. Third-party assets keep their own licenses (CC0, CC-BY 3.0,
SIL OFL 1.1, MIT, Apache 2.0), as listed in [CREDITS.md](CREDITS.md).
