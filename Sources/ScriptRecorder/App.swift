import SwiftUI
import AppKit

@main
struct ScriptRecorderApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @StateObject private var recorder = Recorder()
    @StateObject private var store = TextStore.shared

    var body: some Scene {
        Window("Script Recorder", id: "main") {
            ControlView()
                .environmentObject(recorder)
                .environmentObject(store)
        }
        .windowResizability(.contentSize)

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
        Button("Show Script") { PanelController.shared.showScript() }
        Button("Place Script Under Camera") { PanelController.shared.placeScriptUnderCamera() }
        Button("Show Notes") { PanelController.shared.showNotes() }
        Button("Open Controls") {
            openWindow(id: "main")
            NSApp.activate(ignoringOtherApps: true)
        }
        Divider()
        Button("Quit Script Recorder") { NSApp.terminate(nil) }
    }
}
