import SwiftUI
import AppKit
import AVFoundation
import GazeCore

struct SettingsView: View {
    var body: some View {
        TabView {
            GeneralSettings()
                .tabItem { Label("General", systemImage: "gearshape") }
            CameraSettings()
                .tabItem { Label("Camera", systemImage: "video") }
            EyeTrackingSettings()
                .tabItem { Label("Eye Tracking", systemImage: "eye") }
            ScriptSettings()
                .tabItem { Label("Script", systemImage: "text.alignleft") }
        }
        .frame(width: 500)
        .environmentObject(AppSettings.shared)
    }
}

private struct GeneralSettings: View {
    @EnvironmentObject var settings: AppSettings

    var body: some View {
        Form {
            Section("Recording") {
                Toggle("3-2-1 countdown before recording", isOn: $settings.countdownEnabled)
                Toggle("Show the mouse pointer in the video", isOn: $settings.showCursor)
                Toggle("Open the script when recording starts", isOn: $settings.showScriptWhileRecording)
            }
            Section("Quality") {
                Picker("Frame rate", selection: $settings.frameRate) {
                    Text("30 fps (smaller files)").tag(30)
                    Text("60 fps (smooth)").tag(60)
                }
                Picker("Size", selection: $settings.resolution) {
                    ForEach(VideoResolution.allCases) { Text($0.label).tag($0) }
                }
                Toggle("HEVC (about half the file size; plays on recent Macs and phones)", isOn: $settings.useHEVC)
                LabeledContent("Start / stop") { Text("⇧⌘R").monospaced() }
                LabeledContent("Pause / resume") { Text("⌥⌘P").monospaced() }
            }
            Section("Save videos to") {
                HStack {
                    Image(nsImage: NSWorkspace.shared.icon(forFile: settings.saveFolder.path))
                        .resizable()
                        .frame(width: 18, height: 18)
                    Text(settings.saveFolder.path)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Spacer()
                    Button("Choose…", action: chooseFolder)
                }
                if settings.saveFolder != AppSettings.defaultSaveFolder {
                    Button("Use Movies › Script Recorder") { settings.saveFolder = AppSettings.defaultSaveFolder }
                }
            }
            Section {
                Text("The control bar, script, notes, countdown and area outline are never in your videos. Only the camera bubble is, when it's on.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
    }

    private func chooseFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.directoryURL = settings.saveFolder
        panel.prompt = "Choose"
        if panel.runModal() == .OK, let url = panel.url {
            settings.saveFolder = url
        }
    }
}

private struct CameraSettings: View {
    @EnvironmentObject var settings: AppSettings
    @ObservedObject private var camera = CameraController.shared

    var body: some View {
        Form {
            Section {
                Toggle("Show camera bubble in recordings", isOn: $settings.cameraEnabled)
                Picker("Camera", selection: $settings.cameraDeviceID) {
                    Text("Built-in camera").tag("")
                    ForEach(camera.devices) { device in
                        Text(device.name).tag(device.id)
                    }
                }
            }
            Section("Bubble") {
                Picker("Shape", selection: $settings.bubbleShape) {
                    ForEach(BubbleShape.allCases) { Text($0.label).tag($0) }
                }
                .pickerStyle(.segmented)
                Picker("Size", selection: $settings.bubbleSize) {
                    ForEach(BubbleSize.allCases) { Text($0.label).tag($0) }
                }
                .pickerStyle(.segmented)
                Text("Drag the bubble anywhere. Right-click it to change shape or size. When recording starts it moves inside the recorded area if it's outside.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
            if camera.permissionDenied {
                Section {
                    HStack {
                        Text("Camera access is off for Script Recorder.")
                        Spacer()
                        Button("Open Settings") { camera.openPrivacySettings() }
                    }
                }
            }
        }
        .formStyle(.grouped)
        .onAppear { camera.refreshDevices() }
    }
}

private struct EyeTrackingSettings: View {
    @EnvironmentObject var settings: AppSettings
    @ObservedObject private var gaze = GazeTracker.shared
    @ObservedObject private var camera = CameraController.shared

    var body: some View {
        Form {
            Section {
                Toggle("Eye tracking", isOn: $settings.eyeTrackingEnabled)
                Toggle("Pause the script while I look away", isOn: $settings.eyePacingEnabled)
                    .disabled(!settings.eyeTrackingEnabled)
                Text("Uses the camera to notice where you're looking. The script keeps scrolling while you look at the camera or the script, and pauses smoothly when you look away (for example down at your demo). The dot shows eye contact: green = camera, amber = reading, hollow = away, grey = no face. Works with the camera bubble hidden. It gives you feedback; it doesn't change your eyes in the video. Everything stays on your Mac.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
            Section("Live") {
                HStack(spacing: 10) {
                    GazeIndicator(size: 14)
                    Text(zoneText)
                    Spacer()
                    ProgressView(value: gaze.output.eyeContactScore)
                        .frame(width: 120)
                        .help("Eye contact score")
                }
            }
            .disabled(!settings.eyeTrackingEnabled)
            Section("Calibration") {
                HStack {
                    Text(gaze.calibration.isCalibrated ? "Calibrated for you" : "Not calibrated (works, but less precisely)")
                        .foregroundStyle(.secondary)
                    Spacer()
                    if gaze.calibration.isCalibrated {
                        Button("Reset") { gaze.resetCalibration() }
                    }
                    Button("Calibrate…") { Calibration.shared.begin() }
                }
                Text("Takes 5 seconds: look at the camera, then at a dot in the middle of the screen. Recalibrate if you change where you sit.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
    }

    private var zoneText: String {
        guard settings.eyeTrackingEnabled else { return "Off" }
        guard camera.isRunning else { return "Waiting for the camera…" }
        switch gaze.output.zone {
        case .eyeContact: return "Eye contact"
        case .reading: return "Reading the script"
        case .away: return "Looking away"
        case .noFace: return "No face found"
        }
    }
}

private struct ScriptSettings: View {
    @ObservedObject private var store = TextStore.shared

    var body: some View {
        Form {
            Section("Teleprompter") {
                LabeledContent("Text size") {
                    Slider(value: $store.fontSize, in: 14...72) { EmptyView() }
                        .frame(width: 220)
                }
                LabeledContent("Scroll speed") {
                    Slider(value: $store.speed, in: 5...200) { EmptyView() }
                        .frame(width: 220)
                }
                Toggle("Start scrolling when recording starts", isOn: $store.autoScrollOnRecord)
                Toggle("Open the script right under the camera", isOn: $store.placeUnderCameraOnOpen)
            }
            Section {
                Text("Placing the script just under the camera keeps your eyes close to the lens, so viewers feel you're talking to them.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
    }
}
