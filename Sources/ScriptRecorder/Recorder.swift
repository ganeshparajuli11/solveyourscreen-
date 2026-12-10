import SwiftUI
import AppKit
import ScreenCaptureKit
@preconcurrency import AVFoundation

enum CaptureMode: String, CaseIterable, Identifiable {
    case display, window, area
    var id: String { rawValue }
    var title: String {
        switch self {
        case .display: "Display"
        case .window: "Window"
        case .area: "Area"
        }
    }
    var symbol: String {
        switch self {
        case .display: "display"
        case .window: "macwindow"
        case .area: "rectangle.dashed"
        }
    }
}

struct RecorderError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

enum PermissionProblem {
    case screen, microphone, camera
}

/// Does the actual screen recording with Apple's ScreenCaptureKit.
///
/// Every recording uses a filter that leaves out this whole app, so the control
/// bar, Script, Notes, countdown and area outline never appear in the video.
/// The one exception is the camera bubble, which is added back in on purpose.
@MainActor
final class Recorder: NSObject, ObservableObject {
    @Published var mode: CaptureMode = .display { didSet { updateRegionBorder() } }
    @Published var displays: [SCDisplay] = []
    @Published var windows: [SCWindow] = []
    @Published var selectedDisplayID: CGDirectDisplayID = 0
    @Published var selectedWindowID: CGWindowID = 0
    @Published var region: CGRect? { didSet { updateRegionBorder() } } // global AppKit coordinates
    @Published var regionDisplayID: CGDirectDisplayID = 0

    @Published private(set) var isRecording = false
    @Published private(set) var isCountingDown = false
    @Published private(set) var isBusy = false
    @Published private(set) var recordingStartedAt: Date?
    @Published private(set) var lastRecordingURL: URL?
    @Published var errorMessage: String?
    @Published var permissionProblem: PermissionProblem?

    @Published private(set) var isPaused = false

    private var stream: SCStream?
    private var recordingOutput: SCRecordingOutput?
    private var segments: [URL] = []
    private var finalURL: URL?
    private var savedFilter: SCContentFilter?
    private var savedConfig: SCStreamConfiguration?
    private var segmentFinished = false
    private var elapsedBeforePause: TimeInterval = 0
    private let sink = SampleSink()
    private let sinkQueue = DispatchQueue(label: "ScriptRecorder.samples")
    private let regionSelector = RegionSelector()
    private let regionBorder = RegionBorder()
    private let countdown = CountdownOverlay()

    private var settings: AppSettings { .shared }

    // MARK: - Lists of screens and windows

    private var askedForScreenAccess = false

    /// Message shown when screen recording isn't allowed (or macOS still has an old entry).
    static let screenPermissionMessage = "Screen recording isn't allowed yet. In System Settings → Privacy & Security → Screen & System Audio Recording, turn on Script Recorder (if it's already on, select it, remove it with −, and add it again), then click Reopen."

    func refresh() async {
        // Ask macOS once per launch. If access was never decided, this shows the system prompt.
        if !CGPreflightScreenCaptureAccess() && !askedForScreenAccess {
            askedForScreenAccess = true
            _ = CGRequestScreenCaptureAccess()
        }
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
            if permissionProblem == .screen {
                permissionProblem = nil
                errorMessage = nil
            }
        } catch {
            permissionProblem = .screen
            errorMessage = Self.screenPermissionMessage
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

    func openPrivacySettings(for problem: PermissionProblem) {
        let anchor: String
        switch problem {
        case .screen: anchor = "Privacy_ScreenCapture"
        case .microphone: anchor = "Privacy_Microphone"
        case .camera: anchor = "Privacy_Camera"
        }
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(anchor)") {
            NSWorkspace.shared.open(url)
        }
    }

    /// macOS only applies a new Screen Recording permission after the app restarts.
    func relaunch() { Self.relaunchApp() }

    static func relaunchApp() {
        let path = Bundle.main.bundlePath
        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/bin/sh")
        task.arguments = ["-c", "sleep 1; /usr/bin/open \"$0\"", path]
        try? task.run()
        NSApp.terminate(nil)
    }

