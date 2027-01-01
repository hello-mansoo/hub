// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "MacCrew",
    platforms: [.macOS(.v15)],
    targets: [
        .target(name: "MacCrewCore"),
        .executableTarget(name: "MacCrew", dependencies: ["MacCrewCore"]),
        .testTarget(name: "MacCrewCoreTests", dependencies: ["MacCrewCore"]),
    ],
    swiftLanguageModes: [.v5]
)
