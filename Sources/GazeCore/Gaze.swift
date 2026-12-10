import Foundation

// Pure maths for gaze-aware pacing. Nothing here touches the camera or the UI,
// so it can be unit-tested. The app feeds it face measurements from Vision.
//
// How it works, in short:
// 1. For each eye, find where the pupil sits inside the eye outline
//    (-1 = far left/bottom, 0 = centre, +1 = far right/top).
// 2. Combine that with the head's yaw and pitch into a 4-number "gaze feature".
// 3. Compare the feature with a baseline taken while looking at the camera
//    (zero by default, or measured by calibration). Close = eye contact,
//    a bit further = reading the script just under the camera, far = looking away.
// 4. Smooth the numbers and require a state to hold for a moment before
//    switching, so the teleprompter doesn't stutter.
//
// The distance is measured without adding head and eye angles together, so the
// result doesn't depend on the sign conventions of the camera or Vision.

public struct Point2: Equatable, Sendable, Codable {
    public var x: Double
    public var y: Double
    public init(x: Double, y: Double) { self.x = x; self.y = y }
}

public enum GazeMath {
    /// Where the pupil sits inside the eye outline, scaled so that the eye's
    /// edges are at about ±1 on each axis. `nil` if the outline is degenerate.
    public static func pupilOffset(eye: [Point2], pupil: Point2) -> Point2? {
        guard eye.count >= 3 else { return nil }
        let xs = eye.map(\.x), ys = eye.map(\.y)
        guard let minX = xs.min(), let maxX = xs.max(),
              let minY = ys.min(), let maxY = ys.max() else { return nil }
        let width = maxX - minX
        let height = maxY - minY
        guard width > 1e-6 else { return nil }
        let halfW = width / 2
        // Eyelids make the outline thin; don't let a squint blow up the vertical value.
        let halfH = max(height / 2, width * 0.15)
        let ox = (pupil.x - (minX + halfW)) / halfW
        let oy = (pupil.y - (minY + height / 2)) / halfH
        return Point2(x: clamp(ox, -1.5, 1.5), y: clamp(oy, -1.5, 1.5))
    }

    /// Average of the eyes that could be measured.
    public static func average(_ points: [Point2?]) -> Point2? {
        let found = points.compactMap { $0 }
        guard !found.isEmpty else { return nil }
        let n = Double(found.count)
        return Point2(x: found.map(\.x).reduce(0, +) / n, y: found.map(\.y).reduce(0, +) / n)
    }

    public static func clamp(_ v: Double, _ lo: Double, _ hi: Double) -> Double {
        min(max(v, lo), hi)
    }
}

/// Head angle plus where the eyes point inside the head, in roughly degree-like units.
public struct GazeFeatures: Equatable, Sendable, Codable {
    public var yaw: Double     // head left/right, degrees
    public var pitch: Double   // head up/down, degrees
    public var eyeX: Double    // pupil offset × eye gain, roughly degrees
    public var eyeY: Double

    /// How many "degrees" a full pupil offset (±1) is worth.
    public static let eyeGainX = 30.0
    public static let eyeGainY = 20.0

    public init(yaw: Double, pitch: Double, eyeX: Double, eyeY: Double) {
        self.yaw = yaw; self.pitch = pitch; self.eyeX = eyeX; self.eyeY = eyeY
    }

    public static let zero = GazeFeatures(yaw: 0, pitch: 0, eyeX: 0, eyeY: 0)

    /// Builds features from Vision's head angles (radians) and the pupil offset.
    public init(yawRadians: Double, pitchRadians: Double, pupilOffset: Point2?) {
        let degrees = 180 / Double.pi
        let p = pupilOffset ?? Point2(x: 0, y: 0)
        self.init(
            yaw: yawRadians * degrees,
            pitch: pitchRadians * degrees,
            eyeX: p.x * Self.eyeGainX,
            eyeY: p.y * Self.eyeGainY
        )
    }

    public func distance(to other: GazeFeatures) -> Double {
        let d = [yaw - other.yaw, pitch - other.pitch, eyeX - other.eyeX, eyeY - other.eyeY]
        return sqrt(d.reduce(0) { $0 + $1 * $1 })
    }

    static func + (a: GazeFeatures, b: GazeFeatures) -> GazeFeatures {
        GazeFeatures(yaw: a.yaw + b.yaw, pitch: a.pitch + b.pitch, eyeX: a.eyeX + b.eyeX, eyeY: a.eyeY + b.eyeY)
    }

    static func * (a: GazeFeatures, s: Double) -> GazeFeatures {
        GazeFeatures(yaw: a.yaw * s, pitch: a.pitch * s, eyeX: a.eyeX * s, eyeY: a.eyeY * s)
    }

    /// Mean of several samples (used by calibration).
    public static func mean(_ samples: [GazeFeatures]) -> GazeFeatures? {
        guard !samples.isEmpty else { return nil }
        return samples.reduce(.zero, +) * (1 / Double(samples.count))
    }
}

/// Where you're looking, as far as the recorder is concerned.
public enum GazeZone: String, Sendable {
    case noFace      // no face in view
    case eyeContact  // looking at the camera
    case reading     // looking just below the camera, at the script
    case away        // looking elsewhere (e.g. down at your demo)
}

/// Baseline and thresholds. Works without calibration; calibration makes it personal.
public struct GazeCalibration: Equatable, Sendable, Codable {
    /// Features measured while looking at the camera.
    public var camera: GazeFeatures
    /// Features measured while looking at the middle of the screen, if calibrated.
    public var screenMiddle: GazeFeatures?