    // MARK: - Area

    func selectRegion() {
        regionSelector.begin { [weak self] selection in
            guard let self, let selection else { return }
            self.regionDisplayID = selection.displayID
            self.region = selection.rect
            self.mode = .area
        }
    }

    private func updateRegionBorder() {
        if mode == .area, let region {
            regionBorder.show(around: region)
        } else {
            regionBorder.hide()
        }
    }

    // MARK: - Start / stop

    func toggle() async {
        if isRecording {
            await stop()
        } else if isCountingDown {
            countdown.cancel()
        } else {
            await start()
        }
    }

    func start() async {
        guard !isRecording, !isBusy, !isCountingDown else { return }
        errorMessage = nil
        permissionProblem = nil

        // 1. Work out what will be recorded and put the camera bubble inside it.
        isBusy = true
        let targetRect: CGRect
        do {
            try await checkMicrophonePermission()
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            targetRect = try recordedRect(in: content)
        } catch {
            isBusy = false
            report(error)
            return
        }
        CameraBubble.shared.snap(into: targetRect)
        if settings.showScriptWhileRecording { PanelController.shared.showScript() }
        isBusy = false

        // 2. Countdown (its window belongs to this app, so it's never recorded).
        if settings.countdownEnabled {
            isCountingDown = true
            let finished = await countdown.run(over: targetRect)
            isCountingDown = false
            guard finished else { return }
        }

        // 3. Start capturing.
        isBusy = true
        defer { isBusy = false }
        do {
            // Fresh list, so the bubble's window is found where it is now.
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            let (filter, config) = try makeFilter(content)
            applyQuality(to: config)

            finalURL = try newRecordingURL()
            segments = []
            elapsedBeforePause = 0
            try await startSegment(filter: filter, config: config)
            savedFilter = filter
            savedConfig = config

            isRecording = true
            isPaused = false
            recordingStartedAt = Date()
            RecordingPill.shared.show(recorder: self)

            if TextStore.shared.autoScrollOnRecord {
                TextStore.shared.isScrolling = true
            }
        } catch {
            stream = nil
            recordingOutput = nil
            report(error)
        }
    }

    /// Pause: closes the current piece of video. Resume starts a new piece;
    /// when you stop, the pieces are joined into one file.
    func pause() async {
        guard isRecording, !isPaused, !isBusy else { return }
        isBusy = true
        defer { isBusy = false }
        await stopSegment()
        if let started = recordingStartedAt { elapsedBeforePause += Date().timeIntervalSince(started) }
        recordingStartedAt = nil
        isPaused = true
        TextStore.shared.isScrolling = false
        // Time to check your notes: show them while nothing is being recorded.
        PanelController.shared.showNotesForPause()
    }

    func resume() async {
        guard isRecording, isPaused, !isBusy, let filter = savedFilter, let config = savedConfig else { return }
        isBusy = true
        defer { isBusy = false }
        do {
            try await startSegment(filter: filter, config: config)
            isPaused = false
            recordingStartedAt = Date()
            PanelController.shared.restoreNotesAfterPause()
            if TextStore.shared.autoScrollOnRecord { TextStore.shared.isScrolling = true }
        } catch {
            errorMessage = "Couldn't resume: \(error.localizedDescription). The part recorded so far will be saved."
            await stop()
        }
    }

    func stop() async {
        guard isRecording, !isBusy else { return }
        isBusy = true
        defer { isBusy = false }
        if !isPaused { await stopSegment() }
        let pieces = segments
        let destination = finalURL
        finishUp()
        guard let destination, !pieces.isEmpty else { return }
        do {
            try await Self.join(pieces, into: destination)
            lastRecordingURL = destination
            SavedToast.shared.show(destination)
        } catch {
            errorMessage = "Saving the video failed: \(error.localizedDescription). The pieces are in \(pieces[0].deletingLastPathComponent().path)."
        }
    }

