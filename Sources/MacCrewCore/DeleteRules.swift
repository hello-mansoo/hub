import CrewKit
import Foundation

/// The only places MacCrew may delete from for good (`refusal`), and the only ones it may move to the Trash (`trashRefusal`).
/// Checked when a list is made and again right before each delete. MacCrew deletes as the person, never as root,
/// so macOS itself refuses everything that belongs to the system or to another account.
public struct DeleteRules {
    let home: String
    let scratch: String

    public init(home: String = CrewPaths.home, scratch: String = "/private/tmp/claude-\(getuid())") {
        self.home = home; self.scratch = scratch
    }

    /// nil when the path may be deleted, otherwise the reason it may not
    public func refusal(_ path: String) -> Words? { check(path, allowed) }

    /// The same for the Trash: a person's own files, one folder deep or more, and what work left behind
    public func trashRefusal(_ path: String) -> Words? { check(path, mayBeTrashed) }

    /// Folders with a person's own files, as Finder names them in Korean
    public static let own = ["Desktop": "바탕화면", "Documents": "문서", "Downloads": "다운로드", "Movies": "동영상", "Music": "음악", "Pictures": "사진"]

    private func check(_ path: String, _ allowed: (String) -> Bool) -> Words? {
        let parts = path.split(separator: "/", omittingEmptySubsequences: false).dropFirst()
        if !path.hasPrefix("/") || parts.contains(where: { $0.isEmpty || $0 == "." || $0 == ".." }) { return Words("경로가 올바르지 않습니다", "Not a proper path") }
        guard allowed(path) else { return Words("지워도 되는 자리가 아닙니다", "Not a place MacCrew may delete from") }
        var s = stat()
        guard lstat(path, &s) == 0 else { return nil }  // gone already
        if s.st_mode & S_IFMT == S_IFLNK { return Words("다른 곳을 가리키는 링크입니다", "A link to another place") }
        if s.st_uid != getuid() { return Words("내 파일이 아닙니다", "Belongs to somebody else") }
        // A link higher up could lead somewhere else
        let parent = (path as NSString).deletingLastPathComponent
        guard let real = realpath(parent, nil) else { return Words("경로를 확인할 수 없습니다", "The path cannot be checked") }
        defer { free(real) }
        if String(cString: real) != parent { return Words("다른 곳으로 이어지는 경로입니다", "The path leads somewhere else") }
        return nil
    }

    private func below(_ path: String, _ root: String, atLeast: Int = 1) -> [Substring]? {
        guard path.hasPrefix(root + "/") else { return nil }
        let rest = path.dropFirst(root.count + 1).split(separator: "/")
        return rest.count >= atLeast ? rest : nil
    }

    private func mayBeTrashed(_ path: String) -> Bool {
        if below(path, scratch, atLeast: 2) != nil || below(path, home + "/orca/research-archives", atLeast: 2) != nil { return true }
        guard let rest = below(path, home, atLeast: 2), Self.own[String(rest[0])] != nil else { return false }
        // A photo library or an app looks like one file in Finder; a part of it alone must not go
        return !rest.contains { $0.lowercased().hasSuffix("library") || $0.hasSuffix(".app") || $0.hasSuffix(".bundle") || $0 == ".git" }
    }

    private func allowed(_ path: String) -> Bool {
        func below(_ root: String, atLeast: Int = 1) -> [Substring]? { self.below(path, root, atLeast: atLeast) }
        let name = (path as NSString).lastPathComponent
        let named = path.hasPrefix(home + "/") && CacheRule.all.contains { $0.paths.contains { CacheRule.matches($0, String(path.dropFirst(home.count + 1))) } }
        // The hand edits an editor remembers cannot be made again. JetBrains keeps them in LocalHistory, and throws that away by itself once "caches" beside it is gone.
        if path.contains("/LocalHistory") { return false }
        if let rest = below(home + "/Library/Caches"), rest[0] == "JetBrains" || rest == ["Google"] || rest[0] == "Google" && rest[1].hasPrefix("AndroidStudio") { return named }
        if let rest = below(home + "/Library/Caches") { return rest[0] != "ms-playwright" || rest.count == 2 && CacheRule.testBrowser(String(rest[1])) }
        if let rest = below(home + "/Library/Application Support"), rest.count == 2, CacheRule.electron.contains(String(rest[1])) { return true }
        if named { return true }
        if below(home + "/.Trash") != nil { return true }
        if TreeWalker.generatedNames.contains(name) {
            if below(scratch, atLeast: 3) != nil { return true }
            // In a project of the home folder, never inside ~/Library or a hidden folder such as ~/.nvm
            if let rest = below(home, atLeast: 2), rest[0] != "Library", !rest[0].hasPrefix(".") { return true }
        }
        return false
    }
}
