import os
import AppKit
@preconcurrency import AVFoundation
import Combine
import GazeCore
import Vision

struct CameraDevice: Identifiable, Hashable {
    let id: String   // AVCaptureDevice.uniqueID
    let name: String
}

/// Owns the one camera session used by both the camera bubble and eye tracking.
/// The camera only runs while the bubble or eye tracking is switched on,
/// and it is fully released (green light off) otherwise.
@MainActor
final class CameraController: ObservableObject {
    static let shared = CameraController()

    nonisolated(unsafe) let session = AVCaptureSession()
    @Published private(set) var devices: [CameraDevice] = []
    @Published private(set) var isRunning = false
    @Published private(set) var errorMessage: String?
    @Published private(set) var permissionDenied = false

    private let sessionQueue = DispatchQueue(label: "ScriptRecorder.camera.session")
    private let videoQueue = DispatchQueue(label: "ScriptRecorder.camera.frames", qos: .userInitiated)
    private let analyzer = FaceAnalyzer()
    nonisolated(unsafe) private let videoOutput = AVCaptureVideoDataOutput()
    private var activeDeviceID: String?
    private var generation = 0
    private var cancellables: Set<AnyCancellable> = []

    private init() {
        analyzer.onResult = { features, time in
            Task { @MainActor in GazeTracker.shared.ingest(features, at: time) }
        }
        videoOutput.alwaysDiscardsLateVideoFrames = true
        videoOutput.setSampleBufferDelegate(analyzer, queue: videoQueue)

        let s = AppSettings.shared
        Publishers.CombineLatest3(s.$cameraEnabled, s.$eyeTrackingEnabled, s.$cameraDeviceID)
            .dropFirst()
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.update() }
            .store(in: &cancellables)

        let center = NotificationCenter.default
        for name in [AVCaptureDevice.wasConnectedNotification, AVCaptureDevice.wasDisconnectedNotification] {
            center.publisher(for: name)
                .receive(on: RunLoop.main)
                .sink { [weak self] _ in
                    self?.refreshDevices()
                    self?.update()
                }
                .store(in: &cancellables)
        }
        refreshDevices()
    }

    nonisolated static let log = Logger(subsystem: "io.github.ganeshparajuli11.scriptrecorder", category: "camera")

    func refreshDevices() {
        devices = Self.discovery().devices.map { CameraDevice(id: $0.uniqueID, name: $0.localizedName) }
    }

    /// Call once at launch; afterwards it follows the settings by itself.
    func start() { update() }

    func update() {
        let s = AppSettings.shared
        analyzer.setEnabled(s.eyeTrackingEnabled)
        if !s.eyeTrackingEnabled { GazeTracker.shared.reset() }

        generation += 1
        let token = generation
        // The camera runs only while Camera is on. Eye tracking uses that same
        // camera, so with Camera off nothing holds the camera (no green light).
        if s.cameraEnabled {
            Task { await self.startSession(token: token) }
        } else {
            stopSession()
        }
    }

    func openPrivacySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Camera") {
            NSWorkspace.shared.open(url)
        }
    }

    // MARK: - Session

    private func startSession(token: Int) async {
        guard await ensurePermission(), token == generation else { return }
        guard let device = resolveDevice() else {
            errorMessage = "No camera found. Connect a camera or turn the camera off."
            isRunning = false
            CameraBubble.shared.update()
            return
        }

        let needsNewInput = activeDeviceID != device.uniqueID
        let session = self.session
        let output = self.videoOutput
        let error: String? = await withCheckedContinuation { cont in
            sessionQueue.async {
                var failure: String?
                if needsNewInput || session.inputs.isEmpty {
                    session.beginConfiguration()
                    session.inputs.forEach { session.removeInput($0) }
                    do {
                        let input = try AVCaptureDeviceInput(device: device)
                        if session.canAddInput(input) {
                            session.addInput(input)
                        } else {
                            failure = "This camera can't be used right now."
                        }
                    } catch {
                        failure = "Couldn't open the camera: \(error.localizedDescription)"
                    }
                    if !session.outputs.contains(output), session.canAddOutput(output) {
                        session.addOutput(output)
                    }
                    if session.canSetSessionPreset(.high) { session.sessionPreset = .high }
                    session.commitConfiguration()
                }
                if failure == nil, !session.isRunning {
                    session.startRunning()
                    CameraController.log.notice("Camera session started")
                }
                cont.resume(returning: failure)
            }
        }

        guard token == generation else { return }
        errorMessage = error
        activeDeviceID = error == nil ? device.uniqueID : nil
        isRunning = error == nil
        CameraBubble.shared.update()
    }

    /// Used when quitting: releases the camera without waiting.
    func shutdown() {
        generation += 1
        stopSession()
    }

    private func stopSession() {
        isRunning = false
        activeDeviceID = nil
        CameraBubble.shared.update()
        let session = self.session
        sessionQueue.async {
            let wasRunning = session.isRunning
            if wasRunning { session.stopRunning() }
            // Removing the input releases the camera completely.
            session.beginConfiguration()
            session.inputs.forEach { session.removeInput($0) }
            session.commitConfiguration()
            if wasRunning { CameraController.log.notice("Camera session stopped, camera released") }
        }
    }

    private func ensurePermission() async -> Bool {
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized:
            permissionDenied = false
            return true
        case .notDetermined:
            let granted = await AVCaptureDevice.requestAccess(for: .video)
            permissionDenied = !granted
        default:
            permissionDenied = true
        }
        if permissionDenied {
            errorMessage = "Camera access is off. Allow Script Recorder in System Settings → Privacy & Security → Camera."
            isRunning = false
            CameraBubble.shared.update()
            return false
        }
        errorMessage = nil
        return true
    }

    private func resolveDevice() -> AVCaptureDevice? {
        let all = Self.discovery().devices
        let wanted = AppSettings.shared.cameraDeviceID
        if !wanted.isEmpty, let match = all.first(where: { $0.uniqueID == wanted }) { return match }
        return all.first { $0.deviceType == .builtInWideAngleCamera }
            ?? AVCaptureDevice.default(for: .video)
            ?? all.first
    }

    private static func discovery() -> AVCaptureDevice.DiscoverySession {
        AVCaptureDevice.DiscoverySession(
            deviceTypes: [.builtInWideAngleCamera, .external, .continuityCamera],
            mediaType: .video,
            position: .unspecified
        )
    }
}

