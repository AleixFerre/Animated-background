#!/bin/bash
# Packages a Linux or macOS player build of Vivistage into its release file and SHA256SUMS.txt.
# The Windows build has its own script (package.ps1). Used by .github/workflows/release.yml.
#
#   installer/package-unix.sh linux <AppDir> <Version> <OutDir>
#       AppDir: Unity's StandaloneLinux64 build (Vivistage.x86_64, Vivistage_Data...).
#       -> Vivistage-<Version>-linux.tar.gz (with VirtualCamera/install.sh for v4l2loopback).
#   installer/package-unix.sh mac <AppDir> <Version> <OutDir> <CameraDir>
#       AppDir: the folder with Unity's Vivistage.app. CameraDir: Tools/VirtualCamera/macOS/obj
#       (build.sh: "Vivistage Camera.app" and VivistageCamera.bundle). Runs on macOS only.
#       -> Vivistage-<Version>-mac.zip
set -euo pipefail

platform="$1" app_dir="$2" version="$3" out_dir="$4" camera_dir="${5:-}"
repo="$(cd "$(dirname "$0")/.." && pwd)"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?$ ]] || { echo "Version must look like 1.2.3 or 1.2.3-beta.4, got '$version'." >&2; exit 1; }
mkdir -p "$out_dir"
out_dir="$(cd "$out_dir" && pwd)"
stage="$out_dir/Vivistage"
rm -rf "$stage"
mkdir -p "$stage"

# README, LICENSES and CREDITS, as in the Windows package.
sed "s/{VERSION}/$version/g" "$repo/installer/README-$platform.txt" > "$stage/README.txt"
{
    for section in "Vivistage|$repo/LICENSE" \
                   "Inter font (SIL Open Font License 1.1)|$repo/Assets/Shared/Resources/Fonts/Inter-LICENSE.txt" \
                   "Noto Sans SC font (SIL Open Font License 1.1)|$repo/Assets/Shared/Resources/Fonts/NotoSansSC-LICENSE.txt"; do
        title="${section%%|*}" path="${section#*|}"
        [ -f "$path" ] || { echo "warning: missing $path; left out of LICENSES.txt" >&2; continue; }
        printf '==== %s ====\n\n%s\n\n' "$title" "$(cat "$path")"
    done
} > "$stage/LICENSES.txt"
cp "$repo/CREDITS.md" "$stage/CREDITS.txt"

case "$platform" in
linux)
    [ -f "$app_dir/Vivistage.x86_64" ] || { echo "No Vivistage.x86_64 in $app_dir (build the player with that name)." >&2; exit 1; }
    for item in "$app_dir"/*; do
        case "$item" in *_BackUpThisFolder_ButDontShipItWithYourGame|*_BurstDebugInformation_DoNotShip) continue ;; esac
        cp -R "$item" "$stage/"
    done
    chmod +x "$stage/Vivistage.x86_64"
    mkdir -p "$stage/VirtualCamera"
    cp "$repo/Tools/VirtualCamera/Linux/install.sh" "$repo/Tools/VirtualCamera/Linux/uninstall.sh" "$stage/VirtualCamera/"
    chmod +x "$stage/VirtualCamera/"*.sh
    file="Vivistage-$version-linux.tar.gz"
    tar -C "$out_dir" --owner=0 --group=0 -czf "$out_dir/$file" Vivistage
    ;;
mac)
    [ -d "$app_dir/Vivistage.app" ] || { echo "No Vivistage.app in $app_dir." >&2; exit 1; }
    [ -d "$camera_dir/Vivistage Camera.app" ] && [ -d "$camera_dir/VivistageCamera.bundle" ] || { echo "Build the camera first (Tools/VirtualCamera/macOS/build.sh)." >&2; exit 1; }
    ditto "$app_dir/Vivistage.app" "$stage/Vivistage.app"
    ditto "$camera_dir/Vivistage Camera.app" "$stage/Vivistage Camera.app"
    # The Unity plugin that sends the frames to the camera, inside the player.
    mkdir -p "$stage/Vivistage.app/Contents/PlugIns"
    ditto "$camera_dir/VivistageCamera.bundle" "$stage/Vivistage.app/Contents/PlugIns/VivistageCamera.bundle"
    chmod +x "$stage/Vivistage.app/Contents/MacOS/"*
    # Unity's build from Linux isn't signed; Apple silicon needs at least an ad hoc signature.
    # With SIGN_IDENTITY (Developer ID) it would be signed for real (and then notarized).
    codesign --force --deep --sign "${SIGN_IDENTITY:--}" "$stage/Vivistage.app"
    file="Vivistage-$version-mac.zip"
    rm -f "$out_dir/$file"
    ditto -c -k --norsrc --noextattr --noacl --keepParent "$stage" "$out_dir/$file"
    ;;
*)
    echo "Platform must be linux or mac." >&2; exit 1 ;;
esac

(cd "$out_dir" && sha256sum "$file" 2> /dev/null || shasum -a 256 "$file") > "$out_dir/SHA256SUMS.txt"
cat "$out_dir/SHA256SUMS.txt"
