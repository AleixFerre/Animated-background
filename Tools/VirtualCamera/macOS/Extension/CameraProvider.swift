// Camera Extension de CoreMediaIO (macOS 12.3+) que crea la cámara "Matte Studio Camera".
//
// Un dispositivo con dos streams:
// - source: lo que ven Teams, Zoom, FaceTime... (1280x720 UYVY '2vuy' a 30 fps).
// - sink: por donde Matte Studio (el plugin MatteStudioCamera.bundle) le entrega los fotogramas.
// Cada fotograma que llega por el sink sale enseguida por el source. Si Matte Studio no manda nada
// durante un segundo, sale la pantalla de espera (idle.png, la misma que en Windows).
// Cuántas aplicaciones leen la cámara se publica en la propiedad 'vcon' del stream source, que
// Matte Studio consulta para no dibujar cuando nadie la usa.

import Accelerate
import CoreMediaIO
import Foundation
import IOKit.audio
import os.log

let cameraName = "Matte Studio Camera"
let frameWidth: Int32 = 1280
let frameHeight: Int32 = 720
let frameRate: Int32 = 30
let idleAfterNanoseconds: UInt64 = 1_000_000_000

// Propiedad propia: número de aplicaciones leyendo la cámara, como texto ("0", "1"...).
// El nombre codifica selector 'vcon', ámbito global y elemento 0.
let clientsProperty = CMIOExtensionProperty(rawValue: "4cc_vcon_glob_0000")

let cameraLog = OSLog(subsystem: "com.aleixferre.mattestudio.camera", category: "extension")

func hostTimeNanoseconds() -> UInt64 {
    UInt64(CMClockGetTime(CMClockGetHostTimeClock()).seconds * Double(NSEC_PER_SEC))
}

// MARK: - Proveedor

class CameraProviderSource: NSObject, CMIOExtensionProviderSource {
    private(set) var provider: CMIOExtensionProvider!
    private var deviceSource: CameraDeviceSource!

    init(clientQueue: DispatchQueue?) {
        super.init()
        provider = CMIOExtensionProvider(source: self, clientQueue: clientQueue)
        deviceSource = CameraDeviceSource()
        do {
            try provider.addDevice(deviceSource.device)
        } catch {
            fatalError("No se pudo añadir el dispositivo: \(error.localizedDescription)")
        }
    }

    func connect(to client: CMIOExtensionClient) throws {}
    func disconnect(from client: CMIOExtensionClient) {}

    var availableProperties: Set<CMIOExtensionProperty> { [.providerManufacturer] }

    func providerProperties(forProperties properties: Set<CMIOExtensionProperty>) throws -> CMIOExtensionProviderProperties {
        let providerProperties = CMIOExtensionProviderProperties(dictionary: [:])
        if properties.contains(.providerManufacturer) {
            providerProperties.manufacturer = "Matte Studio"
        }
        return providerProperties
    }

    func setProviderProperties(_ providerProperties: CMIOExtensionProviderProperties) throws {}
}

// MARK: - Dispositivo

class CameraDeviceSource: NSObject, CMIOExtensionDeviceSource {
    private(set) var device: CMIOExtensionDevice!
    private var source: SourceStream!
    private var sink: SinkStream!

    private let queue = DispatchQueue(label: "mattestudio.camera.frames", qos: .userInteractive)
    private var idleTimer: DispatchSourceTimer?
    private var formatDescription: CMFormatDescription!
    private var idleFrame: CVPixelBuffer?
    private var lastFrameTime: UInt64 = 0
    private(set) var clients = 0

