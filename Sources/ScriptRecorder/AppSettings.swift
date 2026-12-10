import AppKit
import SwiftUI

enum BubbleShape: String, CaseIterable, Identifiable {
    case circle, rounded
    var id: String { rawValue }
    var label: String { self == .circle ? "Circle" : "Rounded rectangle" }
}

enum BubbleSize: String, CaseIterable, Identifiable {
    case small, medium, large
    var id: String { rawValue }
    var label: String { rawValue.capitalized }
    /// Height of the bubble in points.
    var points: CGFloat {
        switch self {
        case .small: 140
        case .medium: 200
        case .large: 280
        }
    }
}

enum VideoResolution: String, CaseIterable, Identifiable {
    case hd1080, native
    var id: String { rawValue }
    var label: String { self == .hd1080 ? "1080p (smaller files)" : "Full resolution (sharpest)" }
}

extension AppSettings {
    /// The app's own windows are hidden from all screen capture. For making
    /// screenshots of the app itself: `defaults write <bundle id> allowWindowScreenshots -bool YES`.
    nonisolated static var hiddenFromCapture: NSWindow.SharingType {
        UserDefaults.standard.bool(forKey: "allowWindowScreenshots") ? .readOnly : .none
    }
}

/// Preferences shared by the control bar, settings window and recorder.
/// Saved automatically between launches.
@MainActor
final class AppSettings: ObservableObject {
    static let shared = AppSettings()
    private let d = UserDefaults.standard

    // Recording
    @Published var recordMicrophone: Bool { didSet { d.set(recordMicrophone, forKey: "recordMicrophone") } }
    @Published var recordSystemAudio: Bool { didSet { d.set(recordSystemAudio, forKey: "recordSystemAudio") } }
    @Published var countdownEnabled: Bool { didSet { d.set(countdownEnabled, forKey: "countdownEnabled") } }
    @Published var showCursor: Bool { didSet { d.set(showCursor, forKey: "showCursor") } }
    @Published var saveFolder: URL { didSet { d.set(saveFolder.path, forKey: "saveFolder") } }
    @Published var frameRate: Int { didSet { d.set(frameRate, forKey: "frameRate") } }
    @Published var resolution: VideoResolution { didSet { d.set(resolution.rawValue, forKey: "resolution") } }
    @Published var useHEVC: Bool { didSet { d.set(useHEVC, forKey: "useHEVC") } }
    /// Open the script panel automatically when recording starts.
    @Published var showScriptWhileRecording: Bool { didSet { d.set(showScriptWhileRecording, forKey: "showScriptWhileRecording") } }
    @Published var welcomeShown: Bool { didSet { d.set(welcomeShown, forKey: "welcomeShown") } }

    // Camera bubble
    /// Show the camera bubble (it appears in the video).
    @Published var cameraEnabled: Bool { didSet { d.set(cameraEnabled, forKey: "cameraEnabled") } }
    /// Unique ID of the chosen camera; empty = built-in camera.
    @Published var cameraDeviceID: String { didSet { d.set(cameraDeviceID, forKey: "cameraDeviceID") } }
    @Published var bubbleShape: BubbleShape { didSet { d.set(bubbleShape.rawValue, forKey: "bubbleShape") } }
    @Published var bubbleSize: BubbleSize { didSet { d.set(bubbleSize.rawValue, forKey: "bubbleSize") } }

    // Eye tracking
    /// Run gaze tracking on the camera (works with the bubble hidden).
    @Published var eyeTrackingEnabled: Bool { didSet { d.set(eyeTrackingEnabled, forKey: "eyeTrackingEnabled") } }
    /// Pause the teleprompter while you look away.
    @Published var eyePacingEnabled: Bool { didSet { d.set(eyePacingEnabled, forKey: "eyePacingEnabled") } }

    static var defaultSaveFolder: URL {
        FileManager.default.urls(for: .moviesDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("Script Recorder", isDirectory: true)
    }

    private init() {
        recordMicrophone = d.object(forKey: "recordMicrophone") == nil ? true : d.bool(forKey: "recordMicrophone")
        recordSystemAudio = d.object(forKey: "recordSystemAudio") == nil ? false : d.bool(forKey: "recordSystemAudio")
        countdownEnabled = d.object(forKey: "countdownEnabled") == nil ? true : d.bool(forKey: "countdownEnabled")
        showCursor = d.object(forKey: "showCursor") == nil ? true : d.bool(forKey: "showCursor")
        if let path = d.string(forKey: "saveFolder"), !path.isEmpty {
            saveFolder = URL(fileURLWithPath: path, isDirectory: true)
        } else {
            saveFolder = Self.defaultSaveFolder
        }
        let fps = d.integer(forKey: "frameRate")
        frameRate = [30, 60].contains(fps) ? fps : 60
        resolution = VideoResolution(rawValue: d.string(forKey: "resolution") ?? "") ?? .hd1080
        useHEVC = d.object(forKey: "useHEVC") == nil ? false : d.bool(forKey: "useHEVC")
        showScriptWhileRecording = d.object(forKey: "showScriptWhileRecording") == nil ? true : d.bool(forKey: "showScriptWhileRecording")
        welcomeShown = d.bool(forKey: "welcomeShown")
        // From 2.4 the camera starts off: you turn it on when you want the bubble.
        // Existing installs are switched off once, too.
        if !d.bool(forKey: "cameraOffByDefault24") {
            d.set(false, forKey: "cameraEnabled")
            d.set(true, forKey: "cameraOffByDefault24")
        }
        cameraEnabled = d.bool(forKey: "cameraEnabled")
        cameraDeviceID = d.string(forKey: "cameraDeviceID") ?? ""
        bubbleShape = BubbleShape(rawValue: d.string(forKey: "bubbleShape") ?? "") ?? .circle
        bubbleSize = BubbleSize(rawValue: d.string(forKey: "bubbleSize") ?? "") ?? .medium
        eyeTrackingEnabled = d.object(forKey: "eyeTrackingEnabled") == nil ? false : d.bool(forKey: "eyeTrackingEnabled")
        eyePacingEnabled = d.object(forKey: "eyePacingEnabled") == nil ? true : d.bool(forKey: "eyePacingEnabled")
    }
}
