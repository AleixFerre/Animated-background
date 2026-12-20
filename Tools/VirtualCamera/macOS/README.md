# Cámara virtual de macOS

En macOS la "Matte Studio Camera" es una **Camera Extension de CoreMediaIO** (macOS 12.3+). Es la única
forma que queda: los plug-ins DAL de antes dejaron de cargarse en macOS 14.1 (Sonoma).

```
MatteStudio.app (Unity)                         Matte Studio Camera.app
  MacVirtualCamera.cs                           └ Contents/Library/SystemExtensions/
  └ PlugIns/MatteStudioCamera.bundle                com.aleixferre.mattestudio.camera.extension.systemextension
      │ CMIO: fotogramas UYVY al stream sink         │ stream source: lo que ven Teams, Zoom, FaceTime…
      └──────────────────────────────────────────────┘ propiedad 'vcon': cuántas apps leen la cámara
```

- `Extension/`: la extensión (Swift). Un dispositivo "Matte Studio Camera" con dos streams, 1280x720
  '2vuy' (UYVY, BT.601) a 30 fps: **source** (lo que leen las aplicaciones) y **sink** (por donde
  Matte Studio le da los fotogramas). Cada fotograma del sink sale enseguida por el source. Sin
  fotogramas durante un segundo muestra la pantalla de espera (`../Source/art/idle.png`, la misma que
  en Windows). Publica en la propiedad propia `vcon` del stream source cuántas aplicaciones leen la
  cámara: así Matte Studio sabe si alguien la usa (`VirtualCamera.HasConsumer`). Solo trabaja mientras
  alguna aplicación lee la cámara.
- `App/`: "Matte Studio Camera.app", la app que activa y desactiva la extensión
  (`OSSystemExtensionRequest`). macOS solo activa extensiones desde la app que las lleva dentro y
  con esa app en /Applications. Dos botones: instalar y desinstalar.
- `Plugin/`: `MatteStudioCamera.bundle`, plugin nativo de Unity (Objective-C, API C de CoreMediaIO):
  busca la cámara por nombre, arranca su sink, encola los fotogramas y lee `vcon`. Lo usa
  `Assets/Shared/Scripts/MacVirtualCamera.cs`. El paso a UYVY lo hace la GPU
  (`Assets/Shared/Resources/PackYuv422.shader`), así que el plugin solo copia.
- `build.sh`: compila las tres cosas, universales (Apple silicon + Intel), sin proyecto de Xcode
  (swiftc, clang, codesign; basta con las Command Line Tools). Deja el resultado en `obj/`.
  `installer/package-unix.sh mac` mete el plugin en `MatteStudio.app/Contents/PlugIns` y hace el zip.
  GitHub Actions lo hace en un runner de macOS (`package-mac` en `.github/workflows/release.yml`).

En el Editor de Unity en un Mac el plugin no está a menos que se compile con `build.sh` y se copie
`obj/MatteStudioCamera.bundle` a `Assets/Plugins/macOS/` (sin subirlo al repo); sin él, Matte Studio
funciona pero no manda imagen a la cámara.

## Qué necesita el Apple Developer Program (99 USD/año)

| Para | ¿Hace falta la cuenta de pago? |
|---|---|
| Compilar todo (`build.sh`, CI) | No. Firma ad hoc. |
| Abrir MatteStudio.app (sin la cámara) | No. Ad hoc + quitar la cuarentena (clic derecho > Abrir o `xattr -dr com.apple.quarantine`). |
| **Activar la Camera Extension** en un Mac normal | **Sí.** La app necesita el permiso `com.apple.developer.system-extension.install`, que es restringido: solo lo da un perfil de aprovisionamiento, y los equipos gratuitos (Personal Team) no tienen la capacidad *System Extension*. Además, una extensión firmada con Developer ID tiene que estar **notarizada** o macOS no la carga. |
| Distribuirla a otros sin avisos de Gatekeeper | Sí: firma Developer ID + notarización (`notarytool`) de las dos apps. |
| Probarla sin cuenta | Solo en un Mac propio con **SIP desactivado** (arranque en Recovery, `csrutil disable`) y `systemextensionsctl developer on`: Apple dice que así no se comprueban la notarización ni la ubicación. Aun así, el permiso restringido sin perfil puede hacer que AMFI mate la app; puede hacer falta además el boot-arg `amfi_get_out_of_my_way=1`. Hay informes de que en versiones recientes ni así carga. No es algo para los usuarios. |

Con la cuenta, para publicarla firmada:

1. En developer.apple.com: App IDs `com.aleixferre.mattestudio.camera` (capacidades *System Extension*
   y *App Groups*) y `com.aleixferre.mattestudio.camera.extension` (*App Groups*); el App Group
   `<TEAMID>.com.aleixferre.mattestudio.camera`; dos perfiles "Developer ID" (uno por App ID); un
   certificado "Developer ID Application".
2. `SIGN_IDENTITY="Developer ID Application: … (TEAMID)" TEAM_ID=TEAMID APP_PROFILE=app.provisionprofile EXT_PROFILE=ext.provisionprofile ./build.sh 1.2.3`
3. Firmar `MatteStudio.app` con la misma identidad (`SIGN_IDENTITY=… installer/package-unix.sh mac …`
   ya lo hace), con hardened runtime, y notarizar el zip: `xcrun notarytool submit … --wait` y
   `xcrun stapler staple` en las dos apps.
4. En CI serían secretos nuevos (certificado .p12 y su contraseña, perfiles, clave de API de App Store
   Connect para notarytool). Aún no están en el workflow.

Sin la cuenta, las releases de macOS llevan Matte Studio y la app de la cámara firmadas ad hoc: compilan
y Matte Studio se abre, pero la cámara no se puede activar en un Mac normal.

## Probarlo en un Mac (con la cuenta, o con SIP desactivado)

1. Copiar `MatteStudio.app` y `Matte Studio Camera.app` a /Applications. Abrir "Matte Studio Camera",
   "Install camera" y aprobarla en Ajustes del Sistema > Privacidad y seguridad (macOS 15: General >
   Ítems de inicio y extensiones > Extensiones de cámara).
2. `systemextensionsctl list` debe mostrarla `[activated enabled]`.
3. Con Matte Studio cerrado, FaceTime o Photo Booth con "Matte Studio Camera" muestran la pantalla de espera.
   Abriendo Matte Studio aparece la escena.
4. Registro de la extensión: `log stream --predicate 'subsystem == "com.aleixferre.mattestudio.camera"'`.
5. Quitarla: "Uninstall camera" en la app (o `systemextensionsctl uninstall <TEAMID> com.aleixferre.mattestudio.camera.extension` con SIP desactivado).
