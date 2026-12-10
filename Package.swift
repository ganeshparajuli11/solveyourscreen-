// swift-tools-version:6.0
import PackageDescription

let package = Package(
    name: "ScriptRecorder",
    platforms: [.macOS(.v15)],
    targets: [
        // Pure maths for eye tracking (no camera, no UI), so it can be unit-tested.
        .target(
            name: "GazeCore",
            path: "Sources/GazeCore"
        ),
        .executableTarget(
            name: "ScriptRecorder",
            dependencies: ["GazeCore"],
            path: "Sources/ScriptRecorder"
        ),
        .testTarget(
            name: "GazeCoreTests",
            dependencies: ["GazeCore"],
            path: "Tests/GazeCoreTests"
        )
    ],
    swiftLanguageModes: [.v5]
)
