import SwiftUI
import AppKit
import ScreenCaptureKit
import AVFoundation

enum CaptureMode: String, CaseIterable, Identifiable {
    case fullScreen = "Full screen"
    case window = "One window"
    case region = "Part of screen"
    var id: String { rawValue }
}

struct RecorderError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

/// Does the actual screen recording with Apple's ScreenCaptureKit.
///
/// The key trick: every recording uses a filter that leaves out this whole app,
/// so the Script panel, Notes panel and control window never appear in the video,
/// even though you can see them on your screen.
@MainActor
final class Recorder: NSObject, ObservableObject {
    @Published var mode: CaptureMode = .fullScreen { didSet { updateRegionBorder() } }
    @Published var displays: [SCDisplay] = []
    @Published var windows: [SCWindow] = []
    @Published var selectedDisplayID: CGDirectDisplayID = 0
    @Published var selectedWindowID: CGWindowID = 0
    @Published var region: CGRect? { didSet { updateRegionBorder() } } // global screen coordinates (AppKit)
    @Published var regionDisplayID: CGDirectDisplayID = 0

    @Published var recordMicrophone = true
    @Published var recordSystemAudio = false

    @Published var isRecording = false
    @Published var isBusy = false
    @Published var recordingStartedAt: Date?
    @Published var lastRecordingURL: URL?
    @Published var errorMessage: String?
    @Published var showPermissionHelp = false

    private var stream: SCStream?
    private var recordingOutput: SCRecordingOutput?
    private var pendingURL: URL?
    private let sink = SampleSink()
    private let sinkQueue = DispatchQueue(label: "ScriptRecorder.samples")
    private let regionSelector = RegionSelector()
    private let regionBorder = RegionBorder()

    // MARK: - Lists of screens and windows

    func refresh() async {
        do {
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            let myPID = ProcessInfo.processInfo.processIdentifier
            displays = content.displays
            windows = content.windows
                .filter { w in
                    w.owningApplication?.processID != myPID
                        && w.windowLayer == 0
                        && w.frame.width > 80 && w.frame.height > 80
                        && w.owningApplication != nil
                }
                .sorted { name(for: $0).localizedCaseInsensitiveCompare(name(for: $1)) == .orderedAscending }

            if !displays.contains(where: { $0.displayID == selectedDisplayID }) {
                selectedDisplayID = displays.first?.displayID ?? 0
            }
            if !windows.contains(where: { $0.windowID == selectedWindowID }) {
                selectedWindowID = 0
            }
            showPermissionHelp = false
            if errorMessage?.hasPrefix("Screen Recording permission") == true { errorMessage = nil }
        } catch {
            showPermissionHelp = true
            errorMessage = "Screen Recording permission is needed. Turn on \"Script Recorder\" in System Settings → Privacy & Security → Screen & System Audio Recording, then quit and reopen the app."
        }
    }

    func name(for display: SCDisplay) -> String {
        let screenName = NSScreen.screens.first { $0.displayID == display.displayID }?.localizedName ?? "Display"
        return "\(screenName) (\(display.width)×\(display.height))"
    }

    func name(for window: SCWindow) -> String {
        let app = window.owningApplication?.applicationName ?? "Unknown app"
        if let title = window.title, !title.isEmpty { return "\(app) – \(title)" }
        return app
    }

