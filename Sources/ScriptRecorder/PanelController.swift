import SwiftUI
import AppKit

/// Opens the Script and Notes as floating panels.
/// They float above other apps, follow you across Spaces, and are
/// kept out of every recording this app makes.
@MainActor
final class PanelController {
    static let shared = PanelController()

    private var scriptPanel: NSPanel?
    private var notesPanel: NSPanel?

    func showScript() {
        if scriptPanel == nil {
            let panel = makePanel(
                title: "Script (not recorded)",
                size: NSSize(width: 560, height: 260),
                content: ScriptView(store: TextStore.shared)
            )
            scriptPanel = panel
            if TextStore.shared.placeUnderCameraOnOpen {
                placeScriptUnderCamera()
            } else {
                panel.center()
            }
        }
        scriptPanel?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func showNotes() {
        if notesPanel == nil {
            let panel = makePanel(
                title: "Notes (not recorded)",
                size: NSSize(width: 320, height: 420),
                content: NotesView(store: TextStore.shared)
            )
            // Default spot: right edge of the main screen.
            if let screen = NSScreen.main {
                let v = screen.visibleFrame
                panel.setFrameOrigin(NSPoint(x: v.maxX - 340, y: v.midY - 210))
            }
            notesPanel = panel
        }
        notesPanel?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    /// Puts the script panel at the top-centre of the built-in screen, right
    /// under the webcam, so your eyes stay close to the camera while you read.
    func placeScriptUnderCamera() {
        if scriptPanel == nil { showScript() }
        guard let panel = scriptPanel, let screen = Self.cameraScreen() else { return }
        let visible = screen.visibleFrame // area below the menu bar
        let width = min(max(visible.width * 0.42, 420), 760)
        let height = min(max(visible.height * 0.26, 200), 320)
        let frame = NSRect(
            x: visible.midX - width / 2,
            y: visible.maxY - height, // touching the menu bar, as high as possible
            width: width,
            height: height
        )
        panel.setFrame(frame, display: true, animate: true)
        panel.makeKeyAndOrderFront(nil)
    }

    /// The built-in display has the webcam. Falls back to the main screen.
    private static func cameraScreen() -> NSScreen? {
        NSScreen.screens.first { screen in
            guard let id = screen.displayID else { return false }
            return CGDisplayIsBuiltin(id) != 0
        } ?? NSScreen.main
    }

    private func makePanel<V: View>(title: String, size: NSSize, content: V) -> NSPanel {
        let panel = NSPanel(
            contentRect: NSRect(origin: .zero, size: size),
            styleMask: [.titled, .closable, .resizable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        panel.title = title
        panel.isFloatingPanel = true
        panel.level = .floating
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = false
        panel.isReleasedWhenClosed = false
        // Backup protection: ask macOS not to share this window's pixels.
        // (The main protection is that recordings exclude this app entirely.)
        panel.sharingType = .none
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.contentView = NSHostingView(rootView: content)
        return panel
    }
}

extension NSScreen {
    var displayID: CGDirectDisplayID? {
        (deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value
    }
}
