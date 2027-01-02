import CrewKit
import Foundation

/// A cache MacCrew knows by name. To teach it another one, add it to `shared/caches.json`, for Windows too: the list, the last check before deleting
/// and the test that compares the two all read this table.
public struct CacheRule {
    public var id: String
    public var title: Words, why: Words, after: Words
    /// Below the home folder. `*` stands for one folder name.
    public var paths: [String]
    /// Apps that must be closed first
    public var close: [String] = []
    /// Left alone until the owner lets it go (the pin on the row)
    public var pinned = false

    public static let all = Shared.caches

    /// Folders with the same four caches inside every Electron app
    static let electron: Set<String> = ["Cache", "Code Cache", "GPUCache", "CachedData"]

    /// Made with Electron for certain: Chromium leaves these beside its "Cache". Any other app may call a folder "Cache" too, and then a person decides.
    static func chromium(_ app: String) -> Bool { ["Local State", "Code Cache", "GPUCache"].contains { FileManager.default.fileExists(atPath: app + "/" + $0) } }

    /// Where Sparkle, the updater inside many Mac apps, keeps the new versions it downloaded
    static let sparkle = "org.sparkle-project.Sparkle"
    /// Whole cache folders that hold nothing but updates (Squirrel, electron-updater)
    static func onlyUpdates(_ folder: String) -> Bool { folder.hasSuffix(".ShipIt") || folder.hasSuffix("-updater") }

    /// A browser Playwright downloaded, such as chromium_headless_shell-1208. Beside them lie profiles of other tools (mcp-chrome-…) in which a person is signed in.
    static func testBrowser(_ folder: String) -> Bool { folder.range(of: "^(chromium|firefox|webkit|ffmpeg|winldd|android)(_[a-z0-9_]+)?-[0-9]+$", options: .regularExpression) != nil }

    static func matches(_ pattern: String, _ path: String) -> Bool {
        let p = pattern.split(separator: "/"), q = path.split(separator: "/")
        return p.count == q.count && zip(p, q).allSatisfy { a, b in a.hasSuffix("*") ? b.hasPrefix(a.dropLast()) : a == b }
    }
}
