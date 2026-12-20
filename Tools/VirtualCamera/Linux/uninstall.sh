#!/bin/sh
# Removes the "Vivistage Camera" set up by install.sh. Leaves the v4l2loopback package installed
# (other programs may use it); remove it with your package manager if you want.
set -eu

SUDO=""
[ "$(id -u)" -eq 0 ] || SUDO="sudo"

$SUDO rm -f /etc/modprobe.d/vivistage-camera.conf /etc/modules-load.d/vivistage-camera.conf
if lsmod | grep -q '^v4l2loopback'; then
    $SUDO modprobe -r v4l2loopback || echo "v4l2loopback is in use; the camera goes away after a restart." >&2
fi
echo "Done: \"Vivistage Camera\" removed."
