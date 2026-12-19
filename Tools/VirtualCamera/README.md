# Cámara virtual "Fondo animado"

La imagen final de Unity (escena + persona) sale como una cámara web de Windows llamada
**Fondo animado**, sin OBS. Se elige en Teams como cualquier otra cámara.

- `UnityCaptureFilter64.dll`: filtro DirectShow de [Unity Capture](https://github.com/schellingb/UnityCapture)
  (Bernhard Schelling, licencia MIT, ver `LICENSE-UnityCapture.txt`). Binario oficial del repositorio, sin cambios.
- `Instalar.bat`: lo registra con ese nombre. Una sola vez; pide permisos de administrador.
  Si se mueve el proyecto de carpeta, hay que volver a ejecutarlo.
- `Desinstalar.bat`: lo quita.

Unity le entrega los fotogramas desde `Assets/Shared/Scripts/VirtualCamera.cs`, escribiendo en la
memoria compartida que lee el filtro. No usa el plugin nativo de Unity Capture, que solo funciona
con DirectX 11 (el proyecto usa DirectX 12).

Si la aplicación que abre la cámara muestra rayas verdes y amarillas ("Unity has not started
sending image data"), Unity no está en marcha.
