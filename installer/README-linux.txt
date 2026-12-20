Matte Studio for Linux
======================
Version {VERSION}

Matte Studio puts you inside a live, animated 3D scene in your video calls. It
places you in the scene and sends the result to a virtual camera called
"Matte Studio Camera" that you can pick in Teams, Discord, Zoom, Google Meet and
other apps.


REQUIREMENTS
------------
- A 64-bit Linux desktop with a Vulkan or OpenGL 4.5 graphics driver.
- A webcam.
- v4l2loopback, the kernel module that creates virtual cameras. Step 2 installs
  it with your package manager (on Fedora it comes from RPM Fusion).


SETUP
-----
1. Extract the MatteStudio folder somewhere permanent, for example ~/MatteStudio.

2. Create the virtual camera once:
       sh VirtualCamera/install.sh
   It asks for your password. It installs v4l2loopback if needed and sets up
   one device called "Matte Studio Camera" that comes back after every restart.
   With Secure Boot, Ubuntu asks you to enroll a key (MOK) on the next restart
   so the module can load.

3. Run ./MatteStudio.x86_64

4. In Teams / Discord / Zoom / Meet, choose the camera "Matte Studio Camera".
   Matte Studio only draws while an app is using the camera, to save power.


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
2. Run: sh VirtualCamera/uninstall.sh
3. Delete the MatteStudio folder.


VERIFY YOUR DOWNLOAD
--------------------
Each GitHub release lists the SHA-256 of its files (and SHA256SUMS.txt).
In a terminal: sha256sum MatteStudio-{VERSION}-linux.tar.gz


LICENSES AND CREDITS
--------------------
LICENSES.txt: licenses of Matte Studio and the software it includes.
CREDITS.txt: authors, sources and licenses of the 3D models and textures.
v4l2loopback (GPL) is not included: your distribution provides it.