    func openPrivacySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") {
            NSWorkspace.shared.open(url)
        }
    }

    // MARK: - Region

    func selectRegion() {
        regionSelector.begin { [weak self] selection in
            guard let self, let selection else { return }
            self.regionDisplayID = selection.displayID
            self.region = selection.rect
        }
    }

    private func updateRegionBorder() {
        if mode == .region, let region {
            regionBorder.show(around: region)
        } else {
            regionBorder.hide()
        }
    }

    // MARK: - Start / stop

    func start() async {
        guard !isRecording, !isBusy else { return }
        isBusy = true
        defer { isBusy = false }
        errorMessage = nil

        do {
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            let myPID = ProcessInfo.processInfo.processIdentifier
            let thisApp = content.applications.filter { $0.processID == myPID }

            let config = SCStreamConfiguration()
            let filter: SCContentFilter

            switch mode {
            case .fullScreen:
                guard let display = content.displays.first(where: { $0.displayID == selectedDisplayID }) ?? content.displays.first else {
                    throw RecorderError(message: "No screen found to record.")
                }
                filter = SCContentFilter(display: display, excludingApplications: thisApp, exceptingWindows: [])
                let scale = CGFloat(filter.pointPixelScale)
                config.width = Self.even(filter.contentRect.width * scale)
                config.height = Self.even(filter.contentRect.height * scale)

            case .window:
                guard let window = content.windows.first(where: { $0.windowID == selectedWindowID }) else {
                    throw RecorderError(message: "Choose a window to record first (press the refresh button if it's missing).")
                }
                // Captures only that window's own pixels, so anything on top of it
                // (like the Script panel) is never included.
                filter = SCContentFilter(desktopIndependentWindow: window)
                let scale = CGFloat(filter.pointPixelScale)
                config.width = Self.even(filter.contentRect.width * scale)
                config.height = Self.even(filter.contentRect.height * scale)

            case .region:
                guard let region else {
                    throw RecorderError(message: "Click \"Select area…\" and drag over the part of the screen you want to record.")
                }
                guard let display = content.displays.first(where: { $0.displayID == regionDisplayID }),
                      let screen = NSScreen.screens.first(where: { $0.displayID == regionDisplayID }) else {
                    throw RecorderError(message: "The screen with the selected area isn't available. Select the area again.")
                }
                filter = SCContentFilter(display: display, excludingApplications: thisApp, exceptingWindows: [])
                let f = screen.frame
                // AppKit counts y from the bottom; ScreenCaptureKit counts from the top.
                config.sourceRect = CGRect(
                    x: region.minX - f.minX,
                    y: f.maxY - region.maxY,
                    width: region.width,
                    height: region.height
                )
                let scale = CGFloat(filter.pointPixelScale)
                config.width = Self.even(region.width * scale)
                config.height = Self.even(region.height * scale)
            }

            config.showsCursor = true
            config.minimumFrameInterval = CMTime(value: 1, timescale: 60)
            config.queueDepth = 6
            config.capturesAudio = recordSystemAudio
            config.excludesCurrentProcessAudio = true
            config.captureMicrophone = recordMicrophone

            let url = try Self.newRecordingURL()
            let outputConfig = SCRecordingOutputConfiguration()
            outputConfig.outputURL = url
            outputConfig.outputFileType = .mov
            outputConfig.videoCodecType = .h264

            let output = SCRecordingOutput(configuration: outputConfig, delegate: self)
            let stream = SCStream(filter: filter, configuration: config, delegate: self)
            try stream.addStreamOutput(sink, type: .screen, sampleHandlerQueue: sinkQueue)
            if recordSystemAudio {
                try stream.addStreamOutput(sink, type: .audio, sampleHandlerQueue: sinkQueue)
            }
            if recordMicrophone {
                try stream.addStreamOutput(sink, type: .microphone, sampleHandlerQueue: sinkQueue)
            }
            try stream.addRecordingOutput(output)
            try await stream.startCapture()

            self.stream = stream
            self.recordingOutput = output
            self.pendingURL = url
            isRecording = true
            recordingStartedAt = Date()

            if TextStore.shared.autoScrollOnRecord {
                TextStore.shared.isScrolling = true
            }
        } catch {
            stream = nil
            recordingOutput = nil
            errorMessage = "Couldn't start recording: \(error.localizedDescription)"
            if (error as NSError).code == SCStreamError.Code.userDeclined.rawValue {
                showPermissionHelp = true
            }
        }
    }

    func stop() async {
        guard let stream, !isBusy else { return }
        isBusy = true
        defer { isBusy = false }
        do {
            try await stream.stopCapture()
        } catch {
            errorMessage = "Problem while stopping: \(error.localizedDescription)"
        }
        finishUp()
        TextStore.shared.isScrolling = false
    }

    private func finishUp() {
        stream = nil
        recordingOutput = nil
        isRecording = false
        recordingStartedAt = nil
    }

    // MARK: - Helpers

    private static func even(_ value: CGFloat) -> Int {
        max(2, Int(value.rounded()) & ~1)
    }

    private static func newRecordingURL() throws -> URL {
        let movies = FileManager.default.urls(for: .moviesDirectory, in: .userDomainMask)[0]
        let folder = movies.appendingPathComponent("Script Recorder", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd 'at' HH.mm.ss"
        return folder.appendingPathComponent("Recording \(formatter.string(from: Date())).mov")
    }
}

// MARK: - ScreenCaptureKit callbacks

extension Recorder: SCStreamDelegate, SCRecordingOutputDelegate {
    nonisolated func stream(_ stream: SCStream, didStopWithError error: Error) {
        Task { @MainActor in
            self.errorMessage = "Recording stopped: \(error.localizedDescription)"
            self.finishUp()
            TextStore.shared.isScrolling = false
        }
    }

    nonisolated func recordingOutput(_ recordingOutput: SCRecordingOutput, didFailWithError error: Error) {
        Task { @MainActor in
            self.errorMessage = "Saving the video failed: \(error.localizedDescription)"
        }
    }

    nonisolated func recordingOutputDidFinishRecording(_ recordingOutput: SCRecordingOutput) {
        Task { @MainActor in
            if let url = self.pendingURL {
                self.lastRecordingURL = url
                self.pendingURL = nil
            }
        }
    }
}

/// ScreenCaptureKit wants at least one output attached; the file itself is
/// written by SCRecordingOutput, so this just ignores the frames.
final class SampleSink: NSObject, SCStreamOutput {
    func stream(_ stream: SCStream, didOutputSampleBuffer sampleBuffer: CMSampleBuffer, of type: SCStreamOutputType) {}
}
