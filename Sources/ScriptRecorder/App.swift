import SwiftUI
import AppKit

@main
struct ScriptRecorderApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @StateObject private var recorder = Recorder()
    @StateObject private var settings = AppSettings.shared
    @StateObject private var camera = CameraController.shared

    var body: some Scene {
        Window("Script Recorder", id: "main") {
            ControlBarView()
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
                Divider()
                Button("Show Script") { PanelController.shared.showScript() }
                Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
                Button("Show Notes") { PanelController.shared.showNotes() }
                Divider()
                Toggle("Camera Bubble", isOn: $settings.cameraEnabled)
                Toggle("Eye Tracking", isOn: $settings.eyeTrackingEnabled)
                Button("Calibrate Eye Tracking…") { Calibration.shared.begin() }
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

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.activate(ignoringOtherApps: true)
        MainActor.assumeIsolated {
            CameraController.shared.start()
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false // keep running in the menu bar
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
        Button("Show Control Bar") {
            openWindow(id: "main")
            NSApp.activate(ignoringOtherApps: true)
        }
        Button("Show Script") { PanelController.shared.showScript() }
        Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
        Button("Show Notes") { PanelController.shared.showNotes() }
        Divider()
        SettingsLink { Text("Settings…") }
        Button("Quit Script Recorder") { NSApp.terminate(nil) }
    }
}
