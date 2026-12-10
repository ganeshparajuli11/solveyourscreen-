// swift-tools-version:6.0
import PackageDescription

let package = Package(
    name: "ScriptRecorder",
    platforms: [.macOS(.v15)],
    targets: [
        .executableTarget(
            name: "ScriptRecorder",
            path: "Sources/ScriptRecorder"
        )
    ],
    swiftLanguageModes: [.v5]
)
