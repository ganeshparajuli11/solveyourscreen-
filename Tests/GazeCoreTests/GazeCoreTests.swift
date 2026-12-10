import Testing
@testable import GazeCore

/// A rectangular eye outline from (0,0) to (2,1).
private let eye: [Point2] = [
    Point2(x: 0, y: 0.5), Point2(x: 0.5, y: 1), Point2(x: 1.5, y: 1),
    Point2(x: 2, y: 0.5), Point2(x: 1.5, y: 0), Point2(x: 0.5, y: 0)
]

@Suite struct PupilOffsetTests {
    @Test func centredPupilIsZero() throws {
        let o = try #require(GazeMath.pupilOffset(eye: eye, pupil: Point2(x: 1, y: 0.5)))
        #expect(abs(o.x) < 1e-9)
        #expect(abs(o.y) < 1e-9)
    }

    @Test func pupilAtEdgesIsAboutOne() throws {
        let right = try #require(GazeMath.pupilOffset(eye: eye, pupil: Point2(x: 2, y: 0.5)))
        #expect(abs(right.x - 1) < 1e-9)
        let top = try #require(GazeMath.pupilOffset(eye: eye, pupil: Point2(x: 1, y: 1)))
        #expect(abs(top.y - 1) < 1e-9)
    }

    @Test func farOutsideIsClamped() throws {
        let o = try #require(GazeMath.pupilOffset(eye: eye, pupil: Point2(x: 10, y: -10)))
        #expect(o.x == 1.5)
        #expect(o.y == -1.5)
    }

    @Test func degenerateOutlineGivesNil() {
        #expect(GazeMath.pupilOffset(eye: [Point2(x: 1, y: 1)], pupil: Point2(x: 1, y: 1)) == nil)
        let flat = [Point2(x: 1, y: 0), Point2(x: 1, y: 1), Point2(x: 1, y: 2)]
        #expect(GazeMath.pupilOffset(eye: flat, pupil: Point2(x: 1, y: 1)) == nil)
    }

    @Test func squintDoesNotExplodeVertically() throws {
        let thin = [Point2(x: 0, y: 0), Point2(x: 1, y: 0.001), Point2(x: 2, y: 0)]
        let o = try #require(GazeMath.pupilOffset(eye: thin, pupil: Point2(x: 1, y: 0.1)))
        #expect(o.y < 1)
    }

    @Test func averageSkipsMissingEyes() throws {
        let a = try #require(GazeMath.average([Point2(x: 1, y: 0), nil, Point2(x: 0, y: 1)]))
        #expect(a == Point2(x: 0.5, y: 0.5))
        #expect(GazeMath.average([nil, nil]) == nil)
    }
}

@Suite struct FeatureTests {
    @Test func radiansAreConvertedToDegrees() {
        let f = GazeFeatures(yawRadians: .pi / 18, pitchRadians: 0, pupilOffset: Point2(x: 0.5, y: -0.5))
        #expect(abs(f.yaw - 10) < 1e-9)
        #expect(abs(f.eyeX - 0.5 * GazeFeatures.eyeGainX) < 1e-9)
        #expect(abs(f.eyeY + 0.5 * GazeFeatures.eyeGainY) < 1e-9)
    }

    @Test func distanceIsEuclidean() {
        let a = GazeFeatures(yaw: 3, pitch: 4, eyeX: 0, eyeY: 0)
        #expect(abs(a.distance(to: .zero) - 5) < 1e-9)
    }

    @Test func meanOfSamples() throws {
        let m = try #require(GazeFeatures.mean([
            GazeFeatures(yaw: 2, pitch: 0, eyeX: 0, eyeY: 4),
            GazeFeatures(yaw: 4, pitch: 2, eyeX: 0, eyeY: 0)
        ]))
        #expect(m == GazeFeatures(yaw: 3, pitch: 1, eyeX: 0, eyeY: 2))
        #expect(GazeFeatures.mean([]) == nil)
    }
}

@Suite struct ClassifierTests {
    let classifier = GazeClassifier()

    @Test func noFace() {
        #expect(classifier.zone(for: nil) == .noFace)
        #expect(classifier.eyeContactScore(for: nil) == 0)
    }

    @Test func uncalibratedZones() {
        #expect(classifier.zone(for: .zero) == .eyeContact)
        #expect(classifier.zone(for: GazeFeatures(yaw: 0, pitch: 10, eyeX: 0, eyeY: 0)) == .reading)
        #expect(classifier.zone(for: GazeFeatures(yaw: 0, pitch: -25, eyeX: 0, eyeY: 0)) == .away)
    }

    @Test func signDoesNotMatter() {
        // Looking down and looking up by the same amount are equally far from the camera.
        let down = GazeFeatures(yaw: 0, pitch: 20, eyeX: 0, eyeY: 0)
        let up = GazeFeatures(yaw: 0, pitch: -20, eyeX: 0, eyeY: 0)
        #expect(classifier.zone(for: down) == classifier.zone(for: up))
    }

    @Test func scoreFallsWithDistance() {
        let near = classifier.eyeContactScore(for: .zero)
        let mid = classifier.eyeContactScore(for: GazeFeatures(yaw: 10, pitch: 0, eyeX: 0, eyeY: 0))
        let far = classifier.eyeContactScore(for: GazeFeatures(yaw: 40, pitch: 0, eyeX: 0, eyeY: 0))
        #expect(near == 1)
        #expect(near > mid && mid > far)
        #expect(far == 0)
    }