// MARK: - Face analysis (runs on the camera's background queue)

/// Runs Apple's Vision face landmarks on camera frames, about 15 times a second,
/// and turns them into gaze features. Never touches the main thread.
final class FaceAnalyzer: NSObject, AVCaptureVideoDataOutputSampleBufferDelegate, @unchecked Sendable {
    var onResult: (@Sendable (GazeFeatures?, TimeInterval) -> Void)?

    private let lock = NSLock()
    private var enabled = false
    private var lastFrameTime: Double = -.infinity
    private let minInterval = 1.0 / 15.0

    private let facesRequest: VNDetectFaceRectanglesRequest = {
        let r = VNDetectFaceRectanglesRequest()
        r.revision = VNDetectFaceRectanglesRequestRevision3 // gives yaw and pitch
        return r
    }()
    private let landmarksRequest: VNDetectFaceLandmarksRequest = {
        let r = VNDetectFaceLandmarksRequest()
        r.revision = VNDetectFaceLandmarksRequestRevision3 // gives pupils
        return r
    }()

    func setEnabled(_ value: Bool) {
        lock.lock(); enabled = value; lock.unlock()
    }

    private var isEnabled: Bool {
        lock.lock(); defer { lock.unlock() }
        return enabled
    }

    func captureOutput(_ output: AVCaptureOutput, didOutput sampleBuffer: CMSampleBuffer, from connection: AVCaptureConnection) {
        guard isEnabled else { return }
        let t = CMSampleBufferGetPresentationTimeStamp(sampleBuffer).seconds
        if t.isFinite {
            guard t - lastFrameTime >= minInterval || t < lastFrameTime else { return }
            lastFrameTime = t
        }
        let features = analyze(sampleBuffer)
        onResult?(features, ProcessInfo.processInfo.systemUptime)
    }