    /// Used when quitting: stops and saves, but never waits longer than `timeout`.
    func stopForQuit(timeout: TimeInterval = 6) async {
        guard isRecording else { return }
        await withTaskGroup(of: Void.self) { group in
            group.addTask { await self.stop() }
            group.addTask { try? await Task.sleep(for: .seconds(timeout)) }
            await group.next()
            group.cancelAll()
        }
    }

    /// Seconds recorded so far, not counting pauses.
    func elapsed(at date: Date) -> TimeInterval {
        elapsedBeforePause + (recordingStartedAt.map { date.timeIntervalSince($0) } ?? 0)
    }

    private func finishUp() {
        stream = nil
        recordingOutput = nil
        isRecording = false
        isPaused = false
        recordingStartedAt = nil
        savedFilter = nil
        savedConfig = nil
        segments = []
        finalURL = nil
        TextStore.shared.isScrolling = false
        RecordingPill.shared.hide()
    }

    private func applyQuality(to config: SCStreamConfiguration) {
        let fps = settings.frameRate
        config.minimumFrameInterval = CMTime(value: 1, timescale: CMTimeScale(fps))
        config.queueDepth = fps > 30 ? 6 : 5
        config.showsCursor = settings.showCursor
        config.capturesAudio = settings.recordSystemAudio
        config.excludesCurrentProcessAudio = true
        config.captureMicrophone = settings.recordMicrophone
        if settings.resolution == .hd1080 {
            // Scale down so the longer side fits 1920×1080 (smaller files, easy to share).
            let w = CGFloat(config.width), h = CGFloat(config.height)
            let factor = min(1, 1920 / max(w, h), 1080 / min(w, h))
            config.width = Self.even(w * factor)
            config.height = Self.even(h * factor)
        }
    }

    private func startSegment(filter: SCContentFilter, config: SCStreamConfiguration) async throws {
        let url = FileManager.default.temporaryDirectory
            .appendingPathComponent("ScriptRecorder-\(UUID().uuidString).mov")
        let outputConfig = SCRecordingOutputConfiguration()
        outputConfig.outputURL = url
        outputConfig.outputFileType = .mov
        outputConfig.videoCodecType = settings.useHEVC ? .hevc : .h264 // hardware encoders on Apple silicon

        let output = SCRecordingOutput(configuration: outputConfig, delegate: self)
        let stream = SCStream(filter: filter, configuration: config, delegate: self)
        try stream.addStreamOutput(sink, type: .screen, sampleHandlerQueue: sinkQueue)
        if settings.recordSystemAudio {
            try stream.addStreamOutput(sink, type: .audio, sampleHandlerQueue: sinkQueue)
        }
        if settings.recordMicrophone {
            try stream.addStreamOutput(sink, type: .microphone, sampleHandlerQueue: sinkQueue)
        }
        try stream.addRecordingOutput(output)
        try await stream.startCapture()
        self.stream = stream
        self.recordingOutput = output
        segments.append(url)
    }

    /// Stops the current piece and waits (briefly) until its file is finished.
    private func stopSegment() async {
        guard let stream else { return }
        do {
            try await stream.stopCapture()
        } catch {
            errorMessage = "Problem while stopping: \(error.localizedDescription)"
        }
        await waitForSegmentFile()
        self.stream = nil
        self.recordingOutput = nil
    }

    private func waitForSegmentFile() async {
        if segmentFinished { segmentFinished = false; return }
        for _ in 0..<50 { // up to 5 s
            try? await Task.sleep(for: .milliseconds(100))
            if segmentFinished { break }
        }
        segmentFinished = false
    }

