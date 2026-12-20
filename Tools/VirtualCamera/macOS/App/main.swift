// "Matte Studio Camera.app": la app que instala y quita la Camera Extension (macOS solo deja
// activar una extensión del sistema desde la app que la lleva dentro, y esa app tiene que estar
// en /Applications). Una ventana con dos botones; nada más.

import AppKit
import SystemExtensions

let extensionID = "com.aleixferre.mattestudio.camera.extension"

final class Controller: NSObject, NSApplicationDelegate, OSSystemExtensionRequestDelegate {
    private var window: NSWindow!
    private let status = NSTextField(wrappingLabelWithString: "")

    func applicationDidFinishLaunching(_ notification: Notification) {
        let install = NSButton(title: "Install camera", target: self, action: #selector(installCamera))
        let uninstall = NSButton(title: "Uninstall camera", target: self, action: #selector(uninstallCamera))
        install.keyEquivalent = "\r"
        let title = NSTextField(labelWithString: "Matte Studio Camera")
        title.font = .boldSystemFont(ofSize: 15)
        let text = NSTextField(wrappingLabelWithString:
            "Installs the \"Matte Studio Camera\" virtual camera. Do it once; then open Matte Studio and choose " +
            "\"Matte Studio Camera\" in Teams, Zoom, Meet or FaceTime.")
        let buttons = NSStackView(views: [install, uninstall])
        let stack = NSStackView(views: [title, text, buttons, status])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 20, right: 20)
        stack.translatesAutoresizingMaskIntoConstraints = false

        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 440, height: 200),
                          styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "Matte Studio Camera"
        window.contentView = NSView()
        window.contentView!.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: window.contentView!.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: window.contentView!.trailingAnchor),
            stack.topAnchor.constraint(equalTo: window.contentView!.topAnchor),
            stack.bottomAnchor.constraint(equalTo: window.contentView!.bottomAnchor),
            text.widthAnchor.constraint(equalToConstant: 400),
            status.widthAnchor.constraint(equalToConstant: 400),
        ])
        window.center()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)

        if !Bundle.main.bundlePath.hasPrefix("/Applications/") {
            show("Move this app to the Applications folder first: macOS only installs cameras from there.")
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    @objc private func installCamera() {
        show("Installing…")
        let request = OSSystemExtensionRequest.activationRequest(forExtensionWithIdentifier: extensionID, queue: .main)
        request.delegate = self
        OSSystemExtensionManager.shared.submitRequest(request)
    }

    @objc private func uninstallCamera() {
        show("Uninstalling…")
        let request = OSSystemExtensionRequest.deactivationRequest(forExtensionWithIdentifier: extensionID, queue: .main)
        request.delegate = self
        OSSystemExtensionManager.shared.submitRequest(request)
    }

    private func show(_ message: String) { status.stringValue = message }

    // MARK: OSSystemExtensionRequestDelegate

    func request(_ request: OSSystemExtensionRequest,
                 actionForReplacingExtension existing: OSSystemExtensionProperties,
                 withExtension ext: OSSystemExtensionProperties) -> OSSystemExtensionRequest.ReplacementAction {
        .replace // otra versión ya instalada: se cambia por esta
    }

    func requestNeedsUserApproval(_ request: OSSystemExtensionRequest) {
        show("Allow it in System Settings → Privacy & Security (on macOS 15: General → Login Items & Extensions → Camera Extensions).")
    }

    func request(_ request: OSSystemExtensionRequest, didFinishWithResult result: OSSystemExtensionRequest.Result) {
        switch result {
        case .completed: show("Done. Open Matte Studio and choose \"Matte Studio Camera\" in your video call app.")
        case .willCompleteAfterReboot: show("Done. Restart the Mac to finish.")
        @unknown default: show("Done.")
        }
    }

    func request(_ request: OSSystemExtensionRequest, didFailWithError error: Error) {
        show("It didn't work: \(error.localizedDescription)")
    }
}

let app = NSApplication.shared
let controller = Controller()
app.delegate = controller
app.setActivationPolicy(.regular)
app.run()
