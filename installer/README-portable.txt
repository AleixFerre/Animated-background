Matte Studio - portable version
============================
Version {VERSION}

Matte Studio puts you inside a live, animated 3D scene in your video calls.
NVIDIA Broadcast cuts you out of your webcam, Matte Studio places you in the
scene and sends the result to a virtual camera called "Matte Studio Camera" that
you can pick in Teams, Discord, Zoom, Google Meet and other apps.

Prefer the installer (MatteStudio-{VERSION}-setup.exe) if you can: it does
steps 1 and 3 for you and adds an uninstaller.


REQUIREMENTS
------------
- Windows 10 or 11, 64-bit.
- An NVIDIA RTX graphics card with NVIDIA Broadcast installed
  (https://www.nvidia.com/broadcast).
- A webcam.


SETUP
-----
1. Unzip the MatteStudio folder somewhere permanent (for example
   C:\Programs\MatteStudio). The virtual camera is registered from this
   location, so do not move or delete the folder afterwards.

2. Open NVIDIA Broadcast > Camera and select your webcam.
   Matte Studio sets its "Background Replacement" for you.

3. Run VirtualCamera\Install.bat once. It asks for administrator permissions
   and registers the "Matte Studio Camera" virtual camera.

4. Run MatteStudio.exe. It starts NVIDIA Broadcast if it is not running yet.

5. In Teams / Discord / Zoom / Meet, choose the camera "Matte Studio Camera".


CONTROLS (in the Matte Studio window)
----------------------------------
Tab or the Menu button   Open the menu: scene thumbnails and camera choice
                         (including "Test person", to try it without a webcam).
Left / Right arrows      Switch to the previous / next scene.
P                        Hide / show the person.

The menu is only visible in the Matte Studio window, never in your call.


UNINSTALL
---------
1. Close Matte Studio.
2. Run VirtualCamera\Uninstall.bat (asks for administrator permissions).
3. Delete the MatteStudio folder.


VERIFY YOUR DOWNLOAD
--------------------
Each GitHub release lists the SHA-256 of its files (and SHA256SUMS.txt).
In PowerShell: Get-FileHash .\MatteStudio-{VERSION}-portable.zip -Algorithm SHA256


LICENSES AND CREDITS
--------------------
LICENSES.txt: licenses of Matte Studio and the software it includes.
CREDITS.txt: authors, sources and licenses of the 3D models and textures.
