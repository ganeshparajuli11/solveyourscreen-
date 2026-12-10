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
        cameraEnabled = d.object(forKey: "cameraEnabled") == nil ? true : d.bool(forKey: "cameraEnabled")
        cameraDeviceID = d.string(forKey: "cameraDeviceID") ?? ""
        bubbleShape = BubbleShape(rawValue: d.string(forKey: "bubbleShape") ?? "") ?? .circle
        bubbleSize = BubbleSize(rawValue: d.string(forKey: "bubbleSize") ?? "") ?? .medium
        eyeTrackingEnabled = d.object(forKey: "eyeTrackingEnabled") == nil ? false : d.bool(forKey: "eyeTrackingEnabled")
        eyePacingEnabled = d.object(forKey: "eyePacingEnabled") == nil ? true : d.bool(forKey: "eyePacingEnabled")
    }
}