    override init() {
        super.init()
        // UUID fijos: así el sistema reconoce la misma cámara entre versiones.
        device = CMIOExtensionDevice(localizedName: cameraName,
                                     deviceID: UUID(uuidString: "6F2C3E52-7B9A-4C1D-9E0F-56A1B2C3D401")!,
                                     legacyDeviceID: nil, source: self)
        CMVideoFormatDescriptionCreate(allocator: kCFAllocatorDefault, codecType: kCVPixelFormatType_422YpCbCr8,
                                       width: frameWidth, height: frameHeight, extensions: nil,
                                       formatDescriptionOut: &formatDescription)
        let duration = CMTime(value: 1, timescale: frameRate)
        let format = CMIOExtensionStreamFormat(formatDescription: formatDescription, maxFrameDuration: duration,
                                               minFrameDuration: duration, validFrameDurations: nil)
        source = SourceStream(device: self, format: format,
                              streamID: UUID(uuidString: "6F2C3E52-7B9A-4C1D-9E0F-56A1B2C3D402")!)
        sink = SinkStream(device: self, format: format,
                          streamID: UUID(uuidString: "6F2C3E52-7B9A-4C1D-9E0F-56A1B2C3D403")!)
        do {
            try device.addStream(source.stream)
            try device.addStream(sink.stream)
        } catch {
            fatalError("No se pudieron añadir los streams: \(error.localizedDescription)")
        }
        idleFrame = makeIdleFrame()
    }

    var availableProperties: Set<CMIOExtensionProperty> { [.deviceTransportType, .deviceModel] }

    func deviceProperties(forProperties properties: Set<CMIOExtensionProperty>) throws -> CMIOExtensionDeviceProperties {
        let deviceProperties = CMIOExtensionDeviceProperties(dictionary: [:])
        if properties.contains(.deviceTransportType) {
            deviceProperties.transportType = kIOAudioDeviceTransportTypeVirtual
        }
        if properties.contains(.deviceModel) {
            deviceProperties.model = cameraName
        }
        return deviceProperties
    }

    func setDeviceProperties(_ deviceProperties: CMIOExtensionDeviceProperties) throws {}

    // Una aplicación empieza o deja de leer la cámara.
    func sourceStarted() {
        queue.async {
            self.clients = 1
            self.source.notifyClients(1)
            let timer = DispatchSource.makeTimerSource(flags: .strict, queue: self.queue)
            timer.schedule(deadline: .now(), repeating: 1.0 / Double(frameRate), leeway: .milliseconds(2))
            timer.setEventHandler { [weak self] in self?.sendIdleIfNeeded() }
            timer.resume()
            self.idleTimer = timer
        }
    }

    func sourceStopped() {
        queue.async {
            self.clients = 0
            self.source.notifyClients(0)
            self.idleTimer?.cancel()
            self.idleTimer = nil
        }
    }

    // Fotograma de Matte Studio: sale tal cual (con la hora de ahora) si alguien mira la cámara.
    func received(_ sampleBuffer: CMSampleBuffer) {
        guard let pixelBuffer = CMSampleBufferGetImageBuffer(sampleBuffer),
              CVPixelBufferGetWidth(pixelBuffer) == Int(frameWidth),
              CVPixelBufferGetHeight(pixelBuffer) == Int(frameHeight),
              CVPixelBufferGetPixelFormatType(pixelBuffer) == kCVPixelFormatType_422YpCbCr8 else { return }
        queue.async {
            self.lastFrameTime = hostTimeNanoseconds()
            if self.clients > 0 { self.send(pixelBuffer) }
        }
    }

    private func sendIdleIfNeeded() {
        guard hostTimeNanoseconds() - lastFrameTime > idleAfterNanoseconds, let idleFrame = idleFrame else { return }
        send(idleFrame)
    }

    private func send(_ pixelBuffer: CVPixelBuffer) {
        let now = hostTimeNanoseconds()
        var timing = CMSampleTimingInfo(duration: CMTime(value: 1, timescale: frameRate),
                                        presentationTimeStamp: CMTime(value: CMTimeValue(now), timescale: 1_000_000_000),
                                        decodeTimeStamp: .invalid)
        var sampleBuffer: CMSampleBuffer?
        let status = CMSampleBufferCreateForImageBuffer(allocator: kCFAllocatorDefault, imageBuffer: pixelBuffer,
                                                        dataReady: true, makeDataReadyCallback: nil, refcon: nil,
                                                        formatDescription: formatDescription, sampleTiming: &timing,
                                                        sampleBufferOut: &sampleBuffer)
        guard status == noErr, let sampleBuffer = sampleBuffer else { return }
        source.stream.send(sampleBuffer, discontinuity: [], hostTimeInNanoseconds: now)
    }

