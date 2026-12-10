import SwiftUI
import AppKit
import ScreenCaptureKit
import GazeCore

/// The compact floating control bar.
struct ControlBarView: View {
    @EnvironmentObject var recorder: Recorder
    @EnvironmentObject var settings: AppSettings
    @EnvironmentObject var camera: CameraController

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 10) {
                if recorder.isRecording {
                    recordingControls
                } else {
                    idleControls
                }
            }
            .padding(.horizontal, 12)
            .frame(height: 56)

            if let problem = currentProblem {
                Divider().opacity(0.5)
                ProblemRow(problem: problem)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 8)
            }
        }
        .fixedSize()
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(.primary.opacity(0.08)))
        .background(WindowConfigurator())
        .task { await recorder.refresh() }
        .onChange(of: recorder.mode) { _, mode in
            if mode == .window { Task { await recorder.refresh() } }
            if mode == .area && recorder.region == nil { recorder.selectRegion() }
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            Task { await recorder.refresh() }
        }
        .animation(.snappy(duration: 0.2), value: recorder.isRecording)
    }

    // MARK: Idle

    @ViewBuilder
    private var idleControls: some View {
        Picker("Source", selection: $recorder.mode) {
            ForEach(CaptureMode.allCases) { mode in
                Image(systemName: mode.symbol)
                    .help("Record a \(mode.title.lowercased())")
                    .tag(mode)
            }
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        .frame(width: 120)

        SourceMenu()
            .frame(width: 150)

        BarDivider()

        IconToggle(isOn: $settings.cameraEnabled, on: "video.fill", off: "video.slash",
                   help: "Camera bubble (shown in the video)")
        IconToggle(isOn: $settings.recordMicrophone, on: "mic.fill", off: "mic.slash",
                   help: "Microphone")
        IconToggle(isOn: $settings.recordSystemAudio, on: "speaker.wave.2.fill", off: "speaker.slash",
                   help: "Computer sound")
        IconToggle(isOn: $settings.eyeTrackingEnabled, on: "eye", off: "eye.slash",
                   help: "Eye tracking: pause the script when you look away, and show eye contact")

        BarDivider()

        helperButtons

        SettingsLink {
            Image(systemName: "gearshape")
                .frame(width: 28, height: 28)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .foregroundStyle(.secondary)
        .help("Settings (⌘,)")

        RecordButton(isCountingDown: recorder.isCountingDown) {
            Task { await recorder.toggle() }
        }
        .disabled(recorder.isBusy)
        .help(recorder.isCountingDown ? "Cancel (⇧⌘R)" : "Start recording (⇧⌘R)")
    }

    // MARK: Recording

    @ViewBuilder
    private var recordingControls: some View {
        Circle()
            .fill(.red)
            .frame(width: 10, height: 10)
            .modifier(Pulse())
        if let started = recorder.recordingStartedAt {
            TimelineView(.periodic(from: started, by: 1)) { context in
                Text(Self.format(context.date.timeIntervalSince(started)))
                    .font(.system(.title3, design: .rounded).monospacedDigit().weight(.medium))
            }
            .frame(minWidth: 64, alignment: .leading)
        }

        BarDivider()
        helperButtons
        BarDivider()

        Button {
            Task { await recorder.stop() }
        } label: {
            Label("Stop", systemImage: "stop.fill")
                .labelStyle(.titleAndIcon)
                .padding(.horizontal, 6)
        }
        .buttonStyle(.borderedProminent)
        .tint(.red)
        .controlSize(.large)
        .disabled(recorder.isBusy)
        .help("Stop and save (⇧⌘R)")
    }

    @ViewBuilder
    private var helperButtons: some View {
        BarButton(symbol: "text.alignleft", help: "Script (never recorded)") {
            PanelController.shared.showScript()
        }
        BarButton(symbol: "note.text", help: "Notes (never recorded)") {
            PanelController.shared.showNotes()
        }
        if settings.eyeTrackingEnabled {
            GazeIndicator(size: 12)
                .frame(width: 20)
        }
    }

    private var currentProblem: Problem? {
        if let message = recorder.errorMessage {
            return Problem(message: message, permission: recorder.permissionProblem)
        }
        if let message = camera.errorMessage, settings.cameraEnabled || settings.eyeTrackingEnabled {
            return Problem(message: message, permission: camera.permissionDenied ? .camera : nil)
        }
        return nil
    }

    static func format(_ seconds: TimeInterval) -> String {
        let s = Int(seconds)
        return s >= 3600
            ? String(format: "%d:%02d:%02d", s / 3600, (s / 60) % 60, s % 60)
            : String(format: "%02d:%02d", s / 60, s % 60)
    }
}

// MARK: - Pieces

struct Problem {
    let message: String
    let permission: PermissionProblem?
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

/// What will be recorded: a display, a window, or an area.
struct SourceMenu: View {
    @EnvironmentObject var recorder: Recorder

    var body: some View {
        Menu {
            switch recorder.mode {
            case .display:
                ForEach(recorder.displays, id: \.displayID) { display in
                    Button(recorder.name(for: display)) { recorder.selectedDisplayID = display.displayID }
                }
            case .window:
                if recorder.windows.isEmpty {
                    Text("No windows found")
                }
                ForEach(recorder.windows, id: \.windowID) { window in
                    Button(recorder.name(for: window)) { recorder.selectedWindowID = window.windowID }
                }
                Divider()
                Button("Refresh List") { Task { await recorder.refresh() } }
            case .area:
                Button("Choose Area…") { recorder.selectRegion() }
            }
        } label: {
            Text(title)
                .lineLimit(1)
                .truncationMode(.middle)
        }
        .menuStyle(.borderlessButton)
        .help(title)
    }

    private var title: String {
        switch recorder.mode {
        case .display:
            if let d = recorder.displays.first(where: { $0.displayID == recorder.selectedDisplayID }) {
                return NSScreen.screens.first { $0.displayID == d.displayID }?.localizedName ?? "Display"
            }
            return "Choose display"
        case .window:
            if let w = recorder.windows.first(where: { $0.windowID == recorder.selectedWindowID }) {
                return recorder.name(for: w)
            }
            return "Choose window"
        case .area:
            if let r = recorder.region { return "Area \(Int(r.width))×\(Int(r.height))" }
            return "Choose area"
        }
    }
}

struct IconToggle: View {
    @Binding var isOn: Bool
    let on: String
    let off: String
    let help: String

    var body: some View {
        Button {
            isOn.toggle()
        } label: {
            Image(systemName: isOn ? on : off)
                .font(.system(size: 14, weight: .medium))
                .frame(width: 30, height: 30)
                .foregroundStyle(isOn ? Color.primary : Color.secondary.opacity(0.7))
                .background(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(isOn ? Color.primary.opacity(0.1) : Color.clear)
                )
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help("\(help): \(isOn ? "on" : "off")")
    }
}

struct BarButton: View {
    let symbol: String
    let help: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 14, weight: .medium))
                .frame(width: 30, height: 30)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .foregroundStyle(.secondary)
        .help(help)
    }
}

struct BarDivider: View {
    var body: some View {
        Rectangle()
            .fill(.primary.opacity(0.12))
            .frame(width: 1, height: 24)
    }
}

struct RecordButton: View {
    let isCountingDown: Bool
    let action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) {
            ZStack {
                Circle()
                    .fill(.red)
                    .frame(width: 36, height: 36)
                    .shadow(color: .red.opacity(hovering ? 0.5 : 0.25), radius: hovering ? 6 : 3)
                if isCountingDown {
                    Image(systemName: "xmark")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundStyle(.white)
                } else {
                    Circle()
                        .strokeBorder(.white.opacity(0.9), lineWidth: 2)
                        .frame(width: 28, height: 28)
                }
            }
            .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .animation(.easeOut(duration: 0.15), value: hovering)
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

/// Green: eye contact · amber: reading the script · hollow: looking away · grey: no face.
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

/// Turns the control bar's window into a borderless, floating, draggable bar.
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
        window.isMovableByWindowBackground = true
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.level = .floating
        window.collectionBehavior.insert(.fullScreenAuxiliary)
        // Backup: the recorder already leaves this whole app out of the video.
        window.sharingType = .none
        window.invalidateShadow()
    }
}