    @Test func calibrationMovesTheBaseline() {
        let camera = GazeFeatures(yaw: 5, pitch: -3, eyeX: 2, eyeY: 1)
        let middle = GazeFeatures(yaw: 5, pitch: 17, eyeX: 2, eyeY: -9)
        let c = GazeClassifier(calibration: GazeCalibration(camera: camera, screenMiddle: middle))
        #expect(c.calibration.isCalibrated)
        #expect(c.zone(for: camera) == .eyeContact)
        #expect(c.zone(for: middle) == .away)
        // Uncalibrated, the calibrated camera point would not count as eye contact.
        #expect(GazeClassifier().zone(for: GazeFeatures(yaw: 5, pitch: -3, eyeX: 6, eyeY: 4)) != .eyeContact)
    }

    @Test func calibrationRadiiStaySane() {
        let tiny = GazeCalibration(camera: .zero, screenMiddle: GazeFeatures(yaw: 0, pitch: 2, eyeX: 0, eyeY: 0))
        #expect(tiny.contactRadius >= 3)
        #expect(tiny.awayRadius > tiny.contactRadius)
        let huge = GazeCalibration(camera: .zero, screenMiddle: GazeFeatures(yaw: 0, pitch: 200, eyeX: 0, eyeY: 0))
        #expect(huge.contactRadius <= 10)
        #expect(huge.awayRadius <= 25)
    }
}

@Suite struct SmoothingTests {
    @Test func firstSampleIsTakenAsIs() {
        var s = GazeSmoother(alpha: 0.5)
        let f = GazeFeatures(yaw: 10, pitch: 0, eyeX: 0, eyeY: 0)
        #expect(s.add(f) == f)
    }

    @Test func convergesTowardsNewValue() {
        var s = GazeSmoother(alpha: 0.5)
        _ = s.add(.zero)
        let target = GazeFeatures(yaw: 16, pitch: 0, eyeX: 0, eyeY: 0)
        #expect(s.add(target).yaw == 8)
        #expect(s.add(target).yaw == 12)
        for _ in 0..<30 { _ = s.add(target) }
        #expect(abs(s.value!.yaw - 16) < 1e-3)
    }

    @Test func resetForgets() {
        var s = GazeSmoother()
        _ = s.add(.zero)
        s.reset()
        #expect(s.value == nil)
    }
}

@Suite struct DebouncerTests {
    @Test func switchesOnlyAfterHoldTime() {
        var d = Debouncer(initial: false, holdTime: 0.4)
        #expect(d.update(true, at: 0.0) == false)
        #expect(d.update(true, at: 0.2) == false)
        #expect(d.update(true, at: 0.41) == true)
    }

    @Test func flickerIsIgnored() {
        var d = Debouncer(initial: false, holdTime: 0.4)
        for i in 0..<20 {
            // Alternates every 0.1 s: never holds for 0.4 s.
            #expect(d.update(i % 2 == 0, at: Double(i) * 0.1) == false)
        }
    }

    @Test func returningToStableCancelsCandidate() {
        var d = Debouncer(initial: 1, holdTime: 0.4)
        d.update(2, at: 0)
        d.update(1, at: 0.3)
        #expect(d.update(2, at: 0.5) == 1) // candidate restarted at 0.5
        #expect(d.update(2, at: 0.95) == 2)
    }
}

@Suite struct EngineTests {
    @Test func lookingAtCameraTurnsPacingOnAfterHysteresis() {
        var e = GazeEngine()
        var out = e.process(.zero, at: 0)
        #expect(out.faceFound)
        #expect(!out.lookingAtScriptArea)
        out = e.process(.zero, at: 0.5)
        #expect(out.lookingAtScriptArea)
        #expect(out.zone == .eyeContact)
    }

    @Test func lookingAwayPausesAfterHysteresis() {
        var e = GazeEngine()
        var t = 0.0
        for _ in 0..<10 { _ = e.process(.zero, at: t); t += 1.0 / 15 }
        let away = GazeFeatures(yaw: 0, pitch: 40, eyeX: 0, eyeY: 0)
        var out = e.process(away, at: t)
        #expect(out.lookingAtScriptArea) // not yet
        for _ in 0..<15 { t += 1.0 / 15; out = e.process(away, at: t) }
        #expect(!out.lookingAtScriptArea)
        #expect(out.zone == .away)
        #expect(out.eyeContactScore < 0.2)
    }

    @Test func briefDropoutKeepsFace() {
        var e = GazeEngine()
        _ = e.process(.zero, at: 0)
        let out = e.process(nil, at: 0.07)
        #expect(out.faceFound)
        var last = out
        for i in 2..<10 { last = e.process(nil, at: Double(i) * 0.07) }
        #expect(!last.faceFound)
        #expect(last.zone == .noFace)
    }

    @Test func smoothedIsExposedForCalibration() {
        var e = GazeEngine()
        #expect(e.smoothed == nil)
        _ = e.process(GazeFeatures(yaw: 4, pitch: 0, eyeX: 0, eyeY: 0), at: 0)
        #expect(e.smoothed?.yaw == 4)
    }
}
