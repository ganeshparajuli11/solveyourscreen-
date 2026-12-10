import SwiftUI

/// Holds the script and notes text and the teleprompter settings.
/// Everything is saved automatically between launches.
final class TextStore: ObservableObject {
    static let shared = TextStore()
    private let defaults = UserDefaults.standard

    @Published var script: String { didSet { defaults.set(script, forKey: "script") } }
    @Published var notes: String { didSet { defaults.set(notes, forKey: "notes") } }
    /// Teleprompter text size in points.
    @Published var fontSize: Double { didSet { defaults.set(fontSize, forKey: "fontSize") } }
    /// Scroll speed in points per second.
    @Published var speed: Double { didSet { defaults.set(speed, forKey: "speed") } }
    @Published var autoScrollOnRecord: Bool { didSet { defaults.set(autoScrollOnRecord, forKey: "autoScrollOnRecord") } }
    @Published var placeUnderCameraOnOpen: Bool { didSet { defaults.set(placeUnderCameraOnOpen, forKey: "placeUnderCameraOnOpen") } }

    // Live teleprompter state (not saved).
    @Published var isScrolling = false
    @Published var scrollOffset: CGFloat = 0

    private init() {
        script = defaults.string(forKey: "script") ?? TextStore.sampleScript
        notes = defaults.string(forKey: "notes") ?? ""
        fontSize = defaults.object(forKey: "fontSize") as? Double ?? 30
        speed = defaults.object(forKey: "speed") as? Double ?? 40
        autoScrollOnRecord = defaults.object(forKey: "autoScrollOnRecord") == nil ? true : defaults.bool(forKey: "autoScrollOnRecord")
        placeUnderCameraOnOpen = defaults.object(forKey: "placeUnderCameraOnOpen") == nil ? true : defaults.bool(forKey: "placeUnderCameraOnOpen")
    }

    static let sampleScript = """
    Hi everyone! Today I'm going to show you my project.

    First, I'll explain the problem it solves.

    Then I'll walk through the main screen and the key features.

    Finally, I'll share what I'm working on next.

    (Click "Edit" above to replace this with your own script.)
    """
}
