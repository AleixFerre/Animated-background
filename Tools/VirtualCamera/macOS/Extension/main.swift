// Punto de entrada de la Camera Extension: publica el proveedor y se queda esperando.
import CoreMediaIO
import Foundation

let providerSource = CameraProviderSource(clientQueue: nil)
CMIOExtensionProvider.startService(provider: providerSource.provider)
CFRunLoopRun()
