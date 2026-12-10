import SwiftUI
import AppKit
import GazeCore

/// A floating panel that belongs to this app (so it's never recorded),
/// doesn't steal focus, and follows you across Spaces.
@MainActor
func makeOverlayPanel(size: NSSize, clickThrough: Bool) -> NSPanel {
    let panel = OverlayPanel(
        contentRect: NSRect(origin: .zero, size: size),
        styleMask: [.borderless, .nonactivatingPanel],
        backing: .buffered,
        defer: false
    )
    panel.isOpaque = false
    panel.backgroundColor = .clear
    panel.hasShadow = false
    panel.level = .statusBar
    panel.hidesOnDeactivate = false
    panel.isReleasedWhenClosed = false
    panel.ignoresMouseEvents = clickThrough
    panel.acceptsClicks = !clickThrough
    panel.sharingType = AppSettings.hiddenFromCapture
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
    return panel
}

/// Borderless panels can't normally become key, which makes their buttons
/// need two clicks. This one can (without activating the app).
final class OverlayPanel: NSPanel {
    var acceptsClicks = false
    override var canBecomeKey: Bool { acceptsClicks }
}

// MARK: - 3-2-1 countdown

final class CountdownModel: ObservableObject {
    @Published var value = 3
}

@MainActor
final class CountdownOverlay {
    private let model = CountdownModel()
    private var panel: NSPanel?
    private var cancelled = false

    /// Shows 3, 2, 1 over the middle of `rect`. Returns false if cancelled.
    func run(over rect: CGRect) async -> Bool {
        cancelled = false
        let size = NSSize(width: 180, height: 180)
        let panel = self.panel ?? makeOverlayPanel(size: size, clickThrough: true)
        panel.contentView = NSHostingView(rootView: CountdownView(model: model))
        panel.setFrame(NSRect(x: rect.midX - size.width / 2, y: rect.midY - size.height / 2,
                              width: size.width, height: size.height), display: true)
        self.panel = panel

        for n in [3, 2, 1] {
            model.value = n
            panel.orderFrontRegardless()
            for _ in 0..<9 {
                try? await Task.sleep(for: .milliseconds(100))
                if cancelled { break }
            }
            if cancelled { break }
        }
        panel.orderOut(nil)
        // Give the window server a moment so the countdown is surely gone from the first frame.
        try? await Task.sleep(for: .milliseconds(80))
        return !cancelled
    }

    func cancel() { cancelled = true }
}

struct CountdownView: View {
    @ObservedObject var model: CountdownModel

    var body: some View {
        ZStack {
            Circle().fill(.ultraThinMaterial)
            Circle().strokeBorder(.white.opacity(0.25), lineWidth: 1)
            VStack(spacing: 2) {
                Text("\(model.value)")
                    .font(.system(size: 84, weight: .semibold, design: .rounded))
                    .contentTransition(.numericText(countsDown: true))
                    .monospacedDigit()
                Text("Press ⇧⌘R to cancel")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
            }
        }
        .environment(\.colorScheme, .dark)
        .padding(6)
        .animation(.snappy, value: model.value)
    }
}

// MARK: - "Saved" toast

@MainActor
final class SavedToast {
    static let shared = SavedToast()
    private var panel: NSPanel?
    private var hideTask: Task<Void, Never>?

    func show(_ url: URL) {
        let size = NSSize(width: 380, height: 84)
        let panel = self.panel ?? makeOverlayPanel(size: size, clickThrough: false)
        panel.contentView = NSHostingView(rootView: SavedToastView(url: url) { [weak self] in self?.hide() })
        if let v = (NSScreen.main ?? NSScreen.screens.first)?.visibleFrame {
            panel.setFrame(NSRect(x: v.maxX - size.width - 16, y: v.maxY - size.height - 16,
                                  width: size.width, height: size.height), display: true)
        }
        panel.orderFrontRegardless()
        self.panel = panel

        hideTask?.cancel()
        hideTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(10))
            if !Task.isCancelled { self?.hide() }
        }
    }

    func hide() {
        hideTask?.cancel()
        panel?.orderOut(nil)
    }
}

