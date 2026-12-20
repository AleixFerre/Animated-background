Vivistage - portable version
============================
Version {VERSION}

Vivistage puts you inside a live, animated 3D scene in your video calls.
Vivistage cuts you out of your webcam (on your computer, nothing is sent
anywhere), places you in the scene and sends the result to a virtual camera
called "Vivistage Camera" that you can pick in Teams, Discord, Zoom, Google
Meet and other apps.

Prefer the installer (Vivistage-{VERSION}-setup.exe) if you can: it does
steps 1 and 2 for you and adds an uninstaller.


REQUIREMENTS
------------
- Windows 10 or 11, 64-bit.
- A graphics card with compute shaders (any recent NVIDIA, AMD or Intel GPU,
  integrated ones too).
- A webcam.


SETUP
-----
1. Unzip the Vivistage folder somewhere permanent (for example
   C:\Programs\Vivistage). The virtual camera is registered from this
   location, so do not move or delete the folder afterwards.

2. Run VirtualCamera\Install.bat once. It asks for administrator permissions
   and registers the "Vivistage Camera" virtual camera.

3. Run Vivistage.exe. Press Tab and pick your webcam under Camera.

4. In Teams / Discord / Zoom / Meet, choose the camera "Vivistage Camera".


CONTROLS (in the Vivistage window)
----------------------------------
Tab or the Menu button   Open the menu: scene thumbnails and camera choice
                         (including "Test person", to try it without a webcam).
Left / Right arrows      Switch to the previous / next scene.
P                        Hide / show the person.

The menu is only visible in the Vivistage window, never in your call.


UNINSTALL
---------
1. Close Vivistage.
2. Run VirtualCamera\Uninstall.bat (asks for administrator permissions).
3. Delete the Vivistage folder.


VERIFY YOUR DOWNLOAD
--------------------
Each GitHub release lists the SHA-256 of its files (and SHA256SUMS.txt).
In PowerShell: Get-FileHash .\Vivistage-{VERSION}-portable.zip -Algorithm SHA256


LICENSES AND CREDITS
--------------------
LICENSES.txt: licenses of Vivistage and the software it includes.
CREDITS.txt: authors, sources and licenses of the 3D models, textures and the
person segmentation model.
