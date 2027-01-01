// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "Hub",
    platforms: [.macOS(.v15)],
    targets: [
        .target(name: "HubCore"),
        .executableTarget(name: "Hub", dependencies: ["HubCore"]),
        .testTarget(name: "HubCoreTests", dependencies: ["HubCore"]),
    ],
    swiftLanguageModes: [.v5]
)
