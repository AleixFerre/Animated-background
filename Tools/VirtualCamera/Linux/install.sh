#!/bin/sh
# Creates the "Matte Studio Camera" virtual camera on Linux with v4l2loopback and keeps it after a
# reboot. Run once:  sh install.sh   (asks for your password with sudo).
#
# v4l2loopback is a kernel module (GPL) that your distribution provides; Matte Studio doesn't ship it.
# What this script does:
#   1. Installs the module with your package manager if it isn't installed yet.
#   2. /etc/modprobe.d/matte-studio-camera.conf: one device called "Matte Studio Camera" with
#      exclusive_caps=1 (needed by Chrome, Firefox, Teams and Zoom to list it as a camera).
#   3. /etc/modules-load.d/matte-studio-camera.conf: load the module at every boot.
#   4. Loads it now.
# Undo it with uninstall.sh.
set -eu

LABEL="Matte Studio Camera"
OPTIONS="devices=1 card_label=\"$LABEL\" exclusive_caps=1"
SUDO=""
[ "$(id -u)" -eq 0 ] || SUDO="sudo"

has_device() {
    for name in /sys/class/video4linux/video*/name; do
        [ -r "$name" ] && [ "$(cat "$name")" = "$LABEL" ] && return 0
    done
    return 1
}

if has_device; then
    echo "\"$LABEL\" already exists. Nothing to do."
    exit 0
fi

# 1. The module.
if ! modinfo v4l2loopback > /dev/null 2>&1; then
    echo "Installing v4l2loopback..."
    if command -v apt-get > /dev/null; then
        $SUDO apt-get install -y v4l2loopback-dkms
    elif command -v pacman > /dev/null; then
        $SUDO pacman -S --needed --noconfirm v4l2loopback-dkms
    elif command -v dnf > /dev/null; then
        # Fedora: comes from RPM Fusion (https://rpmfusion.org/Configuration).
        $SUDO dnf install -y v4l2loopback || $SUDO dnf install -y akmod-v4l2loopback
    elif command -v zypper > /dev/null; then
        $SUDO zypper --non-interactive install v4l2loopback-kmp-default
    else
        echo "Install the v4l2loopback kernel module with your package manager and run this again." >&2
        exit 1
    fi
fi

# 2 and 3. Options and loading at boot.
echo "options v4l2loopback $OPTIONS" | $SUDO tee /etc/modprobe.d/matte-studio-camera.conf > /dev/null
echo "v4l2loopback" | $SUDO tee /etc/modules-load.d/matte-studio-camera.conf > /dev/null

# 4. Now. If another program (OBS...) already loaded v4l2loopback with other options, it has to be
# unloaded first, and that only works while no program is using its cameras.
if lsmod | grep -q '^v4l2loopback'; then
    if ! $SUDO modprobe -r v4l2loopback; then
        echo "v4l2loopback is in use. Close the programs that use it (OBS...) and run this again, or restart the computer." >&2
        exit 1
    fi
fi
if ! $SUDO modprobe v4l2loopback; then
    echo "Could not load v4l2loopback. With Secure Boot on, the module has to be signed: on Ubuntu, restart and" >&2
    echo "enroll the key (MOK) that the installation asked for; or turn Secure Boot off." >&2
    exit 1
fi

sleep 1
if has_device; then
    echo "Done: \"$LABEL\" is ready. Start Matte Studio and choose \"$LABEL\" in your video call app."
else
    echo "v4l2loopback is loaded but \"$LABEL\" is missing. Restart the computer and run this again." >&2
    exit 1
fi