    private func analyze(_ sampleBuffer: CMSampleBuffer) -> GazeFeatures? {
        let handler = VNImageRequestHandler(cmSampleBuffer: sampleBuffer, orientation: .up, options: [:])
        do {
            try handler.perform([facesRequest])
            // Use the biggest face: the person closest to the camera.
            guard let face = facesRequest.results?.max(by: {
                $0.boundingBox.width * $0.boundingBox.height < $1.boundingBox.width * $1.boundingBox.height
            }) else { return nil }

            landmarksRequest.inputFaceObservations = [face]
            try handler.perform([landmarksRequest])
            let marked = landmarksRequest.results?.first
            let landmarks = marked?.landmarks

            func offset(_ eye: VNFaceLandmarkRegion2D?, _ pupil: VNFaceLandmarkRegion2D?) -> Point2? {
                guard let eye, let p = pupil?.normalizedPoints.first else { return nil }
                return GazeMath.pupilOffset(
                    eye: eye.normalizedPoints.map { Point2(x: Double($0.x), y: Double($0.y)) },
                    pupil: Point2(x: Double(p.x), y: Double(p.y))
                )
            }
            let pupils = GazeMath.average([
                offset(landmarks?.leftEye, landmarks?.leftPupil),
                offset(landmarks?.rightEye, landmarks?.rightPupil)
            ])

            let yaw = (marked?.yaw ?? face.yaw)?.doubleValue ?? 0
            let pitch = (marked?.pitch ?? face.pitch)?.doubleValue ?? 0
            return GazeFeatures(yawRadians: yaw, pitchRadians: pitch, pupilOffset: pupils)
        } catch {
            return nil
        }
    }
}

// MARK: - Gaze state for the UI

/// Turns face measurements into "eye contact / reading / away" for the UI and
/// the teleprompter. This is gaze-aware pacing and feedback; it doesn't alter the video.
@MainActor
final class GazeTracker: ObservableObject {
    static let shared = GazeTracker()

    @Published private(set) var output: GazeOutput = .idle
    @Published private(set) var calibration: GazeCalibration

    private var engine: GazeEngine
    private var sampleCollector: (([GazeFeatures]) -> Void)?
    private var collected: [GazeFeatures] = []
    private var collectUntil: TimeInterval = 0
    private var collectionID = 0

    private init() {
        var saved = GazeCalibration.uncalibrated
        if let data = UserDefaults.standard.data(forKey: "gazeCalibration"),
           let decoded = try? JSONDecoder().decode(GazeCalibration.self, from: data) {
            saved = decoded
        }
        calibration = saved
        engine = GazeEngine(calibration: saved)
    }

    /// True when eye tracking is on and a face is being tracked.
    var isActive: Bool { AppSettings.shared.eyeTrackingEnabled && CameraController.shared.isRunning }

    func ingest(_ features: GazeFeatures?, at time: TimeInterval) {
        guard AppSettings.shared.eyeTrackingEnabled else { return }
        let next = engine.process(features, at: time)
        if next != output { output = next }

        if let collector = sampleCollector {
            if let s = engine.smoothed { collected.append(s) }
            if time >= collectUntil {
                sampleCollector = nil
                collector(collected)
                collected = []
            }
        }
    }

    func reset() {
        engine.reset()
        output = .idle
    }

    // MARK: Calibration

    /// Collects smoothed samples for `duration` seconds and returns their mean (nil if no face).
    func collectSamples(for duration: TimeInterval) async -> GazeFeatures? {
        cancelCollection()
        collectionID += 1
        let id = collectionID
        // If no camera frames arrive at all, give up shortly after the deadline.
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(duration + 1.5))
            if self?.collectionID == id { self?.cancelCollection() }
        }
        return await withCheckedContinuation { cont in
            collected = []
            collectUntil = ProcessInfo.processInfo.systemUptime + duration
            sampleCollector = { samples in cont.resume(returning: GazeFeatures.mean(samples)) }
        }
    }

    func cancelCollection() {
        if let collector = sampleCollector {
            sampleCollector = nil
            let samples = collected
            collected = []
            collector(samples)
        }
    }

    func setCalibration(_ c: GazeCalibration) {
        calibration = c
        engine.classifier.calibration = c
        if let data = try? JSONEncoder().encode(c) {
            UserDefaults.standard.set(data, forKey: "gazeCalibration")
        }
    }

    func resetCalibration() {
        setCalibration(.uncalibrated)
    }
}
