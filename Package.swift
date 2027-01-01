// swift-tools-version: 6.0
import Foundation
import PackageDescription

// The foundation every app of this family stands on. A copy beside this folder is used instead of the published one when there is one.
let here = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
let beside = FileManager.default.fileExists(atPath: here.deletingLastPathComponent().appendingPathComponent("crewkit/Package.swift").path) && ProcessInfo.processInfo.environment["CREWKIT_PUBLISHED"] == nil
let crewkit: Package.Dependency = beside ? .package(path: "../crewkit") : .package(url: "https://github.com/hello-mansoo/crewkit", from: "0.1.0")

let package = Package(
    name: "MacCrew",
    platforms: [.macOS(.v15)],
    dependencies: [crewkit],
    targets: [
        .target(name: "MacCrewCore", dependencies: [.product(name: "CrewKit", package: "crewkit")]),
        .executableTarget(name: "MacCrew", dependencies: ["MacCrewCore", .product(name: "CrewKit", package: "crewkit"), .product(name: "CrewUI", package: "crewkit")]),
        .testTarget(name: "MacCrewCoreTests", dependencies: ["MacCrewCore", .product(name: "CrewKit", package: "crewkit")]),
    ],
    swiftLanguageModes: [.v5]
)
