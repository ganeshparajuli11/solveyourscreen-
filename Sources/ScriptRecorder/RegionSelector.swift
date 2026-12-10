import AppKit

struct RegionSelection {
    let rect: CGRect // global AppKit coordinates
    let displayID: CGDirectDisplayID
}

/// Dims every screen and lets you drag a rectangle. Esc cancels.
@MainActor
final class RegionSelector {
    private var windows: [NSWindow] = []
    private var completion: ((RegionSelection?) -> Void)?

    func begin(completion: @escaping (RegionSelection?) -> Void) {
        guard windows.isEmpty else { return }
        self.completion = completion

        for screen in NSScreen.screens {
            let window = KeyableWindow(
                contentRect: screen.frame,
                styleMask: .borderless,
                backing: .buffered,
                defer: false
            )
            window.setFrame(screen.frame, display: false)
            window.level = .screenSaver
            window.isOpaque = false
            window.backgroundColor = .clear
            window.hasShadow = false
            window.isReleasedWhenClosed = false
            window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

            let view = SelectionView(frame: NSRect(origin: .zero, size: screen.frame.size))
            let screenFrame = screen.frame
            let displayID = screen.displayID ?? 0
            view.onFinish = { [weak self] rectInView in
                guard let self else { return }
                if let r = rectInView {
                    let global = r.offsetBy(dx: screenFrame.minX, dy: screenFrame.minY)
                    self.finish(RegionSelection(rect: global, displayID: displayID))
                } else {
                    self.finish(nil)
                }
            }
            window.contentView = view
            window.makeKeyAndOrderFront(nil)
            windows.append(window)
        }
        NSApp.activate(ignoringOtherApps: true)
        NSCursor.crosshair.push()
    }

    private func finish(_ selection: RegionSelection?) {
        NSCursor.pop()
        let done = windows
        done.forEach { $0.orderOut(nil) }
        // Release the windows after the current mouse event has finished.
        DispatchQueue.main.async { [weak self] in
            self?.windows.removeAll()
        }
        let completion = self.completion
        self.completion = nil
        completion?(selection)
    }
}

final class KeyableWindow: NSWindow {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
}

final class SelectionView: NSView {
    var onFinish: ((NSRect?) -> Void)?
    private var startPoint: NSPoint?
    private var currentPoint: NSPoint?

    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        window?.makeFirstResponder(self)
    }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: .crosshair)
    }

    private var selection: NSRect? {
        guard let s = startPoint, let c = currentPoint else { return nil }
        return NSRect(x: min(s.x, c.x), y: min(s.y, c.y), width: abs(s.x - c.x), height: abs(s.y - c.y))
    }

    override func mouseDown(with event: NSEvent) {
        startPoint = convert(event.locationInWindow, from: nil)
        currentPoint = startPoint
        needsDisplay = true
    }

    override func mouseDragged(with event: NSEvent) {
        currentPoint = convert(event.locationInWindow, from: nil)
        needsDisplay = true
    }

    override func mouseUp(with event: NSEvent) {
        currentPoint = convert(event.locationInWindow, from: nil)
        if let r = selection, r.width >= 20, r.height >= 20 {
            onFinish?(r.integral)
        } else {
            startPoint = nil
            currentPoint = nil
            needsDisplay = true
        }
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Esc
            onFinish?(nil)
        } else {
            super.keyDown(with: event)
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        let dim = NSBezierPath(rect: bounds)
        if let r = selection {
            dim.appendRect(r)
            dim.windingRule = .evenOdd
        }
        NSColor.black.withAlphaComponent(0.4).setFill()
        dim.fill()

        if let r = selection {
            NSColor.systemBlue.setStroke()
            let border = NSBezierPath(rect: r)
            border.lineWidth = 2
            border.stroke()
            drawLabel("\(Int(r.width)) × \(Int(r.height))", at: NSPoint(x: r.minX + 6, y: r.maxY + 6))
        }

        let hint = "Drag to choose the area to record.  Press Esc to cancel."
        let attrs: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: 18, weight: .medium),
            .foregroundColor: NSColor.white
        ]
        let size = hint.size(withAttributes: attrs)
        hint.draw(at: NSPoint(x: bounds.midX - size.width / 2, y: bounds.maxY - 80), withAttributes: attrs)
    }

    private func drawLabel(_ text: String, at point: NSPoint) {
        let attrs: [NSAttributedString.Key: Any] = [
            .font: NSFont.monospacedDigitSystemFont(ofSize: 12, weight: .semibold),
            .foregroundColor: NSColor.white,
            .backgroundColor: NSColor.systemBlue
        ]
        text.draw(at: point, withAttributes: attrs)
    }
}

/// A dashed outline around the chosen area so you know what is being recorded.
/// It belongs to this app, so it is never in the video.
@MainActor
final class RegionBorder {
    private var window: NSWindow?

    func show(around rect: CGRect) {
        hide()
        let frame = rect.insetBy(dx: -4, dy: -4)
        let w = NSWindow(contentRect: frame, styleMask: .borderless, backing: .buffered, defer: false)
        w.isOpaque = false
        w.backgroundColor = .clear
        w.hasShadow = false
        w.ignoresMouseEvents = true
        w.level = .floating
        w.sharingType = .none
        w.isReleasedWhenClosed = false
        w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        w.contentView = BorderView(frame: NSRect(origin: .zero, size: frame.size))
        w.orderFrontRegardless()
        window = w
    }

    func hide() {
        window?.orderOut(nil)
        window = nil
    }
}

final class BorderView: NSView {
    override func draw(_ dirtyRect: NSRect) {
        let path = NSBezierPath(rect: bounds.insetBy(dx: 2, dy: 2))
        path.lineWidth = 2
        path.setLineDash([8, 5], count: 2, phase: 0)
        NSColor.systemRed.setStroke()
        path.stroke()
    }
}
