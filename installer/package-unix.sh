#!/bin/bash
# Packages a Linux or macOS player build of Matte Studio into its release file and SHA256SUMS.txt.
# The Windows build has its own script (package.ps1). Used by .github/workflows/release.yml.
#
#   installer/package-unix.sh linux <AppDir> <Version> <OutDir>
#       AppDir: Unity's StandaloneLinux64 build (<name>.x86_64, <name>_Data...; kept as built).
#       -> MatteStudio-<Version>-linux.tar.gz (with VirtualCamera/install.sh for v4l2loopback).
#   installer/package-unix.sh mac <AppDir> <Version> <OutDir> <CameraDir>
#       AppDir: the folder with Unity's .app (packaged as MatteStudio.app). CameraDir: Tools/VirtualCamera/macOS/obj
#       (build.sh: "Matte Studio Camera.app" and MatteStudioCamera.bundle). Runs on macOS only.
#       -> MatteStudio-<Version>-mac.zip
set -euo pipefail

platform="$1" app_dir="$2" version="$3" out_dir="$4" camera_dir="${5:-}"
repo="$(cd "$(dirname "$0")/.." && pwd)"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?$ ]] || { echo "Version must look like 1.2.3 or 1.2.3-beta.4, got '$version'." >&2; exit 1; }
mkdir -p "$out_dir"
out_dir="$(cd "$out_dir" && pwd)"
stage="$out_dir/MatteStudio"
rm -rf "$stage"
mkdir -p "$stage"

# README, LICENSES and CREDITS, as in the Windows package.
sed "s/{VERSION}/$version/g" "$repo/installer/README-$platform.txt" > "$stage/README.txt"
{
    for section in "Matte Studio|$repo/LICENSE" \
                   "Inter font (SIL Open Font License 1.1)|$repo/Assets/Shared/Resources/Fonts/Inter-LICENSE.txt" \
                   "Noto Sans SC font (SIL Open Font License 1.1)|$repo/Assets/Shared/Resources/Fonts/NotoSansSC-LICENSE.txt" \
                   "Robust Video Matting v1.0.0 model by Shanchuan Lin et al. (Apache License 2.0; input shapes fixed, weights unchanged)|$repo/Assets/Shared/Resources/RVM-LICENSE.txt"; do
        title="${section%%|*}" path="${section#*|}"
        [ -f "$path" ] || { echo "warning: missing $path; left out of LICENSES.txt" >&2; continue; }
        printf '==== %s ====\n\n%s\n\n' "$title" "$(cat "$path")"
    done
} > "$stage/LICENSES.txt"
cp "$repo/CREDITS.md" "$stage/CREDITS.txt"

case "$platform" in
linux)
    exe="$(ls "$app_dir"/*.x86_64 2> /dev/null | head -n 1)"
    [ -n "$exe" ] || { echo "No *.x86_64 player in $app_dir." >&2; exit 1; }
    for item in "$app_dir"/*; do
        case "$item" in *_BackUpThisFolder_ButDontShipItWithYourGame|*_BurstDebugInformation_DoNotShip) continue ;; esac
        cp -R "$item" "$stage/"
    done
    chmod +x "$stage/$(basename "$exe")"
    mkdir -p "$stage/VirtualCamera"
    cp "$repo/Tools/VirtualCamera/Linux/install.sh" "$repo/Tools/VirtualCamera/Linux/uninstall.sh" "$stage/VirtualCamera/"
    chmod +x "$stage/VirtualCamera/"*.sh
    file="MatteStudio-$version-linux.tar.gz"
    tar -C "$out_dir" --owner=0 --group=0 -czf "$out_dir/$file" MatteStudio
    ;;
mac)
    app="$(ls -d "$app_dir"/*.app 2> /dev/null | head -n 1)"
    [ -n "$app" ] || { echo "No .app in $app_dir." >&2; exit 1; }
    [ -d "$camera_dir/Matte Studio Camera.app" ] && [ -d "$camera_dir/MatteStudioCamera.bundle" ] || { echo "Build the camera first (Tools/VirtualCamera/macOS/build.sh)." >&2; exit 1; }
    ditto "$app" "$stage/MatteStudio.app"
    ditto "$camera_dir/Matte Studio Camera.app" "$stage/Matte Studio Camera.app"
    # The Unity plugin that sends the frames to the camera, inside the player.
    mkdir -p "$stage/MatteStudio.app/Contents/PlugIns"
    ditto "$camera_dir/MatteStudioCamera.bundle" "$stage/MatteStudio.app/Contents/PlugIns/MatteStudioCamera.bundle"
    chmod +x "$stage/MatteStudio.app/Contents/MacOS/"*
    # Unity's build from Linux isn't signed; Apple silicon needs at least an ad hoc signature.
    # With SIGN_IDENTITY (Developer ID) it would be signed for real (and then notarized).
    codesign --force --deep --sign "${SIGN_IDENTITY:--}" "$stage/MatteStudio.app"
    file="MatteStudio-$version-mac.zip"
    rm -f "$out_dir/$file"
    ditto -c -k --norsrc --noextattr --noacl --keepParent "$stage" "$out_dir/$file"
    ;;
*)
    echo "Platform must be linux or mac." >&2; exit 1 ;;
esac

(cd "$out_dir" && sha256sum "$file" 2> /dev/null || shasum -a 256 "$file") > "$out_dir/SHA256SUMS.txt"
cat "$out_dir/SHA256SUMS.txt"