    public init(camera: GazeFeatures = .zero, screenMiddle: GazeFeatures? = nil) {
        self.camera = camera
        self.screenMiddle = screenMiddle
    }

    public static let uncalibrated = GazeCalibration()

    public var isCalibrated: Bool { screenMiddle != nil }

    /// Within this distance of the camera baseline counts as eye contact.
    public var contactRadius: Double {
        guard let d = spread else { return 7 }
        return GazeMath.clamp(d * 0.3, 3, 10)
    }

    /// Beyond this distance counts as looking away.
    public var awayRadius: Double {
        guard let d = spread else { return 15 }
        return max(GazeMath.clamp(d * 0.75, 8, 25), contactRadius + 2)
    }

    private var spread: Double? {
        guard let middle = screenMiddle else { return nil }
        let d = middle.distance(to: camera)
        return d > 1 ? d : nil
    }
}

public struct GazeClassifier: Sendable {
    public var calibration: GazeCalibration

    public init(calibration: GazeCalibration = .uncalibrated) {
        self.calibration = calibration
    }

    public func zone(for features: GazeFeatures?) -> GazeZone {
        guard let features else { return .noFace }
        let d = features.distance(to: calibration.camera)
        if d <= calibration.contactRadius { return .eyeContact }
        if d <= calibration.awayRadius { return .reading }
        return .away
    }

    /// 1 = looking straight at the camera, 0 = at or beyond "looking away".
    public func eyeContactScore(for features: GazeFeatures?) -> Double {
        guard let features else { return 0 }
        let d = features.distance(to: calibration.camera)
        let c = calibration.contactRadius, a = calibration.awayRadius
        if d <= c { return 1 - 0.2 * d / c }          // 1.0 … 0.8 inside the contact zone
        return GazeMath.clamp(0.8 * (a - d) / (a - c), 0, 0.8)
    }
}

/// Exponential moving average for gaze features.
public struct GazeSmoother: Sendable {
    /// 0…1. Higher follows faster, lower is smoother.
    public var alpha: Double
    public private(set) var value: GazeFeatures?

    public init(alpha: Double = 0.35) { self.alpha = alpha }

    public mutating func add(_ sample: GazeFeatures) -> GazeFeatures {
        guard let v = value else { value = sample; return sample }
        let next = v * (1 - alpha) + sample * alpha
        value = next
        return next
    }

    public mutating func reset() { value = nil }
}

/// Only changes its output after a new value has held steadily for `holdTime` seconds.
public struct Debouncer<Value: Equatable & Sendable>: Sendable {
    public var holdTime: TimeInterval
    public private(set) var stable: Value
    private var candidate: Value?
    private var candidateSince: TimeInterval = 0

    public init(initial: Value, holdTime: TimeInterval) {
        self.stable = initial
        self.holdTime = holdTime
    }

    @discardableResult
    public mutating func update(_ value: Value, at time: TimeInterval) -> Value {
        if value == stable {
            candidate = nil
        } else if value != candidate {
            candidate = value
            candidateSince = time
        }
        if let c = candidate, time - candidateSince >= holdTime {
            stable = c
            candidate = nil
        }
        return stable
    }
}

/// What the app shows and uses.
public struct GazeOutput: Equatable, Sendable {
    public var faceFound: Bool
    public var zone: GazeZone
    /// 0…1, smoothed.
    public var eyeContactScore: Double
    /// True while you're looking at the camera / script area (debounced ~0.4 s).
    public var lookingAtScriptArea: Bool
    public var lookingAway: Bool { !lookingAtScriptArea }

    public static let idle = GazeOutput(faceFound: false, zone: .noFace, eyeContactScore: 0, lookingAtScriptArea: false)
}

/// Combines smoothing, classification and hysteresis.
public struct GazeEngine: Sendable {
    public var classifier: GazeClassifier
    private var smoother = GazeSmoother()
    private var zoneDebouncer = Debouncer<GazeZone>(initial: .noFace, holdTime: 0.15)
    private var paceDebouncer: Debouncer<Bool>
    private var score = 0.0
    private var missedFrames = 0

    /// Latest smoothed features (used by calibration), nil when no face.
    public private(set) var smoothed: GazeFeatures?

    public init(calibration: GazeCalibration = .uncalibrated, paceHoldTime: TimeInterval = 0.4) {
        classifier = GazeClassifier(calibration: calibration)
        paceDebouncer = Debouncer(initial: false, holdTime: paceHoldTime)
    }

    public mutating func process(_ features: GazeFeatures?, at time: TimeInterval) -> GazeOutput {
        if let features {
            missedFrames = 0
            smoothed = smoother.add(features)
        } else {
            // Ride over a dropped frame or two (blinks) before giving up on the face.
            missedFrames += 1
            if missedFrames > 3 {
                smoother.reset()
                smoothed = nil
            }
        }

        let rawZone = classifier.zone(for: smoothed)
        let zone = zoneDebouncer.update(rawZone, at: time)
        let looking = rawZone == .eyeContact || rawZone == .reading
        let pace = paceDebouncer.update(looking, at: time)
        score += (classifier.eyeContactScore(for: smoothed) - score) * 0.3

        return GazeOutput(
            faceFound: smoothed != nil,
            zone: zone,
            eyeContactScore: GazeMath.clamp(score, 0, 1),
            lookingAtScriptArea: pace
        )
    }

    public mutating func reset() {
        smoother.reset()
        smoothed = nil
        missedFrames = 0
        score = 0
        zoneDebouncer = Debouncer(initial: .noFace, holdTime: zoneDebouncer.holdTime)
        paceDebouncer = Debouncer(initial: false, holdTime: paceDebouncer.holdTime)
    }
}
