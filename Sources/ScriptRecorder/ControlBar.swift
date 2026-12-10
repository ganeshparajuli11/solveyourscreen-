import SwiftUI
import AppKit
import ScreenCaptureKit
import GazeCore

/// The main window: pick what to record, switch helpers on or off, press Record.
/// It hides itself while recording (a small pill takes over) and is never in the video.
struct ControlBarView: View {
    @EnvironmentObject var recorder: Recorder
    @EnvironmentObject var settings: AppSettings
    @EnvironmentObject var camera: CameraController

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            header

            VStack(alignment: .leading, spacing: 8) {
                SectionLabel("What do you want to record?")
                HStack(spacing: 8) {
                    ForEach(CaptureMode.allCases) { mode in
                        SourceTile(mode: mode, selected: recorder.mode == mode) { choose(mode) }
                    }
                }
                SourceDetail()
            }

            VStack(alignment: .leading, spacing: 8) {
                SectionLabel("Options")
                LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                    OptionToggle(title: "Camera", detail: "Bubble in the video", on: "video.fill", off: "video.slash", isOn: $settings.cameraEnabled)
                    OptionToggle(title: "Microphone", detail: "Your voice", on: "mic.fill", off: "mic.slash", isOn: $settings.recordMicrophone)
                    OptionToggle(title: "Computer audio", detail: "Sounds from apps", on: "speaker.wave.2.fill", off: "speaker.slash", isOn: $settings.recordSystemAudio)
                    OptionToggle(title: "Eye tracking", detail: settings.cameraEnabled ? "Script waits if you look away" : "Needs Camera on", on: "eye", off: "eye.slash", isOn: $settings.eyeTrackingEnabled)
                    OptionToggle(title: "Script", detail: "Never in the video", on: "text.alignleft", off: "text.alignleft", isOn: $settings.showScriptWhileRecording)
                    OptionToggle(title: "Countdown", detail: "3-2-1 before recording", on: "timer", off: "timer", isOn: $settings.countdownEnabled)
                }
            }

            EditTextButton(store: TextStore.shared)

            StartButton(isCountingDown: recorder.isCountingDown, busy: recorder.isBusy) {
                Task { await recorder.toggle() }
            }

            Text("Works from any app: ⇧⌘R start / stop · ⌥⌘P pause / resume")
                .font(.caption)
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity)
                .padding(.top, -6)

            if let problem = currentProblem {
                ProblemRow(problem: problem)
                    .padding(10)
                    .background(Color.orange.opacity(0.1), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
            }
        }
        .padding(16)
        .frame(width: 452)
        .fixedSize(horizontal: false, vertical: true)
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 20, style: .continuous).strokeBorder(.primary.opacity(0.08)))
        .background(WindowConfigurator())
        .task { await recorder.refresh() }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            Task { await recorder.refresh() }
        }
    }

    private var header: some View {
        HStack(spacing: 10) {
            ZStack {
                RoundedRectangle(cornerRadius: 7, style: .continuous).fill(Color(white: 0.12))
                Circle().fill(.red).frame(width: 11, height: 11)
                Circle().strokeBorder(.white.opacity(0.9), lineWidth: 1.5).frame(width: 15, height: 15)
            }
            .frame(width: 26, height: 26)
            Text("Script Recorder").font(.headline)
            Spacer()
            if settings.eyeTrackingEnabled {
                GazeIndicator(size: 10)
            }
            MoreMenu()
            Button {
                ControlWindow.hide()
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 11, weight: .bold))
                    .frame(width: 24, height: 24)
                    .background(Color.primary.opacity(0.08), in: Circle())
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .foregroundStyle(.secondary)
            .help("Hide (click the Dock or menu bar icon to bring it back)")
        }
    }

    private func choose(_ mode: CaptureMode) {
        recorder.mode = mode
        switch mode {
        case .window: Task { await recorder.refresh() }
        case .area: recorder.selectRegion()
        case .display: break
        }
    }

    private var currentProblem: Problem? {
        if let message = recorder.errorMessage {
            return Problem(message: message, permission: recorder.permissionProblem)
        }
        if let message = camera.errorMessage, settings.cameraEnabled {
            return Problem(message: message, permission: camera.permissionDenied ? .camera : nil)
        }
        return nil
    }

    static func format(_ seconds: TimeInterval) -> String {
        let s = Int(max(0, seconds))
        return s >= 3600
            ? String(format: "%d:%02d:%02d", s / 3600, (s / 60) % 60, s % 60)
            : String(format: "%02d:%02d", s / 60, s % 60)
    }
}