    /// Joins the pieces into one file (or just moves it if there's only one).
    nonisolated static func join(_ pieces: [URL], into destination: URL) async throws {
        let fm = FileManager.default
        if pieces.count == 1 {
            try fm.moveItem(at: pieces[0], to: destination)
            return
        }
        let composition = AVMutableComposition()
        var tracks: [String: AVMutableCompositionTrack] = [:]
        var cursor = CMTime.zero
        for url in pieces {
            let asset = AVURLAsset(url: url)
            let duration = try await asset.load(.duration)
            var seen: [AVMediaType: Int] = [:]
            for track in try await asset.load(.tracks) {
                let type = track.mediaType
                let index = seen[type, default: 0]
                seen[type] = index + 1
                let key = "\(type.rawValue)-\(index)"
                if tracks[key] == nil {
                    tracks[key] = composition.addMutableTrack(withMediaType: type, preferredTrackID: kCMPersistentTrackID_Invalid)
                }
                let range = try await track.load(.timeRange)
                try tracks[key]?.insertTimeRange(range, of: track, at: cursor)
            }
            cursor = CMTimeAdd(cursor, duration)
        }
        guard let export = AVAssetExportSession(asset: composition, presetName: AVAssetExportPresetPassthrough) else {
            throw RecorderError(message: "Couldn't join the recorded pieces.")
        }
        try await export.export(to: destination, as: .mov)
        for url in pieces { try? fm.removeItem(at: url) }
    }

    private func report(_ error: Error) {
        if let e = error as? RecorderError {
            errorMessage = e.message
            return
        }
        let ns = error as NSError
        if ns.domain == SCStreamErrorDomain, ns.code == SCStreamError.Code.userDeclined.rawValue {
            permissionProblem = .screen
            errorMessage = Self.screenPermissionMessage
        } else {
            errorMessage = "Couldn't start recording: \(error.localizedDescription)"
        }
    }

