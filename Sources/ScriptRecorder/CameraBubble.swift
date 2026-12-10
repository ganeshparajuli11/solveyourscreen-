import AppKit
import AVFoundation
import Combine

/// The floating camera bubble. Unlike the script and notes, it IS recorded:
/// the recorder adds it back into the video on purpose.
///
/// Drag it anywhere. Right-click it to change shape or size, or to hide it.
/// (Controls are in a right-click menu rather than drawn on the bubble,
/// because anything drawn on the bubble would end up in the video.)
@MainActor
final class CameraBubble: NSObject, NSWindowDelegate {
    static let shared = CameraBubble()

    private var panel: BubblePanel?
    private var bubbleView: BubbleView?
    private var cancellables: Set<AnyCancellable> = []
    private let margin: CGFloat = 24

    private override init() {
        super.init()
        let s = AppSettings.shared
        s.$bubbleShape.combineLatest(s.$bubbleSize)
            .dropFirst()
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.applyShape() }
            .store(in: &cancellables)
    }

    var isVisible: Bool { panel?.isVisible == true }

    /// The bubble's window number, for ScreenCaptureKit.
    var windowID: CGWindowID? {
        guard let panel, panel.isVisible else { return nil }
        return CGWindowID(panel.windowNumber)
    }

    var frame: CGRect? { panel?.frame }

    func update() {
        if AppSettings.shared.cameraEnabled && CameraController.shared.isRunning {
            show()
        } else {
            hide()
        }
    }

    private func show() {
        if panel == nil { makePanel() }
        applyShape()
        panel?.orderFrontRegardless()
        bubbleView?.refreshMirroring()
    }

    private func hide() {
        panel?.orderOut(nil)
    }

    /// Moves the bubble inside `rect` (AppKit screen coordinates) if it isn't
    /// already fully inside, placing it in the bottom-left corner.
    func snap(into rect: CGRect) {
        guard let panel, panel.isVisible else { return }
        let f = panel.frame
        if rect.contains(f) { return }
        let m = min(margin, max(0, (rect.width - f.width) / 2), max(0, (rect.height - f.height) / 2))
        panel.setFrameOrigin(NSPoint(x: rect.minX + m, y: rect.minY + m))
        saveOrigin()
    }

    // MARK: - Window

    private func bubbleSize() -> NSSize {
        let h = AppSettings.shared.bubbleSize.points
        switch AppSettings.shared.bubbleShape {
        case .circle: return NSSize(width: h, height: h)
        case .rounded: return NSSize(width: (h * 4 / 3).rounded(), height: h)
        }
    }

    private func makePanel() {
        let size = bubbleSize()
        let origin = savedOrigin(for: size) ?? defaultOrigin(for: size)
        let panel = BubblePanel(
            contentRect: NSRect(origin: origin, size: size),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.level = .floating
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.isMovableByWindowBackground = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        // sharingType stays at the default: the bubble must be capturable.
        panel.delegate = self

        let view = BubbleView(frame: NSRect(origin: .zero, size: size), session: CameraController.shared.session)
        view.menuProvider = { [weak self] in self?.makeMenu() }
        panel.contentView = view
        self.panel = panel
        self.bubbleView = view
    }

    private func applyShape() {
        guard let panel, let view = bubbleView else { return }
        let size = bubbleSize()
        let old = panel.frame
        // Keep the bottom-left corner where it is, but stay on screen.
        var frame = NSRect(origin: old.origin, size: size)
        if let screen = panel.screen ?? NSScreen.main {
            let v = screen.visibleFrame
            frame.origin.x = min(max(frame.minX, v.minX), v.maxX - size.width)
            frame.origin.y = min(max(frame.minY, v.minY), v.maxY - size.height)
        }
        panel.setFrame(frame, display: true)
        view.shape = AppSettings.shared.bubbleShape
        panel.invalidateShadow()
    }

    private func defaultOrigin(for size: NSSize) -> NSPoint {
        let v = (NSScreen.main ?? NSScreen.screens.first)?.visibleFrame ?? .zero
        return NSPoint(x: v.minX + margin, y: v.minY + margin)
    }

    private func savedOrigin(for size: NSSize) -> NSPoint? {
        let d = UserDefaults.standard
        guard d.object(forKey: "bubbleX") != nil else { return nil }
        let p = NSPoint(x: d.double(forKey: "bubbleX"), y: d.double(forKey: "bubbleY"))
        let rect = NSRect(origin: p, size: size)
        // Only reuse it if it's still on a connected screen.
        return NSScreen.screens.contains { $0.frame.intersects(rect) } ? p : nil
    }

    private func saveOrigin() {
        guard let o = panel?.frame.origin else { return }
        UserDefaults.standard.set(Double(o.x), forKey: "bubbleX")
        UserDefaults.standard.set(Double(o.y), forKey: "bubbleY")
    }

    nonisolated func windowDidMove(_ notification: Notification) {
        MainActor.assumeIsolated { saveOrigin() }
    }

    // MARK: - Right-click menu

    private func makeMenu() -> NSMenu {
        let menu = NSMenu()
        let s = AppSettings.shared
        for shape in BubbleShape.allCases {
            let item = NSMenuItem(title: shape.label, action: #selector(pickShape(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = shape.rawValue
            item.state = s.bubbleShape == shape ? .on : .off
            menu.addItem(item)
        }
        menu.addItem(.separator())
        for size in BubbleSize.allCases {
            let item = NSMenuItem(title: size.label, action: #selector(pickSize(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = size.rawValue
            item.state = s.bubbleSize == size ? .on : .off
            menu.addItem(item)
        }
        menu.addItem(.separator())
        let hide = NSMenuItem(title: "Hide Camera", action: #selector(hideCamera), keyEquivalent: "")
        hide.target = self
        menu.addItem(hide)
        return menu
    }

    @objc private func pickShape(_ sender: NSMenuItem) {
        if let raw = sender.representedObject as? String, let shape = BubbleShape(rawValue: raw) {
            AppSettings.shared.bubbleShape = shape
        }
    }

    @objc private func pickSize(_ sender: NSMenuItem) {
        if let raw = sender.representedObject as? String, let size = BubbleSize(rawValue: raw) {
            AppSettings.shared.bubbleSize = size
        }
    }

    @objc private func hideCamera() {
        AppSettings.shared.cameraEnabled = false
    }
}

final class BubblePanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

/// Shows the live camera, mirrored like a mirror, clipped to a circle or rounded rectangle.
final class BubbleView: NSView {
    var menuProvider: (() -> NSMenu?)?
    var shape: BubbleShape = .circle { didSet { needsLayout = true } }

    private let preview: AVCaptureVideoPreviewLayer
    private var observer: NSObjectProtocol?

    init(frame: NSRect, session: AVCaptureSession) {
        preview = AVCaptureVideoPreviewLayer(session: session)
        super.init(frame: frame)
        wantsLayer = true
        let root = CALayer()
        root.masksToBounds = true
        root.backgroundColor = NSColor.black.cgColor
        root.borderColor = NSColor.white.withAlphaComponent(0.9).cgColor
        root.borderWidth = 3
        layer = root
        preview.videoGravity = .resizeAspectFill
        root.addSublayer(preview)

        observer = NotificationCenter.default.addObserver(
            forName: AVCaptureSession.didStartRunningNotification, object: session, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshMirroring() }
        }
    }

    required init?(coder: NSCoder) { fatalError("not used") }

    deinit {
        if let observer { NotificationCenter.default.removeObserver(observer) }
    }

    /// Front cameras look natural mirrored, like a mirror.
    func refreshMirroring() {
        guard let c = preview.connection, c.isVideoMirroringSupported else { return }
        c.automaticallyAdjustsVideoMirroring = false
        c.isVideoMirrored = true
    }

    override func layout() {
        super.layout()
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        preview.frame = bounds
        layer?.cornerRadius = shape == .circle ? min(bounds.width, bounds.height) / 2 : 22
        CATransaction.commit()
        refreshMirroring()
    }

    override var mouseDownCanMoveWindow: Bool { true }

    override func menu(for event: NSEvent) -> NSMenu? {
        menuProvider?()
    }
}
