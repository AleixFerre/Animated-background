Matte Studio for macOS
======================
Version {VERSION}

Matte Studio puts you inside a live, animated 3D scene in your video calls. It
places you in the scene and sends the result to a virtual camera called
"Matte Studio Camera" that you can pick in Teams, Zoom, Google Meet, FaceTime and
other apps.


REQUIREMENTS
------------
- macOS 12.3 (Monterey) or newer, Apple silicon or Intel.
- A webcam.


SETUP
-----
1. Drag "MatteStudio.app" and "Matte Studio Camera.app" to your Applications folder.
   macOS only installs cameras from apps in Applications.

2. Open "Matte Studio Camera" and click "Install camera". Allow it in
   System Settings > Privacy & Security (on macOS 15: General > Login Items &
   Extensions > Camera Extensions). You only do this once.

3. Open Matte Studio. Allow it to use the camera when macOS asks.

4. In Teams / Zoom / Meet / FaceTime, choose the camera "Matte Studio Camera".
   Matte Studio only draws while an app is using the camera, to save power.

If macOS says the app "is damaged" or "can't be opened" because it is from an
unidentified developer: right-click the app > Open, or in Terminal run
    xattr -dr com.apple.quarantine /Applications/MatteStudio.app "/Applications/Matte Studio Camera.app"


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
2. Open "Matte Studio Camera" and click "Uninstall camera".
3. Move both apps to the Trash.


VERIFY YOUR DOWNLOAD
--------------------
Each GitHub release lists the SHA-256 of its files (and SHA256SUMS.txt).
In Terminal: shasum -a 256 MatteStudio-{VERSION}-mac.zip


LICENSES AND CREDITS
--------------------
LICENSES.txt: licenses of Matte Studio and the software it includes.
CREDITS.txt: authors, sources and licenses of the 3D models and textures.
