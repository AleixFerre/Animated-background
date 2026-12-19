# Cámara virtual "Fondo animado"

La imagen final de Unity (escena + persona) sale como una cámara web de Windows llamada
**Fondo animado**, sin OBS. Se elige en Teams como cualquier otra cámara.

- `UnityCaptureFilter64.dll`: filtro DirectShow de [Unity Capture](https://github.com/schellingb/UnityCapture)
  (Bernhard Schelling, licencia MIT, ver `LICENSE-UnityCapture.txt`), compilado desde `Source/` con un
  cambio: mientras Unity no envía imagen muestra `Source/art/idle.png` (las islas desenfocadas, una
  cámara tachada y "Fondo animado") en vez de sus patrones de prueba de colores. `streams.*` son las
  DirectShow base classes de Microsoft que trae Unity Capture.
- `Source/build.bat`: recompila la DLL (necesita Visual Studio con C++) en `Source/obj/`. Para
  cambiar la pantalla de espera: `python Source/art/make_idle.py Source/art/islands.png Source/art/idle.png`,
  recompilar y copiar la DLL aquí (si alguna aplicación la tiene abierta, renombrar antes la vieja).
- `Instalar.bat`: lo registra con ese nombre. Una sola vez; pide permisos de administrador.
  Si se mueve el proyecto de carpeta, hay que volver a ejecutarlo.
- `Desinstalar.bat`: lo quita.

Unity le entrega los fotogramas desde `Assets/Shared/Scripts/VirtualCamera.cs`, escribiendo en la
memoria compartida que lee el filtro. No usa el plugin nativo de Unity Capture, que solo funciona
con DirectX 11 (el proyecto usa DirectX 12).

Si la aplicación que abre la cámara muestra "Fondo animado · Esperando imagen…", Unity no está en
marcha.