// MARK: - Pieces

struct SectionLabel: View {
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View {
        Text(text)
            .font(.subheadline.weight(.medium))
            .foregroundStyle(.secondary)
    }
}

struct SourceTile: View {
    let mode: CaptureMode
    let selected: Bool
    let action: () -> Void
    @State private var hovering = false

    private var title: String {
        switch mode {
        case .display: "Entire screen"
        case .window: "Window"
        case .area: "Area"
        }
    }

    var body: some View {
        Button(action: action) {
            VStack(spacing: 6) {
                Image(systemName: mode.symbol)
                    .font(.system(size: 22, weight: .regular))
                    .frame(height: 26)
                Text(title).font(.callout.weight(.medium))
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 12)
            .foregroundStyle(selected ? Color.accentColor : Color.primary)
            .background(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .fill(selected ? Color.accentColor.opacity(0.14) : Color.primary.opacity(hovering ? 0.08 : 0.05))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .strokeBorder(selected ? Color.accentColor.opacity(0.8) : Color.clear, lineWidth: 1.5)
            )
            .contentShape(RoundedRectangle(cornerRadius: 12))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// The second line under the tiles: which display, which window, or which area.
struct SourceDetail: View {
    @EnvironmentObject var recorder: Recorder

    var body: some View {
        switch recorder.mode {
        case .display:
            HStack {
                Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
                if recorder.displays.count > 1 {
                    Picker("Display", selection: $recorder.selectedDisplayID) {
                        ForEach(recorder.displays, id: \.displayID) { d in
                            Text(recorder.name(for: d)).tag(d.displayID)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
                } else {
                    Text(displayName).foregroundStyle(.secondary)
                }
                Spacer()
            }
            .font(.callout)
        case .window:
            WindowList()
        case .area:
            HStack {
                if let r = recorder.region {
                    Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
                    Text("Area \(Int(r.width)) × \(Int(r.height)) (red dashed outline)").foregroundStyle(.secondary)
                } else {
                    Image(systemName: "hand.draw").foregroundStyle(.secondary)
                    Text("Drag over the part of the screen to record").foregroundStyle(.secondary)
                }
                Spacer()
                Button(recorder.region == nil ? "Choose Area" : "Change") { recorder.selectRegion() }
                    .controlSize(.small)
            }
            .font(.callout)
        }
    }

    private var displayName: String {
        guard let d = recorder.displays.first(where: { $0.displayID == recorder.selectedDisplayID }) else {
            return "Your screen"
        }
        return recorder.name(for: d)
    }
}

/// A short visual list of open windows (app icon + title).
struct WindowList: View {
    @EnvironmentObject var recorder: Recorder

    var body: some View {
        VStack(spacing: 0) {
            if recorder.windows.isEmpty {
                Text("No windows found. Open the app you want to record, then refresh.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, minHeight: 60)
            } else {
                ScrollView {
                    LazyVStack(spacing: 2) {
                        ForEach(recorder.windows, id: \.windowID) { window in
                            row(window)
                        }
                    }
                    .padding(4)
                }
                .frame(height: min(CGFloat(recorder.windows.count) * 34 + 8, 180))
            }
            Divider()
            HStack {
                Text(recorder.selectedWindowID == 0 ? "Pick a window" : "Only this window is recorded")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                Spacer()
                Button {
                    Task { await recorder.refresh() }
                } label: {
                    Label("Refresh", systemImage: "arrow.clockwise").font(.caption)
                }
                .buttonStyle(.borderless)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
        }
        .background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
    }

    private func row(_ window: SCWindow) -> some View {
        let selected = window.windowID == recorder.selectedWindowID
        let app = window.owningApplication
        return Button {
            recorder.selectedWindowID = window.windowID
        } label: {
            HStack(spacing: 8) {
                Image(nsImage: Self.icon(for: app))
                    .resizable()
                    .frame(width: 20, height: 20)
                Text(app?.applicationName ?? "App").font(.callout.weight(.medium)).lineLimit(1)
                if let title = window.title, !title.isEmpty {
                    Text(title).font(.callout).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                }
                Spacer(minLength: 4)
                if selected {
                    Image(systemName: "checkmark").font(.caption.weight(.bold)).foregroundStyle(Color.accentColor)
                }
            }
            .padding(.horizontal, 8)
            .frame(height: 30)
            .background(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .fill(selected ? Color.accentColor.opacity(0.15) : Color.clear)
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private static func icon(for app: SCRunningApplication?) -> NSImage {
        if let pid = app?.processID, let running = NSRunningApplication(processIdentifier: pid), let icon = running.icon {
            return icon
        }
        return NSWorkspace.shared.icon(for: .application)
    }
}

struct OptionToggle: View {
    let title: String
    let detail: String
    let on: String
    let off: String
    @Binding var isOn: Bool

    var body: some View {
        Button {
            isOn.toggle()
        } label: {
            HStack(spacing: 10) {
                Image(systemName: isOn ? on : off)
                    .font(.system(size: 13, weight: .medium))
                    .frame(width: 28, height: 28)
                    .foregroundStyle(isOn ? Color.white : Color.secondary)
                    .background(Circle().fill(isOn ? Color.accentColor : Color.primary.opacity(0.08)))
                VStack(alignment: .leading, spacing: 1) {
                    Text(title).font(.callout.weight(.medium))
                    Text(detail).font(.caption2).foregroundStyle(.secondary).lineLimit(1)
                }
                Spacer(minLength: 0)
            }
            .padding(8)
            .background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help("\(title): \(isOn ? "on" : "off")")
        .accessibilityLabel(title)
        .accessibilityValue(isOn ? "On" : "Off")
    }
}

/// Opens the Script & Notes window, so you can write before recording.
struct EditTextButton: View {
    @ObservedObject var store: TextStore
    @State private var hovering = false

    private var summary: String {
        let n = store.script.split(whereSeparator: { $0.isWhitespace }).count
        return n == 0 ? "Empty" : "\(n.formatted()) words"
    }

    var body: some View {
        Button { EditorWindow.show() } label: {
            HStack(spacing: 10) {
                Image(systemName: "square.and.pencil")
                    .font(.body.weight(.semibold))
                    .foregroundStyle(Color.accentColor)
                Text("Edit Script & Notes")
                    .font(.body.weight(.semibold))
                Spacer()
                Text(summary)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                Image(systemName: "chevron.right")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.tertiary)
            }
            .padding(.horizontal, 14)
            .frame(height: 40)
            .background(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .fill(.primary.opacity(hovering ? 0.10 : 0.06))
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .help("Write, paste or open your script and notes, and rehearse with the teleprompter")
    }
}

struct StartButton: View {
    let isCountingDown: Bool
    let busy: Bool
    let action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) {
            HStack(spacing: 10) {
                if isCountingDown {
                    Image(systemName: "xmark")
                    Text("Cancel")
                } else {
                    ZStack {
                        Circle().fill(.white).frame(width: 14, height: 14)
                        Circle().fill(Color.red).frame(width: 9, height: 9)
                    }
                    Text("Start Recording")
                }
                Spacer()
                Text("⇧⌘R")
                    .font(.callout.weight(.medium))
                    .opacity(0.7)
            }
            .font(.body.weight(.semibold))
            .foregroundStyle(.white)
            .padding(.horizontal, 16)
            .frame(height: 44)
            .background(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .fill(Color.red.opacity(hovering ? 1 : 0.9))
            )
            .shadow(color: .red.opacity(hovering ? 0.35 : 0.2), radius: hovering ? 8 : 4, y: 2)
            .contentShape(RoundedRectangle(cornerRadius: 12))
        }
        .buttonStyle(.plain)
        .disabled(busy)
        .opacity(busy ? 0.6 : 1)
        .onHover { hovering = $0 }
        .animation(.easeOut(duration: 0.15), value: hovering)
    }
}

struct MoreMenu: View {
    @EnvironmentObject var recorder: Recorder

    var body: some View {
        Menu {
            Button("Edit Script & Notes…") { EditorWindow.show() }
            Button("Show Script") { PanelController.shared.showScript() }
            Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
            Button("Show Notes") { PanelController.shared.showNotes() }
            Divider()
            Button("Open Recordings Folder") {
                let folder = AppSettings.shared.saveFolder
                try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
                NSWorkspace.shared.open(folder)
            }
            Button("Calibrate Eye Tracking…") { Calibration.shared.begin() }
            Button("Welcome Guide") { WelcomeController.shared.show() }
            Divider()
            SettingsLink { Text("Settings…") }
            Divider()
            Button("Hide Window") { ControlWindow.hide() }
            Button("Quit Script Recorder") { NSApp.terminate(nil) }
        } label: {
            Image(systemName: "ellipsis")
                .font(.system(size: 12, weight: .bold))
                .frame(width: 24, height: 24)
                .background(Color.primary.opacity(0.08), in: Circle())
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .fixedSize()
        .foregroundStyle(.secondary)
        .help("More")
    }
}

struct Problem {
    let message: String
    let permission: PermissionProblem?
}

/// Keeps a handle on the main window so it can be hidden and brought back
/// (instead of being destroyed), e.g. from the Dock icon.
@MainActor
enum ControlWindow {
    static weak var window: NSWindow?

    static func hide() { window?.orderOut(nil) }

    static func show() {
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    static var isAvailable: Bool { window != nil }
}

/// Turns the main window into a borderless, floating, draggable card.
struct WindowConfigurator: NSViewRepresentable {
    func makeNSView(context: Context) -> NSView {
        let view = NSView()
        DispatchQueue.main.async { Self.configure(view.window) }
        return view
    }

    func updateNSView(_ nsView: NSView, context: Context) {
        DispatchQueue.main.async { nsView.window?.invalidateShadow() }
    }

    static func configure(_ window: NSWindow?) {
        guard let window, !(window is NSPanel) else { return }
        ControlWindow.window = window
        window.isMovableByWindowBackground = true
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.level = .floating
        window.collectionBehavior.insert(.fullScreenAuxiliary)
        window.isReleasedWhenClosed = false
        // Backup: the recorder already leaves this whole app out of the video.
        window.sharingType = AppSettings.hiddenFromCapture
        window.invalidateShadow()
        keepOnScreen(window)
    }

    /// A saved position from an older, smaller window can leave part of it off screen.
    static func keepOnScreen(_ window: NSWindow) {
        guard let visible = (window.screen ?? NSScreen.main)?.visibleFrame else { return }
        let frame = window.frame
        if !visible.contains(frame) {
            let x = min(max(frame.minX, visible.minX + 8), visible.maxX - frame.width - 8)
            let y = min(max(frame.minY, visible.minY + 8), visible.maxY - frame.height - 8)
            window.setFrameOrigin(NSPoint(x: x, y: y))
        }
    }
}

struct ProblemRow: View {
    @EnvironmentObject var recorder: Recorder
    let problem: Problem

    var body: some View {
        HStack(alignment: .top, spacing: 8) {
            Image(systemName: "exclamationmark.triangle.fill")
                .foregroundStyle(.orange)
            Text(problem.message)
                .font(.callout)
                .lineLimit(4)
                .frame(width: 430, alignment: .leading)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
            if let permission = problem.permission {
                VStack(alignment: .trailing, spacing: 4) {
                    Button("Open Settings") { recorder.openPrivacySettings(for: permission) }
                    if permission == .screen {
                        Button("Reopen") { recorder.relaunch() }
                            .help("Restart Script Recorder so macOS applies the permission")
                    }
                }
                .controlSize(.small)
            }
            Button {
                recorder.errorMessage = nil
                recorder.permissionProblem = nil
                Task { await recorder.refresh() }
                if problem.permission == .camera { CameraController.shared.update() }
            } label: {
                Image(systemName: "xmark")
            }
            .buttonStyle(.plain)
            .foregroundStyle(.secondary)
            .help("Dismiss and try again")
        }
    }
}
struct Pulse: ViewModifier {
    @State private var on = false
    func body(content: Content) -> some View {
        content
            .opacity(on ? 0.35 : 1)
            .animation(.easeInOut(duration: 0.8).repeatForever(autoreverses: true), value: on)
            .onAppear { on = true }
    }
}
struct GazeIndicator: View {
    @ObservedObject private var gaze = GazeTracker.shared
    @ObservedObject private var camera = CameraController.shared
    var size: CGFloat = 10

    var body: some View {
        ZStack {
            switch state {
            case .eyeContact:
                Circle().fill(.green)
            case .reading:
                Circle().fill(Color.orange)
            case .away:
                Circle().strokeBorder(Color.orange, lineWidth: 2)
            case .noFace:
                Circle().fill(Color.secondary.opacity(0.5))
            }
        }
        .frame(width: size, height: size)
        .shadow(color: state == .eyeContact ? .green.opacity(0.6) : .clear, radius: 3)
        .animation(.easeOut(duration: 0.2), value: state)
        .help(helpText)
        .accessibilityLabel(helpText)
    }

    private var state: GazeZone {
        camera.isRunning ? gaze.output.zone : .noFace
    }

    private var helpText: String {
        switch state {
        case .eyeContact: "Eye contact: you're looking at the camera"
        case .reading: "Reading: you're looking at the script area"
        case .away: "Looking away"
        case .noFace: camera.isRunning ? "No face found" : "Eye tracking is waiting for the camera"
        }
    }
}
