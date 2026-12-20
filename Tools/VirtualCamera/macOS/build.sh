#!/bin/bash
# Compila la cámara virtual de macOS sin proyecto de Xcode (solo las herramientas de línea de
# comandos de Xcode: swiftc, clang, codesign). Universal (Apple silicon + Intel). Deja en obj/:
#   - "Matte Studio Camera.app": la app que instala la Camera Extension, con la extensión dentro
#     (Contents/Library/SystemExtensions/com.aleixferre.mattestudio.camera.extension.systemextension).
#   - MatteStudioCamera.bundle: el plugin de Unity (va en MatteStudio.app/Contents/PlugIns).
#
# Uso: Tools/VirtualCamera/macOS/build.sh [versión]
# Firma (variables de entorno):
#   sin nada           firma ad hoc ("-"). Compila y sirve para probar el plugin, pero macOS no
#                      activa la extensión: hace falta el Apple Developer Program (ver README.md).
#   SIGN_IDENTITY      "Developer ID Application: Nombre (TEAMID)".
#   TEAM_ID            el Team ID (10 caracteres); prefijo del app group y del servicio Mach.
#   APP_PROFILE        perfil de aprovisionamiento (.provisionprofile) de la app, con el
#                      permiso com.apple.developer.system-extension.install.
#   EXT_PROFILE        perfil de aprovisionamiento de la extensión.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
version="${1:-1.0.0}"
identity="${SIGN_IDENTITY:--}"
team_prefix="${TEAM_ID:+$TEAM_ID.}"
out="$here/obj"
min_os=12.3
ext_id=com.aleixferre.mattestudio.camera.extension
idle="$here/../Source/art/idle.png"

rm -rf "$out"
mkdir -p "$out/tmp"

# Sustituye los marcadores de los plist y de los entitlements.
fill() { sed -e "s/__VERSION__/$version/g" -e "s/__TEAM_PREFIX__/$team_prefix/g" "$1" > "$2"; }

# Swift universal: un binario por arquitectura y lipo.
swift_universal() {
    local output="$1"; shift
    for arch in arm64 x86_64; do
        swiftc -O -target "$arch-apple-macos$min_os" -o "$out/tmp/$(basename "$output").$arch" "$@"
    done
    lipo -create -output "$output" "$out/tmp/$(basename "$output").arm64" "$out/tmp/$(basename "$output").x86_64"
}

sign() { # sign <ruta> [entitlements]
    local args=(--force --sign "$identity")
    [ "$identity" != "-" ] && args+=(--options runtime --timestamp)
    [ -n "${2:-}" ] && args+=(--entitlements "$2")
    codesign "${args[@]}" "$1"
}

# 1. La Camera Extension.
ext="$out/tmp/$ext_id.systemextension"
mkdir -p "$ext/Contents/MacOS" "$ext/Contents/Resources"
fill "$here/Extension/Info.plist" "$ext/Contents/Info.plist"
swift_universal "$ext/Contents/MacOS/$ext_id" "$here/Extension/main.swift" "$here/Extension/CameraProvider.swift"
if [ -f "$idle" ] && [ "$(wc -c < "$idle")" -gt 1000 ]; then # no el puntero de LFS
    cp "$idle" "$ext/Contents/Resources/idle.png"
else
    echo "warning: no idle.png (git lfs pull); the camera will show a plain screen while Matte Studio is closed" >&2
fi
[ -n "${EXT_PROFILE:-}" ] && cp "$EXT_PROFILE" "$ext/Contents/embedded.provisionprofile"
fill "$here/Extension/Extension.entitlements" "$out/tmp/extension.entitlements"
sign "$ext" "$out/tmp/extension.entitlements"

# 2. La app que la instala, con la extensión dentro.
app="$out/Matte Studio Camera.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Library/SystemExtensions"
fill "$here/App/Info.plist" "$app/Contents/Info.plist"
swift_universal "$app/Contents/MacOS/Matte Studio Camera" "$here/App/main.swift"
mv "$ext" "$app/Contents/Library/SystemExtensions/"
[ -n "${APP_PROFILE:-}" ] && cp "$APP_PROFILE" "$app/Contents/embedded.provisionprofile"
if [ "$identity" = "-" ]; then
    # Firmada ad hoc, un permiso restringido (system-extension.install) sin perfil haría que macOS
    # matara la app al abrirla: se firma sin él y la app dirá que no se pudo instalar.
    sign "$app"
else
    fill "$here/App/App.entitlements" "$out/tmp/app.entitlements"
    sign "$app" "$out/tmp/app.entitlements"
fi

# 3. El plugin de Unity.
plugin="$out/MatteStudioCamera.bundle"
mkdir -p "$plugin/Contents/MacOS"
fill "$here/Plugin/Info.plist" "$plugin/Contents/Info.plist"
clang -O2 -fobjc-arc -bundle -arch arm64 -arch x86_64 -mmacosx-version-min=11.0 \
    -framework Foundation -framework CoreMediaIO -framework CoreMedia -framework CoreVideo \
    -o "$plugin/Contents/MacOS/MatteStudioCamera" "$here/Plugin/MatteStudioCamera.m"
sign "$plugin"

rm -rf "$out/tmp"
echo "Built in $out:"
ls -1 "$out"