    private func checkMicrophonePermission() async throws {
        guard settings.recordMicrophone else { return }
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized:
            return
        case .notDetermined:
            if await AVCaptureDevice.requestAccess(for: .audio) { return }
        default:
            break
        }
        permissionProblem = .microphone
        throw RecorderError(message: "Microphone access is off. Allow Script Recorder in System Settings → Privacy & Security → Microphone, or turn the microphone off.")
    }

    // MARK: - What to record

    /// The area being recorded, in AppKit global coordinates (origin bottom-left).
    private func recordedRect(in content: SCShareableContent) throws -> CGRect {
        switch mode {
        case .display:
            guard let screen = NSScreen.screens.first(where: { $0.displayID == selectedDisplayID }) ?? NSScreen.main else {
                throw RecorderError(message: "No display found to record.")
            }
            return screen.frame
        case .window:
            guard let window = content.windows.first(where: { $0.windowID == selectedWindowID }) else {
                throw RecorderError(message: "Choose a window to record first.")
            }
            return Self.appKitRect(fromCG: window.frame)
        case .area:
            guard let region else {
                throw RecorderError(message: "Choose an area first: click Area, then drag over the part of the screen you want.")
            }
            return region
        }
    }

    private func makeFilter(_ content: SCShareableContent) throws -> (SCContentFilter, SCStreamConfiguration) {
        let myPID = ProcessInfo.processInfo.processIdentifier
        let thisApp = content.applications.filter { $0.processID == myPID }
        let bubble = CameraBubble.shared.windowID.flatMap { id in content.windows.first { $0.windowID == id } }
        let config = SCStreamConfiguration()
        let filter: SCContentFilter

        switch mode {
        case .display:
            guard let display = content.displays.first(where: { $0.displayID == selectedDisplayID }) ?? content.displays.first else {
                throw RecorderError(message: "No display found to record.")
            }
            filter = SCContentFilter(display: display, excludingApplications: thisApp, exceptingWindows: bubble.map { [$0] } ?? [])
            let scale = CGFloat(filter.pointPixelScale)
            config.width = Self.even(filter.contentRect.width * scale)
            config.height = Self.even(filter.contentRect.height * scale)

        case .window:
            guard let window = content.windows.first(where: { $0.windowID == selectedWindowID }) else {
                throw RecorderError(message: "That window has closed. Choose another one.")
            }
            if let bubble, let display = Self.display(containing: window.frame, in: content) {
                // Record just that window plus the camera bubble, cropped to the window.
                filter = SCContentFilter(display: display, including: [window, bubble])
                config.sourceRect = window.frame.offsetBy(dx: -display.frame.minX, dy: -display.frame.minY)
                let scale = CGFloat(filter.pointPixelScale)
                config.width = Self.even(window.frame.width * scale)
                config.height = Self.even(window.frame.height * scale)
            } else {
                // Only the window's own pixels, so nothing floating on top of it is included.
                filter = SCContentFilter(desktopIndependentWindow: window)
                let scale = CGFloat(filter.pointPixelScale)
                config.width = Self.even(filter.contentRect.width * scale)
                config.height = Self.even(filter.contentRect.height * scale)
            }

        case .area:
            guard let region else {
                throw RecorderError(message: "Choose an area first.")
            }
            guard let display = content.displays.first(where: { $0.displayID == regionDisplayID }),
                  let screen = NSScreen.screens.first(where: { $0.displayID == regionDisplayID }) else {
                throw RecorderError(message: "The screen with the chosen area isn't connected. Choose the area again.")
            }
            filter = SCContentFilter(display: display, excludingApplications: thisApp, exceptingWindows: bubble.map { [$0] } ?? [])
            let f = screen.frame
            // AppKit counts y from the bottom; ScreenCaptureKit from the top of the display.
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
        return (filter, config)
    }

    // MARK: - Helpers

    /// Converts a rectangle from CoreGraphics global coordinates (origin top-left of
    /// the main display) to AppKit global coordinates (origin bottom-left).
    static func appKitRect(fromCG rect: CGRect) -> CGRect {
        let primaryHeight = NSScreen.screens.first?.frame.height ?? 0
        return CGRect(x: rect.minX, y: primaryHeight - rect.maxY, width: rect.width, height: rect.height)
    }

    /// The display holding the middle of a CoreGraphics-coordinate rectangle.
    private static func display(containing rect: CGRect, in content: SCShareableContent) -> SCDisplay? {
        let mid = CGPoint(x: rect.midX, y: rect.midY)
        return content.displays.first { $0.frame.contains(mid) }
            ?? content.displays.max { $0.frame.intersection(rect).width * $0.frame.intersection(rect).height
                < $1.frame.intersection(rect).width * $1.frame.intersection(rect).height }
    }

    private static func even(_ value: CGFloat) -> Int {
        max(2, Int(value.rounded()) & ~1)
    }

    private func newRecordingURL() throws -> URL {
        let folder = settings.saveFolder
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        } catch {
            throw RecorderError(message: "Can't save to \(folder.path). Choose another folder in Settings.")
        }
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd 'at' HH.mm.ss"
        return folder.appendingPathComponent("Recording \(formatter.string(from: Date())).mov")
    }
}

// MARK: - ScreenCaptureKit callbacks

extension Recorder: SCStreamDelegate, SCRecordingOutputDelegate {
    nonisolated func stream(_ stream: SCStream, didStopWithError error: Error) {
        Task { @MainActor in
            // Save what was recorded before the error.
            self.errorMessage = "Recording stopped: \(error.localizedDescription)"
            self.stream = nil
            if self.isRecording && !self.isPaused {
                self.isPaused = true
                await self.stop()
            }
        }
    }

    nonisolated func recordingOutput(_ recordingOutput: SCRecordingOutput, didFailWithError error: Error) {
        Task { @MainActor in
            self.errorMessage = "Saving the video failed: \(error.localizedDescription)"
        }
    }

    nonisolated func recordingOutputDidFinishRecording(_ recordingOutput: SCRecordingOutput) {
        Task { @MainActor in self.segmentFinished = true }
    }
}

/// ScreenCaptureKit wants at least one output attached; the file itself is
/// written by SCRecordingOutput, so this just ignores the frames.
final class SampleSink: NSObject, SCStreamOutput {
    func stream(_ stream: SCStream, didOutputSampleBuffer sampleBuffer: CMSampleBuffer, of type: SCStreamOutputType) {}
}
