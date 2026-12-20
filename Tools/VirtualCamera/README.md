# Cámara virtual "Matte Studio Camera"

La imagen final de Unity (escena + persona) sale como una cámara web de Windows llamada
**Matte Studio Camera**, sin OBS. Se elige en Teams como cualquier otra cámara.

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
