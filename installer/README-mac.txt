Vivistage for macOS
===================
Version {VERSION}

Vivistage puts you inside a live, animated 3D scene in your video calls. It
places you in the scene and sends the result to a virtual camera called
"Vivistage Camera" that you can pick in Teams, Zoom, Google Meet, FaceTime and
other apps.


REQUIREMENTS
------------
- macOS 12.3 (Monterey) or newer, Apple silicon or Intel.
- A webcam.


SETUP
-----
1. Drag "Vivistage.app" and "Vivistage Camera.app" to your Applications folder.
   macOS only installs cameras from apps in Applications.

2. Open "Vivistage Camera" and click "Install camera". Allow it in
   System Settings > Privacy & Security (on macOS 15: General > Login Items &
   Extensions > Camera Extensions). You only do this once.

3. Open Vivistage. Allow it to use the camera when macOS asks.

4. In Teams / Zoom / Meet / FaceTime, choose the camera "Vivistage Camera".
   Vivistage only draws while an app is using the camera, to save power.

If macOS says the app "is damaged" or "can't be opened" because it is from an
unidentified developer: right-click the app > Open, or in Terminal run
    xattr -dr com.apple.quarantine /Applications/Vivistage.app "/Applications/Vivistage Camera.app"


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
2. Open "Vivistage Camera" and click "Uninstall camera".
3. Move both apps to the Trash.


VERIFY YOUR DOWNLOAD
--------------------
Each GitHub release lists the SHA-256 of its files (and SHA256SUMS.txt).
In Terminal: shasum -a 256 Vivistage-{VERSION}-mac.zip


LICENSES AND CREDITS
--------------------
LICENSES.txt: licenses of Vivistage and the software it includes.
CREDITS.txt: authors, sources and licenses of the 3D models and textures.