    // La pantalla de espera: idle.png de Resources, escalada y pasada a UYVY con vImage.
    // Si no está, un gris oscuro.
    private func makeIdleFrame() -> CVPixelBuffer? {
        var pixelBuffer: CVPixelBuffer?
        let attributes: NSDictionary = [kCVPixelBufferIOSurfacePropertiesKey: [:]]
        guard CVPixelBufferCreate(kCFAllocatorDefault, Int(frameWidth), Int(frameHeight), kCVPixelFormatType_422YpCbCr8,
                                  attributes as CFDictionary, &pixelBuffer) == kCVReturnSuccess,
              let buffer = pixelBuffer else { return nil }
        CVBufferSetAttachment(buffer, kCVImageBufferYCbCrMatrixKey, kCVImageBufferYCbCrMatrix_ITU_R_601_4, .shouldPropagate)
        CVPixelBufferLockBaseAddress(buffer, [])
        defer { CVPixelBufferUnlockBaseAddress(buffer, []) }
        let base = CVPixelBufferGetBaseAddress(buffer)!
        let rowBytes = CVPixelBufferGetBytesPerRow(buffer)

        // Gris oscuro: U=128 Y=40 V=128 Y=40.
        let gray: [UInt8] = [128, 40, 128, 40]
        for i in stride(from: 0, to: rowBytes * Int(frameHeight), by: 4) {
            base.storeBytes(of: gray[0], toByteOffset: i, as: UInt8.self)
            base.storeBytes(of: gray[1], toByteOffset: i + 1, as: UInt8.self)
            base.storeBytes(of: gray[2], toByteOffset: i + 2, as: UInt8.self)
            base.storeBytes(of: gray[3], toByteOffset: i + 3, as: UInt8.self)
        }

        guard let url = Bundle.main.url(forResource: "idle", withExtension: "png"),
              let provider = CGDataProvider(url: url as CFURL),
              let image = CGImage(pngDataProviderSource: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent),
              let context = CGContext(data: nil, width: Int(frameWidth), height: Int(frameHeight), bitsPerComponent: 8,
                                      bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Big.rawValue)
        else {
            os_log(.error, log: cameraLog, "No se pudo cargar idle.png")
            return buffer
        }
        context.interpolationQuality = .high
        context.draw(image, in: CGRect(x: 0, y: 0, width: Int(frameWidth), height: Int(frameHeight)))

        var argb = vImage_Buffer(data: context.data, height: vImagePixelCount(frameHeight),
                                 width: vImagePixelCount(frameWidth), rowBytes: context.bytesPerRow)
        var uyvy = vImage_Buffer(data: base, height: vImagePixelCount(frameHeight),
                                 width: vImagePixelCount(frameWidth), rowBytes: rowBytes)
        var range = vImage_YpCbCrPixelRange(Yp_bias: 16, CbCr_bias: 128, YpRangeMax: 235, CbCrRangeMax: 240,
                                            YpMax: 235, YpMin: 16, CbCrMax: 240, CbCrMin: 16)
        var conversion = vImage_ARGBToYpCbCr()
        guard vImageConvert_ARGBToYpCbCr_GenerateConversion(kvImage_ARGBToYpCbCrMatrix_ITU_R_601_4, &range, &conversion,
                                                            kvImageARGB8888, kvImage422CbYpCrYp8,
                                                            vImage_Flags(kvImageNoFlags)) == kvImageNoError
        else { return buffer }
        let permuteMap: [UInt8] = [0, 1, 2, 3] // el contexto ya está en ARGB
        _ = vImageConvert_ARGB8888To422CbYpCrYp8(&argb, &uyvy, &conversion, permuteMap, vImage_Flags(kvImageNoFlags))
        return buffer
    }
}

// MARK: - Stream source (lo que ven las aplicaciones)

class SourceStream: NSObject, CMIOExtensionStreamSource {
    private(set) var stream: CMIOExtensionStream!
    private unowned let device: CameraDeviceSource
    private let format: CMIOExtensionStreamFormat

    init(device: CameraDeviceSource, format: CMIOExtensionStreamFormat, streamID: UUID) {
        self.device = device
        self.format = format
        super.init()
        stream = CMIOExtensionStream(localizedName: cameraName, streamID: streamID, direction: .source,
                                     clockType: .hostTime, source: self)
    }

    var formats: [CMIOExtensionStreamFormat] { [format] }

    var availableProperties: Set<CMIOExtensionProperty> {
        [.streamActiveFormatIndex, .streamFrameDuration, clientsProperty]
    }

