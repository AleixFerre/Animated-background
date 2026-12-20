# Cámara virtual "Matte Studio Camera"

La imagen final de Unity (escena + persona) sale como una cámara web llamada **Matte Studio Camera**,
sin OBS. Se elige en Teams como cualquier otra cámara. `Assets/Shared/Scripts/VirtualCamera.cs`
elige la implementación según el sistema:

| Sistema | Cámara | Código en Unity | Aquí |
|---|---|---|---|
| Windows | Filtro DirectShow de Unity Capture | `WindowsVirtualCamera.cs` (memoria compartida, RGBA) | esta carpeta |
| Linux | Dispositivo v4l2loopback | `LinuxVirtualCamera.cs` (write() a /dev/videoN, YUYV) | `Linux/` |
| macOS 12.3+ | Camera Extension de CoreMediaIO | `MacVirtualCamera.cs` + plugin `MatteStudioCamera.bundle` (UYVY) | `macOS/` ([README](macOS/README.md)) |

En Linux y macOS la imagen se pasa a YUV 4:2:2 en la GPU (`YuvPacker.cs`, shader
`Resources/PackYuv422.shader`): la lectura de la GPU ocupa la mitad y la CPU solo copia.
`VirtualCamera.HasConsumer` dice si alguna aplicación está usando la cámara (ver cada sistema).

## Linux

- `Linux/install.sh`: instala v4l2loopback con el gestor de paquetes si falta y crea un dispositivo
  "Matte Studio Camera" (`exclusive_caps=1`, que piden Chrome, Firefox, Teams y Zoom) que vuelve tras
  reiniciar (`/etc/modprobe.d/matte-studio-camera.conf` y `/etc/modules-load.d/matte-studio-camera.conf`).
  `Linux/uninstall.sh` lo quita. El módulo (GPL) es del sistema del usuario; no va en la aplicación.
- Unity busca el dispositivo por su nombre en `/sys/class/video4linux/*/name`, le pone formato YUYV
  del tamaño de la salida (`VIDIOC_S_FMT`) y escribe cada fotograma con `write()`, todo con P/Invoke
  a libc. Con `exclusive_caps=1` las aplicaciones solo ven la cámara después del primer fotograma y
  mientras Matte Studio la tiene abierta.
- HasConsumer: v4l2loopback 0.13 o posterior manda un evento (`V4L2_EVENT_PRI_CLIENT_USAGE`) cuando
  una aplicación empieza o deja de leer en streaming (STREAMON/STREAMOFF, lo que hacen los
  navegadores, Zoom y OBS). Con versiones anteriores (Ubuntu 24.04 trae la 0.12.7) o con lectores
  que usan `read()` no hay forma de saberlo y HasConsumer es siempre true. Si una aplicación se
  cierra de golpe sin STREAMOFF, el módulo puede no avisar.
- Si OBS (u otro programa) ya cargó v4l2loopback con otras opciones, `install.sh` pide cerrarlo para
  recargar el módulo.
- Probarlo a mano en un Linux con GPU (los runners de GitHub no tienen GPU: con render por software
  Matte Studio saca un fotograma cada varios minutos, así que allí solo se comprobó que el
  dispositivo recibe el formato YUYV 1280x720, se anuncia como cámara y ffmpeg lee imágenes válidas):
  1. `sh VirtualCamera/install.sh` y abrir Matte Studio. `v4l2-ctl -d /dev/videoN --all` debe decir
     "Video Capture" y YUYV 1280x720.
  2. `ffplay -f v4l2 /dev/videoN` (o la cámara en Meet/Zoom) muestra la escena.
  3. En `~/.config/unity3d/<empresa>/<producto>/Player.log`: "Matte Studio Camera: /dev/videoN" al
     abrirla y, al abrir/cerrar ffplay, "una aplicación está usando la cámara" / "ninguna aplicación
     usa la cámara" (con v4l2loopback anterior a 0.13 lo dice la búsqueda en /proc, cada 2 s).

## Windows

- `UnityCaptureFilter64.dll`: filtro DirectShow de [Unity Capture](https://github.com/schellingb/UnityCapture)
  (Bernhard Schelling, licencia MIT, ver `LICENSE-UnityCapture.txt`), compilado desde `Source/` con un
  cambio: mientras Unity no envía imagen muestra `Source/art/idle.png` (las islas desenfocadas, una
  cámara tachada, "Matte Studio Camera" y "Waiting for Matte Studio…") en vez de sus patrones de prueba de colores. `streams.*` son las
  DirectShow base classes de Microsoft que trae Unity Capture.
- `Source/build.bat`: recompila la DLL (necesita Visual Studio con C++) en `Source/obj/`. Para
  cambiar la pantalla de espera: `python Source/art/make_idle.py Source/art/islands.png Source/art/idle.png`,
  recompilar y copiar la DLL aquí (si alguna aplicación la tiene abierta, renombrar antes la vieja).
- `Install.bat`: lo registra con ese nombre. Una sola vez; pide permisos de administrador.
  Si se mueve el proyecto de carpeta, hay que volver a ejecutarlo. Van también en el zip portable;
  el instalador (`installer/MatteStudio.iss`) hace lo mismo él solo.
- `Uninstall.bat`: lo quita.

Origen y comprobación: el código es el de https://github.com/schellingb/UnityCapture (MIT) con el
cambio de la pantalla de espera. Las releases no usan la DLL de esta carpeta: GitHub Actions la
compila desde `Source/` (`.github/workflows/release.yml`). La de aquí (para el Editor y los
paquetes locales) es la compilada con `Source/build.bat` el 20-12-2026, SHA-256
`75ae4d6162ccf7e84ab8953a4b36585cd0d07eb78921fab39dc594325d11218c`. MSVC no da compilaciones
idénticas byte a byte, así que la de cada release tiene su propio hash (sale en el log de la build).

Unity le entrega los fotogramas desde `Assets/Shared/Scripts/VirtualCamera.cs`, escribiendo en la
memoria compartida que lee el filtro. No usa el plugin nativo de Unity Capture, que solo funciona
con DirectX 11 (el proyecto usa DirectX 12).

Si la aplicación que abre la cámara muestra "Matte Studio Camera · Waiting for Matte Studio…", Unity no está en
marcha.
