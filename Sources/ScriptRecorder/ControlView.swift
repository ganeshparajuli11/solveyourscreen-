import SwiftUI
import ScreenCaptureKit

struct ControlView: View {
    @EnvironmentObject var recorder: Recorder
    @EnvironmentObject var store: TextStore

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("What to record").font(.headline)

            Picker("", selection: $recorder.mode) {
                ForEach(CaptureMode.allCases) { mode in
                    Text(mode.rawValue).tag(mode)
                }
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .disabled(recorder.isRecording)

            sourcePicker
                .disabled(recorder.isRecording)

            Toggle("Record my microphone", isOn: $recorder.recordMicrophone)
                .disabled(recorder.isRecording)
            Toggle("Record computer sound", isOn: $recorder.recordSystemAudio)
                .disabled(recorder.isRecording)

            Divider()

            Text("Helpers (you see them, the video doesn't)").font(.headline)
            HStack {
                Button {
                    PanelController.shared.showScript()
                } label: {
                    Label("Script", systemImage: "text.alignleft")
                }
                Button {
                    PanelController.shared.placeScriptUnderCamera()
                } label: {
                    Label("Put script under camera", systemImage: "web.camera")
                }
                Button {
                    PanelController.shared.showNotes()
                } label: {
                    Label("Notes", systemImage: "note.text")
                }
            }
            Toggle("Start scrolling the script when recording starts", isOn: $store.autoScrollOnRecord)
            Toggle("Open the script right under the camera", isOn: $store.placeUnderCameraOnOpen)

            Divider()

            HStack(spacing: 12) {
                Button {
                    Task {
                        if recorder.isRecording {
                            await recorder.stop()
                        } else {
                            await recorder.start()
                        }
                    }
                } label: {
                    Label(recorder.isRecording ? "Stop Recording" : "Start Recording",
                          systemImage: recorder.isRecording ? "stop.fill" : "record.circle")
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent)
                .tint(recorder.isRecording ? .gray : .red)
                .controlSize(.large)
                .keyboardShortcut("r", modifiers: [.command, .shift])
                .disabled(recorder.isBusy)

                if let started = recorder.recordingStartedAt {
                    TimelineView(.periodic(from: started, by: 1)) { context in
                        Text(Self.format(context.date.timeIntervalSince(started)))
                            .font(.system(.title3, design: .monospaced))
                            .foregroundStyle(.red)
                    }
                }
            }
            Text("Shortcut: ⇧⌘R starts and stops. You can also use the menu bar icon.")
                .font(.caption)
                .foregroundStyle(.secondary)

            if let url = recorder.lastRecordingURL {
                HStack {
                    Text("Saved: \(url.lastPathComponent)")
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Spacer()
                    Button("Show in Finder") {
                        NSWorkspace.shared.activateFileViewerSelecting([url])
                    }
                }
                .font(.callout)
            }

            if let error = recorder.errorMessage {
                VStack(alignment: .leading, spacing: 6) {
                    Text(error)
                        .foregroundStyle(.red)
                        .fixedSize(horizontal: false, vertical: true)
                    if recorder.showPermissionHelp {
                        HStack {
                            Button("Open Privacy Settings") { recorder.openPrivacySettings() }
                            Button("Try Again") { Task { await recorder.refresh() } }
                        }
                    }
                }
                .font(.callout)
            }
        }
        .padding(20)
        .frame(width: 460)
        .task { await recorder.refresh() }
    }

    @ViewBuilder
    private var sourcePicker: some View {
        switch recorder.mode {
        case .fullScreen:
            Picker("Screen", selection: $recorder.selectedDisplayID) {
                ForEach(recorder.displays, id: \.displayID) { display in
                    Text(recorder.name(for: display)).tag(display.displayID)
                }
            }
        case .window:
            HStack {
                Picker("Window", selection: $recorder.selectedWindowID) {
                    Text("Choose a window…").tag(CGWindowID(0))
                    ForEach(recorder.windows, id: \.windowID) { window in
                        Text(recorder.name(for: window)).tag(window.windowID)
                    }
                }
                Button {
                    Task { await recorder.refresh() }
                } label: {
                    Image(systemName: "arrow.clockwise")
                }
                .help("Refresh the window list")
            }
        case .region:
            HStack {
                Button("Select area…") { recorder.selectRegion() }
                if let r = recorder.region {
                    Text("\(Int(r.width)) × \(Int(r.height)) points (red dashed box)")
                        .foregroundStyle(.secondary)
                } else {
                    Text("No area selected yet").foregroundStyle(.secondary)
                }
            }
        }
    }

    private static func format(_ seconds: TimeInterval) -> String {
        let s = Int(seconds)
        return String(format: "%02d:%02d", s / 60, s % 60)
    }
}
