<p align="center"><img src="docs/images/banner.jpg" alt="Matte Studio - Step into the scene" width="960"></p>

**Matte Studio** is a free app for Windows and Linux that puts you inside a live, animated 3D scene in your video calls.
Matte Studio cuts you out of your webcam on your own computer, relights you to match the scene, and the result
appears as a webcam called **"Matte Studio Camera"** that you can pick in Teams, Zoom, Meet, Discord or OBS.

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

## The studio

Everything is in the Matte Studio window, never in your call. The **Library** has every background in one
place: Matte Studio's, the ones you made and the ones you downloaded.

<p align="center"><img src="docs/images/library.jpg" alt="Matte Studio Library: the background in the call and the background thumbnails" width="720"></p>

**Make your own scenes.** "New scene" opens the scene editor: pick pieces from the catalog (plants,
rocks, animals, buildings, furniture, lights, sea life and more), move, rotate and scale them, give them
animations and save. Your scene shows up in the Library like any other.

<p align="center"><img src="docs/images/editor.jpg" alt="Matte Studio scene editor with the piece catalog open" width="720"></p>

**Share them in the Workshop.** Browse and install scenes made by other people, or sign in with Google
and publish yours. Every scene is reviewed before it appears, and downloads are checked against the
Workshop's signature.

## Requirements

- Windows 10 or 11, 64-bit, or Linux 64-bit (beta; the camera uses v4l2loopback)
- A graphics card with compute shaders: any recent NVIDIA, AMD or Intel GPU (integrated ones too)
- A webcam (or pick "Test person" or "No camera" in Camera to try it without one)

## Install

Download the latest version from [GitHub Releases](../../releases/latest)
(betas are marked as pre-releases):

- **Installer** (`MatteStudio-<version>-setup.exe`): installs the app and registers the virtual camera.
  Uninstall from Windows Settings > Apps.
- **Portable zip** (`MatteStudio-<version>-portable.zip`): unzip it somewhere permanent, run `VirtualCamera\Install.bat` once (asks for
  administrator rights), then start `MatteStudio.exe`. To remove it, run `VirtualCamera\Uninstall.bat`
  and delete the folder.
- **Linux, beta** (`MatteStudio-<version>-linux.tar.gz`, not yet tested on real hardware): extract it, run `sh VirtualCamera/install.sh` once
  (creates the "Matte Studio Camera" with [v4l2loopback](https://github.com/umlaeute/v4l2loopback),
  asks for your password), then start the `.x86_64` program in the folder.
- **macOS**: not available yet. The code is in the repo, but the virtual camera needs the apps to be
  signed and notarized with an Apple Developer ID
  (see [Tools/VirtualCamera/macOS](Tools/VirtualCamera/macOS/README.md)).

Then pick **"Matte Studio Camera"** as the camera in your video call app.

| Key | Action |
|---|---|
| Tab / Menu button | Open the menu: Library, Workshop, Camera and Settings |
| Left / Right | Previous / next scene |

Languages: English, Spanish, Portuguese (Brazil) and Simplified Chinese. Matte Studio starts in your
system language if it's one of these (English otherwise); change it in Settings.

Closing the window (X or Alt+F4) only minimizes Matte Studio, so your call keeps its camera. To quit,
use **Quit** at the bottom of the menu's sidebar or the Matte Studio icon in the notification area (click:
show; right-click: Quit Matte Studio). To make the X quit instead, change "When you close the window (X)"
in Settings.

### Verify your download

Every GitHub Release lists the SHA-256 hash of each file in its release notes and in
`SHA256SUMS.txt`. To check a download, run this in PowerShell and compare the result with the listed hash:

```powershell
Get-FileHash .\MatteStudio-<version>-setup.exe -Algorithm SHA256
```

Builds are made by GitHub Actions from tagged commits and published automatically to GitHub Releases
and itch.io ([`.github/workflows/release.yml`](.github/workflows/release.yml)).

## How it works

```
 webcam ──> Matte Studio (Unity, all on the GPU):
              person cut-out (video matting neural network, 1280x720)
              + animated 3D scene + relight you
                                      │  shared memory
                                      v
            "Matte Studio Camera" virtual camera (DirectShow filter) ──> Teams / Zoom / Meet / ...
```

The cut-out is [Robust Video Matting](https://github.com/PeterL1n/RobustVideoMatting) (v1.0.0, Apache 2.0;
see [CREDITS.md](CREDITS.md#person-segmentation-model)), run with Unity's Inference Engine on your
graphics card. It remembers the previous frames, so the edge (hair included) stays steady. It only runs while
the scene is being drawn, once per new camera frame, and your video never leaves your computer.

## Privacy & security

- Your video never leaves your PC except through the virtual camera, to the app you choose.
- No accounts, no ads, no analytics in Matte Studio's code, and Matte Studio itself makes no network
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

Matte Studio uses CC0 and CC-BY 3.0 3D models and textures, the Inter and Noto Sans SC fonts, Unity Capture
and the Robust Video Matting model.
Full list of authors, sources and licenses: [CREDITS.md](CREDITS.md).

## License

The code is [MIT](LICENSE) licensed. Third-party assets keep their own licenses (CC0, CC-BY 3.0,
SIL OFL 1.1, MIT, Apache 2.0), as listed in [CREDITS.md](CREDITS.md).
