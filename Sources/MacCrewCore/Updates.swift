import Foundation
import Security

/// A newer MacCrew: looked for on the page of this project, and put in the place of this one. Nothing is sent. The number of the
/// newest version is read once an hour, by the clock that looks at the free space every ten minutes anyway, and when somebody opens MacCrew. What was fetched is used only if it carries the signature of the one that runs.
public enum Updates {
    public struct Problem: LocalizedError { public let words: Words; public var errorDescription: String? { words.text } }

    /// A test signs a MacCrew that looks in a folder instead
    static let page = Bundle.main.object(forInfoDictionaryKey: "MacCrewUpdates") as? String ?? Shared.page
    /// The version that runs
    public static let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? Shared.version
    public static func changes(_ v: String) -> String { Shared.page + "/releases/tag/v" + v }

    /// The last look was less than an hour ago. The clock comes a little early or late, so a minute less is an hour too.
    public static func soon(since last: Date?, now: Date = Date()) -> Bool { last.map { (0..<3540).contains(now.timeIntervalSince($0)) } ?? false }

    static func numbers(_ v: String) -> [Int]? { v.range(of: "^[0-9]{1,5}([.][0-9]{1,5}){2}$", options: .regularExpression) == nil ? nil : v.split(separator: ".").compactMap { Int($0) } }
    public static func newer(_ a: String, than b: String) -> Bool { numbers(a).flatMap { x in numbers(b).map { $0.lexicographicallyPrecedes(x) } } ?? false }

    /// The first line of update.txt is the newest version; the second one is for Windows
    public static func latest() async throws -> String {
        let file = try await get("/releases/latest/download/update.txt"); defer { try? FileManager.default.removeItem(at: file) }
        guard let text = try? String(contentsOf: file, encoding: .utf8), let first = text.split(whereSeparator: \.isNewline).first.map(String.init), numbers(first) != nil else { throw Problem(words: unreadable) }
        return first
    }

    /// Fetches that version into a folder of its own and checks it. The folder above the app is for the caller to delete.
    public static func fetch(_ v: String) async throws -> String {
        let image = try await get("/releases/download/v\(v)/MacCrew.dmg"); defer { try? FileManager.default.removeItem(at: image) }
        let f = FileManager.default, folder = f.temporaryDirectory.path + "/MacCrew-update-\(getpid())", disk = folder + "/disk", app = folder + "/MacCrew.app"
        try? f.removeItem(atPath: folder)
        try f.createDirectory(atPath: disk, withIntermediateDirectories: true)
        do {
            guard Shell.run("/usr/bin/hdiutil", ["attach", "-quiet", "-nobrowse", "-noautoopen", "-readonly", "-mountpoint", disk, image.path], timeout: 60).ok else { throw Problem(words: unreadable) }
            defer { _ = Shell.run("/usr/bin/hdiutil", ["detach", "-quiet", "-force", disk]) }
            try f.copyItem(atPath: disk + "/MacCrew.app", toPath: app)
            try check(app, v)
            return app
        } catch { try? f.removeItem(atPath: folder); throw error }
    }
    /// For the pictures
    public static var example: Words { unreadable }
    static let unreadable = Words("받은 파일을 읽지 못했습니다. 잠시 뒤 다시 해 보세요", "The download could not be read. Try again in a while")

    /// Is this MacCrew v, made by whoever made the one that runs?
    public static func check(_ app: String, _ v: String, like rule: SecRequirement? = mine) throws {
        var code: SecStaticCode?
        let all = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSCheckNestedCode | kSecCSStrictValidate)
        guard let rule, SecStaticCodeCreateWithPath(URL(fileURLWithPath: app) as CFURL, [], &code) == errSecSuccess, let code, SecStaticCodeCheckValidity(code, all, rule) == errSecSuccess,
              (NSDictionary(contentsOfFile: app + "/Contents/Info.plist")?["CFBundleShortVersionString"] as? String) == v
        else { throw Problem(words: Words("서명이 지금 앱과 달라서 바꾸지 않았습니다. 받는 곳에서 새로 받으세요", "Its signature is not that of this app, so nothing was changed. Download it from the page instead")) }
    }
    /// What macOS itself goes by when it asks whether an app is still the same one
    public static var mine: SecRequirement? {
        var me: SecCode?, file: SecStaticCode?, rule: SecRequirement?
        guard SecCodeCopySelf([], &me) == errSecSuccess, let me, SecCodeCopyStaticCode(me, [], &file) == errSecSuccess, let file, SecCodeCopyDesignatedRequirement(file, [], &rule) == errSecSuccess else { return nil }
        return rule
    }

    private static func get(_ path: String) async throws -> URL {
        // Without cookies and without a cache on the disk
        let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 20; c.timeoutIntervalForResource = 300
        let s = URLSession(configuration: c); defer { s.finishTasksAndInvalidate() }
        let (file, answer) = try await s.download(from: URL(string: page + path)!)
        if let h = answer as? HTTPURLResponse, h.statusCode != 200 { try? FileManager.default.removeItem(at: file); throw Problem(words: Words("받는 곳이 답하지 않습니다 (\(h.statusCode))", "The page does not answer (\(h.statusCode))")) }
        return file
    }
}
