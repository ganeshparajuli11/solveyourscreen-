import SwiftUI
import AppKit
import AVFoundation

/// First-run guide: 1. permissions, 2. write your script, 3. record.
/// Skippable; reopen it from the ••• menu or Help → Welcome Guide.
@MainActor
final class WelcomeController {
    static let shared = WelcomeController()
    private var window: NSWindow?

    func show() {
        if window == nil {
            let w = NSWindow(
                contentRect: NSRect(x: 0, y: 0, width: 520, height: 440),
                styleMask: [.titled, .closable, .fullSizeContentView],
                backing: .buffered,
                defer: false
            )
            w.titleVisibility = .hidden
            w.titlebarAppearsTransparent = true
            w.isMovableByWindowBackground = true
            w.isReleasedWhenClosed = false
            w.level = NSWindow.Level(rawValue: NSWindow.Level.floating.rawValue + 1) // above the main window
            w.sharingType = AppSettings.hiddenFromCapture
            w.contentView = NSHostingView(rootView: WelcomeView { [weak self] in self?.close() })
            w.center()
            window = w
        }
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func close() {
        AppSettings.shared.welcomeShown = true
        window?.orderOut(nil)
    }
}

struct WelcomeView: View {
    let done: () -> Void
    @State private var step = 0

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 6) {
                ForEach(0..<3) { i in
                    Capsule()
                        .fill(i <= step ? Color.red : Color.primary.opacity(0.12))
                        .frame(width: i == step ? 26 : 12, height: 5)
                }
            }
            .animation(.snappy, value: step)
            .padding(.top, 34)

            Group {
                switch step {
                case 0: PermissionsStep()
                case 1: ScriptStep()
                default: RecordStep()
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .padding(.horizontal, 36)
            .padding(.top, 22)
            .transition(.opacity)

            HStack {
                Button("Skip", action: done)
                    .buttonStyle(.borderless)
                    .foregroundStyle(.secondary)
                Spacer()
                if step > 0 {
                    Button("Back") { step -= 1 }
                }
                Button(step == 2 ? "Start Using Script Recorder" : "Next") {
                    if step == 2 { done() } else { step += 1 }
                }
                .buttonStyle(.borderedProminent)
                .tint(.red)
                .keyboardShortcut(.defaultAction)
            }
            .padding(20)
        }
        .frame(width: 520, height: 440)
        .animation(.easeInOut(duration: 0.2), value: step)
    }
}

private struct StepHeader: View {
    let number: Int
    let title: String
    let subtitle: String

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("STEP \(number) OF 3")
                .font(.caption.weight(.semibold))
                .foregroundStyle(.red)
            Text(title).font(.title2.weight(.semibold))
            Text(subtitle).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

private struct PermissionsStep: View {
    @State private var screen = CGPreflightScreenCaptureAccess()
    @State private var camera = AVCaptureDevice.authorizationStatus(for: .video)
    @State private var mic = AVCaptureDevice.authorizationStatus(for: .audio)
    private let timer = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            StepHeader(number: 1, title: "Allow access",
                       subtitle: "macOS asks once. Everything stays on your Mac.")
            VStack(spacing: 8) {
                PermissionRow(icon: "rectangle.dashed.badge.record", title: "Screen Recording",
                              detail: screen ? "Allowed" : "Needed to record your screen",
                              granted: screen,
                              grant: {
                                  _ = CGRequestScreenCaptureAccess()
                                  open("Privacy_ScreenCapture")
                              },
                              extra: screen ? nil : ("Reopen", { Recorder.relaunchApp() }))
                PermissionRow(icon: "video", title: "Camera",
                              detail: label(camera, purpose: "For the camera bubble and eye tracking"),
                              granted: camera == .authorized,
                              grant: { request(.video) })
                PermissionRow(icon: "mic", title: "Microphone",
                              detail: label(mic, purpose: "For your voice"),
                              granted: mic == .authorized,
                              grant: { request(.audio) })
            }
            Text("After allowing Screen Recording, click Reopen so macOS applies it.")
                .font(.caption)
                .foregroundStyle(.secondary)
        }
        .onReceive(timer) { _ in
            screen = CGPreflightScreenCaptureAccess()
            camera = AVCaptureDevice.authorizationStatus(for: .video)
            mic = AVCaptureDevice.authorizationStatus(for: .audio)
        }
    }

    private func label(_ status: AVAuthorizationStatus, purpose: String) -> String {
        switch status {
        case .authorized: "Allowed"
        case .denied, .restricted: "Turned off: open Settings to allow"
        default: purpose
        }
    }

    private func request(_ type: AVMediaType) {
        let status = AVCaptureDevice.authorizationStatus(for: type)
        if status == .notDetermined {
            AVCaptureDevice.requestAccess(for: type) { _ in }
        } else {
            open(type == .video ? "Privacy_Camera" : "Privacy_Microphone")
        }
    }

    private func open(_ anchor: String) {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(anchor)") {
            NSWorkspace.shared.open(url)
        }
    }
}

private struct PermissionRow: View {
    let icon: String
    let title: String
    let detail: String
    let granted: Bool
    let grant: () -> Void
    var extra: (String, () -> Void)? = nil

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: icon)
                .font(.system(size: 15))
                .frame(width: 34, height: 34)
                .background(Circle().fill(Color.primary.opacity(0.07)))
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.callout.weight(.semibold))
                Text(detail).font(.caption).foregroundStyle(granted ? Color.green : Color.secondary)
            }
            Spacer()
            if granted {
                Image(systemName: "checkmark.circle.fill").font(.title3).foregroundStyle(.green)
            } else {
                if let extra {
                    Button(extra.0, action: extra.1)
                }
                Button("Allow", action: grant)
            }
        }
        .padding(10)
        .background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}

private struct ScriptStep: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            StepHeader(number: 2, title: "Write your script and notes",
                       subtitle: "Write, paste or open a .txt of what you want to say, and add notes like the steps to show. While you record, the script scrolls like a teleprompter right under your camera. Neither ever appears in the video.")
            HStack(spacing: 12) {
                Tip(icon: "square.and.pencil", text: "Click Edit Script & Notes in the main window. It saves automatically")
                Tip(icon: "eye", text: "Turn on Eye tracking: the script waits while you look away")
            }
            Button {
                EditorWindow.show()
            } label: {
                Label("Edit Script & Notes", systemImage: "square.and.pencil")
            }
            .controlSize(.large)
        }
    }
}

private struct RecordStep: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            StepHeader(number: 3, title: "Record",
                       subtitle: "Choose Entire screen, Window or Area, then press the red button (or ⇧⌘R from any app). After a 3-2-1 countdown you're live.")
            HStack(spacing: 12) {
                Tip(icon: "pause.circle", text: "Forgot the next step? ⌥⌘P pauses from any app and shows your notes")
                Tip(icon: "folder", text: "Videos are saved to Movies › Script Recorder")
            }
            HStack(spacing: 12) {
                Tip(icon: "video.circle", text: "Turn Camera on for a bubble; off really turns the camera off")
                Tip(icon: "xmark.circle", text: "Hide the window with ×; quit with ⌘Q")
            }
        }
    }
}

private struct Tip: View {
    let icon: String
    let text: String

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: icon).font(.system(size: 15)).foregroundStyle(.red).frame(width: 20)
            Text(text).font(.callout).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
        .padding(12)
        .frame(maxWidth: .infinity, minHeight: 64, alignment: .topLeading)
        .background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}
