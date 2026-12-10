import SwiftUI
import AppKit

@main
struct ScriptRecorderApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @StateObject private var recorder = Recorder()
    @StateObject private var settings = AppSettings.shared
    @StateObject private var camera = CameraController.shared

    init() {
        // Must run before any settings are read.
        AppDelegate.migrateOldSettings()
    }

    var body: some Scene {
        Window("Script Recorder", id: "main") {
            ControlBarView()
                .onAppear { AppDelegate.recorder = recorder; HotKeys.shared.install(recorder: recorder) }
                .environmentObject(recorder)
                .environmentObject(settings)
                .environmentObject(camera)
        }
        .windowStyle(.plain)
        .windowBackgroundDragBehavior(.enabled)
        .windowResizability(.contentSize)
        .defaultPosition(.top)
        .commands {
            CommandMenu("Record") {
                Button(recorder.isRecording ? "Stop Recording" : (recorder.isCountingDown ? "Cancel Countdown" : "Start Recording")) {
                    Task { await recorder.toggle() }
                }
                .keyboardShortcut("r", modifiers: [.command, .shift])
                Button(recorder.isPaused ? "Resume Recording" : "Pause Recording") {
                    Task { recorder.isPaused ? await recorder.resume() : await recorder.pause() }
                }
                .keyboardShortcut("p", modifiers: [.command, .option])
                .disabled(!recorder.isRecording)
                Divider()
                Button("Edit Script & Notes…") { EditorWindow.show() }
                    .keyboardShortcut("e", modifiers: [.command, .shift])
                Button("Show Script") { PanelController.shared.showScript() }
                Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
                Button("Show Notes") { PanelController.shared.showNotes() }
                Divider()
                Toggle("Camera Bubble", isOn: $settings.cameraEnabled)
                Toggle("Eye Tracking", isOn: $settings.eyeTrackingEnabled)
                Button("Calibrate Eye Tracking…") { Calibration.shared.begin() }
            }
            CommandGroup(replacing: .help) {
                Button("Welcome Guide") { WelcomeController.shared.show() }
                Button("Script Recorder Website") {
                    NSWorkspace.shared.open(URL(string: "https://ganeshparajuli11.github.io/solveyourscreen-/")!)
                }
            }
            CommandGroup(after: .windowArrangement) {
                Button("Show Script Recorder") { ControlWindow.show() }
                    .keyboardShortcut("0", modifiers: .command)
            }
        }

        Settings {
            SettingsView()
        }

        MenuBarExtra {
            MenuBarContent()
                .environmentObject(recorder)
        } label: {
            Image(systemName: recorder.isRecording ? "record.circle.fill" : "record.circle")
        }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationWillFinishLaunching(_ notification: Notification) {
        // Makes the app show in the Dock even when started as a plain binary.
        NSApp.setActivationPolicy(.regular)
    }

    /// Versions before 2.1 used the bundle ID "local.scriptrecorder.app".
    /// Bring the script, notes and settings over once.
    static func migrateOldSettings() {
        let d = UserDefaults.standard
        guard !d.bool(forKey: "migratedFromLocalID"),
              let old = UserDefaults(suiteName: "local.scriptrecorder.app")?.dictionaryRepresentation() else { return }
        let keys = ["script", "notes", "fontSize", "speed", "autoScrollOnRecord", "placeUnderCameraOnOpen",
                    "recordMicrophone", "recordSystemAudio", "countdownEnabled", "showCursor", "saveFolder",
                    "cameraEnabled", "cameraDeviceID", "bubbleShape", "bubbleSize", "eyeTrackingEnabled",
                    "eyePacingEnabled", "gazeCalibration", "bubbleX", "bubbleY"]
        for key in keys where d.object(forKey: key) == nil {
            if let value = old[key] { d.set(value, forKey: key) }
        }
        d.set(true, forKey: "migratedFromLocalID")
    }

    @MainActor static weak var recorder: Recorder?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.activate(ignoringOtherApps: true)
        MainActor.assumeIsolated {
            CameraController.shared.start()
            // For screenshots of the app only: shows the recording pill without recording.
            if UserDefaults.standard.bool(forKey: "previewRecordingPill") {
                DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                    if let r = AppDelegate.recorder { RecordingPill.shared.show(recorder: r) }
                }
            }
            if !AppSettings.shared.welcomeShown {
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { WelcomeController.shared.show() }
            }
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false // keep running; the Dock or menu bar icon brings the window back
    }

    /// Clicking the Dock icon brings the main window back.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        MainActor.assumeIsolated { ControlWindow.show() }
        return true
    }

    /// Quitting always works: a running recording is stopped and saved first
    /// (with a time limit), the camera is released, then the app exits.
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        MainActor.assumeIsolated {
            let recorder = AppDelegate.recorder
            guard recorder?.isRecording == true || CameraController.shared.isRunning else {
                return .terminateNow
            }
            // Safety net: whatever happens, leave within 8 seconds.
            DispatchQueue.main.asyncAfter(deadline: .now() + 8) { exit(0) }
            Task { @MainActor in
                await recorder?.stopForQuit(timeout: 6)
                CameraController.shared.shutdown()
                NSApp.reply(toApplicationShouldTerminate: true)
            }
            return .terminateLater
        }
    }
}

struct MenuBarContent: View {
    @EnvironmentObject var recorder: Recorder
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        if recorder.isRecording {
            Button("Stop Recording") { Task { await recorder.stop() } }
        } else {
            Button("Start Recording") { Task { await recorder.start() } }
        }
        Divider()
        Button("Show Script Recorder") {
            if ControlWindow.isAvailable { ControlWindow.show() } else { openWindow(id: "main") }
            NSApp.activate(ignoringOtherApps: true)
        }
        Button("Edit Script & Notes…") { EditorWindow.show() }
        Button("Show Script") { PanelController.shared.showScript() }
        Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
        Button("Show Notes") { PanelController.shared.showNotes() }
        Divider()
        SettingsLink { Text("Settings…") }
        Button("Quit Script Recorder") { NSApp.terminate(nil) }
            .keyboardShortcut("q")
    }
}