    func streamProperties(forProperties properties: Set<CMIOExtensionProperty>) throws -> CMIOExtensionStreamProperties {
        let streamProperties = CMIOExtensionStreamProperties(dictionary: [:])
        if properties.contains(.streamActiveFormatIndex) {
            streamProperties.activeFormatIndex = 0
        }
        if properties.contains(.streamFrameDuration) {
            streamProperties.frameDuration = CMTime(value: 1, timescale: frameRate)
        }
        if properties.contains(clientsProperty) {
            streamProperties.setPropertyState(CMIOExtensionPropertyState<AnyObject>(value: String(device.clients) as NSString),
                                              forProperty: clientsProperty)
        }
        return streamProperties
    }

    func setStreamProperties(_ streamProperties: CMIOExtensionStreamProperties) throws {}

    func notifyClients(_ count: Int) {
        stream.notifyPropertiesChanged([clientsProperty: CMIOExtensionPropertyState<AnyObject>(value: String(count) as NSString)])
    }

    func authorizedToStartStream(for client: CMIOExtensionClient) -> Bool { true }

    func startStream() throws { device.sourceStarted() }

    func stopStream() throws { device.sourceStopped() }
}

// MARK: - Stream sink (por donde llegan los fotogramas de Matte Studio)

class SinkStream: NSObject, CMIOExtensionStreamSource {
    private(set) var stream: CMIOExtensionStream!
    private unowned let device: CameraDeviceSource
    private let format: CMIOExtensionStreamFormat
    private var client: CMIOExtensionClient?
    private var running = false

    init(device: CameraDeviceSource, format: CMIOExtensionStreamFormat, streamID: UUID) {
        self.device = device
        self.format = format
        super.init()
        stream = CMIOExtensionStream(localizedName: cameraName + " Input", streamID: streamID, direction: .sink,
                                     clockType: .hostTime, source: self)
    }

    var formats: [CMIOExtensionStreamFormat] { [format] }

    var availableProperties: Set<CMIOExtensionProperty> {
        [.streamActiveFormatIndex, .streamFrameDuration, .streamSinkBufferQueueSize, .streamSinkBuffersRequiredForStartup]
    }

    func streamProperties(forProperties properties: Set<CMIOExtensionProperty>) throws -> CMIOExtensionStreamProperties {
        let streamProperties = CMIOExtensionStreamProperties(dictionary: [:])
        if properties.contains(.streamActiveFormatIndex) {
            streamProperties.activeFormatIndex = 0
        }
        if properties.contains(.streamFrameDuration) {
            streamProperties.frameDuration = CMTime(value: 1, timescale: frameRate)
        }
        if properties.contains(.streamSinkBufferQueueSize) {
            streamProperties.sinkBufferQueueSize = 1
        }
        if properties.contains(.streamSinkBuffersRequiredForStartup) {
            streamProperties.sinkBuffersRequiredForStartup = 1
        }
        return streamProperties
    }

    func setStreamProperties(_ streamProperties: CMIOExtensionStreamProperties) throws {}

    // Solo Matte Studio escribe en el sink; se guarda quién es para leer sus fotogramas.
    func authorizedToStartStream(for client: CMIOExtensionClient) -> Bool {
        self.client = client
        return true
    }

    func startStream() throws {
        guard let client = client else { return }
        running = true
        consume(from: client)
    }

    func stopStream() throws {
        running = false
    }

    private func consume(from client: CMIOExtensionClient) {
        guard running else { return }
        stream.consumeSampleBuffer(from: client) { [weak self] sampleBuffer, sequenceNumber, _, _, _ in
            guard let self = self else { return }
            guard let sampleBuffer = sampleBuffer else {
                // Aún no hay fotograma (o Matte Studio se fue): se vuelve a pedir en un momento.
                DispatchQueue.global(qos: .userInteractive).asyncAfter(deadline: .now() + .milliseconds(10)) {
                    self.consume(from: client)
                }
                return
            }
            self.device.received(sampleBuffer)
            let output = CMIOExtensionScheduledOutput(sequenceNumber: sequenceNumber,
                                                      hostTimeInNanoseconds: hostTimeNanoseconds())
            self.stream.notifyScheduledOutputChanged(output)
            self.consume(from: client)
        }
    }
}