struct SavedToastView: View {
    let url: URL
    let close: () -> Void

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: "checkmark.circle.fill")
                .font(.title2)
                .foregroundStyle(.green)
            VStack(alignment: .leading, spacing: 6) {
                Text(url.deletingPathExtension().lastPathComponent)
                    .font(.callout.weight(.semibold))
                    .lineLimit(1)
                    .truncationMode(.middle)
                HStack(spacing: 6) {
                    Button("Show in Finder") {
                        NSWorkspace.shared.activateFileViewerSelecting([url])
                        close()
                    }
                    Button("Copy") {
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.writeObjects([url as NSURL])
                        close()
                    }
                    .help("Copy the video file, ready to paste into Finder, Slack, Mail…")
                    Button("Open") {
                        NSWorkspace.shared.open(url)
                        close()
                    }
                }
                .controlSize(.small)
            }
            Spacer(minLength: 0)
            Button(action: close) {
                Image(systemName: "xmark").font(.caption.weight(.bold))
            }
            .buttonStyle(.plain)
            .foregroundStyle(.secondary)
            .help("Close")
        }
        .padding(.horizontal, 14)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 14))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(.primary.opacity(0.08)))
    }
}

// MARK: - Eye-tracking calibration

final class CalibrationModel: ObservableObject {
    enum Step: Equatable { case lookAtCamera, lookAtMiddle, done, failed }
    @Published var step: Step = .lookAtCamera
    @Published var measuring = false
}

/// Two quick steps: look at the camera, then at the middle of the screen.
/// Stores your personal baseline. Eye tracking works without it, just less precisely.
@MainActor
final class Calibration {
    static let shared = Calibration()
    private let model = CalibrationModel()
    private var panel: NSPanel?
    private var running = false

    func begin() {
        guard !running else { return }
        running = true
        AppSettings.shared.eyeTrackingEnabled = true
        AppSettings.shared.cameraEnabled = true // eye tracking needs the camera
        let panel = self.panel ?? makeOverlayPanel(size: NSSize(width: 360, height: 150), clickThrough: false)
        panel.level = .floating
        panel.contentView = NSHostingView(rootView: CalibrationView(model: model) { [weak self] in self?.close() })
        self.panel = panel
        Task { await run() }
    }

    private func screen() -> NSScreen? {
        NSScreen.screens.first { s in s.displayID.map { CGDisplayIsBuiltin($0) != 0 } ?? false } ?? NSScreen.main
    }

    private func place(atTop: Bool) {
        guard let panel, let v = screen()?.visibleFrame else { return }
        let size = panel.frame.size
        let y = atTop ? v.maxY - size.height - 8 : v.midY - size.height / 2
        panel.setFrameOrigin(NSPoint(x: v.midX - size.width / 2, y: y))
        panel.orderFrontRegardless()
    }

    private func run() async {
        let tracker = GazeTracker.shared

        model.step = .lookAtCamera
        model.measuring = false
        place(atTop: true)
        try? await Task.sleep(for: .seconds(1.5)) // time to read and look
        guard running else { return }
        model.measuring = true
        let camera = await tracker.collectSamples(for: 1.5)
        model.measuring = false
        guard running else { return }

        model.step = .lookAtMiddle
        place(atTop: false)
        try? await Task.sleep(for: .seconds(1.5))
        guard running else { return }
        model.measuring = true
        let middle = await tracker.collectSamples(for: 1.5)
        model.measuring = false
        guard running else { return }

        if let camera, let middle {
            tracker.setCalibration(GazeCalibration(camera: camera, screenMiddle: middle))
            model.step = .done
        } else {
            model.step = .failed
        }
        try? await Task.sleep(for: .seconds(2))
        if running { close() }
    }

    func close() {
        running = false
        GazeTracker.shared.cancelCollection()
        panel?.orderOut(nil)
    }
}

struct CalibrationView: View {
    @ObservedObject var model: CalibrationModel
    let close: () -> Void

    var body: some View {
        VStack(spacing: 10) {
            switch model.step {
            case .lookAtCamera:
                Image(systemName: "arrow.up").font(.title2.weight(.semibold))
                Text("Look at the camera").font(.headline)
                Text(model.measuring ? "Hold still…" : "Step 1 of 2").font(.caption).foregroundStyle(.secondary)
            case .lookAtMiddle:
                Circle().fill(.red).frame(width: 16, height: 16)
                Text("Look at this dot").font(.headline)
                Text(model.measuring ? "Hold still…" : "Step 2 of 2 · the middle of your screen").font(.caption).foregroundStyle(.secondary)
            case .done:
                Image(systemName: "checkmark.circle.fill").font(.title2).foregroundStyle(.green)
                Text("Calibrated").font(.headline)
            case .failed:
                Image(systemName: "face.dashed").font(.title2)
                Text("Couldn't see your face").font(.headline)
                Text("Sit facing the camera in good light and try again.").font(.caption).foregroundStyle(.secondary)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .overlay(alignment: .topTrailing) {
            Button(action: close) { Image(systemName: "xmark").font(.caption.weight(.bold)) }
                .buttonStyle(.plain)
                .foregroundStyle(.secondary)
                .padding(10)
        }
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
        .environment(\.colorScheme, .dark)
    }
}
