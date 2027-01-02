import CrewKit
import Foundation

/// A small program MacCrew looks after. Any script or app can join by putting a JSON file into
/// `~/Library/Application Support/MacCrew/tools` (docs/ADD_A_TOOL.md); MacCrew itself does not have to be built again.
public struct Tool: Codable, Identifiable, Equatable {
    public var id: String
    public var name: String
    public var summary: String
    /// An SF Symbol name
    public var icon: String?
    /// Programs with their arguments. No shell reads them.
    public var start: [String]?
    public var stop: [String]?
    /// Answers 0 while the tool is on
    public var status: [String]?
    /// A page, a file or an app to open
    public var open: String?
    public var log: String?

    public init(id: String, name: String, summary: String, icon: String? = nil, start: [String]? = nil, stop: [String]? = nil, status: [String]? = nil, open: String? = nil, log: String? = nil) {
        self.id = id; self.name = name; self.summary = summary; self.icon = icon; self.start = start; self.stop = stop; self.status = status; self.open = open; self.log = log
    }

    public var problem: String? {
        if id.isEmpty || id.contains("/") { return t("id가 올바르지 않습니다", "the id is not valid") }
        for (name, command) in [("start", start), ("stop", stop), ("status", status)] {
            guard let command else { continue }
            guard let first = command.first, first.hasPrefix("/") || first.hasPrefix("~/") else { return t("\(name)은 전체 경로로 시작해야 합니다", "\(name) must start with a full path") }
        }
        if (start == nil) != (stop == nil) || (start != nil && status == nil) { return t("start, stop, status는 함께 있어야 합니다", "start, stop and status belong together") }
        return nil
    }
    public static func expand(_ s: String) -> String { s.hasPrefix("~/") ? CrewPaths.home + s.dropFirst(1) : s }
}

/// macOS gives a program the permissions of the app that started it. A tool is somebody else's program behind a JSON file any
/// program can write, so with MacCrew's Full Disk Access it could read everything. This starts it as an app of its own, with only
/// the permissions it was given itself. The call is not in Apple's headers (Chromium, LLDB and Qt Creator use it too):
/// when it is missing one day, tools do not start, and the self check says so.
public enum Apart {
    private static func find(_ name: String) -> UnsafeMutableRawPointer? { dlsym(UnsafeMutableRawPointer(bitPattern: -2), name) }

    /// Turns this process into the program
    public static func become(_ command: [String]) -> Never {
        typealias Disclaim = @convention(c) (UnsafeMutablePointer<posix_spawnattr_t?>, Int32) -> Int32
        guard let f = find("responsibility_spawnattrs_setdisclaim") else { exit(126) }
        var attr: posix_spawnattr_t?
        posix_spawnattr_init(&attr)
        posix_spawnattr_setflags(&attr, Int16(POSIX_SPAWN_SETEXEC))
        guard unsafeBitCast(f, to: Disclaim.self)(&attr, 1) == 0 else { exit(126) }
        var argv: [UnsafeMutablePointer<CChar>?] = command.map { strdup($0) } + [nil]
        var pid: pid_t = 0
        _ = posix_spawn(&pid, command[0], nil, &attr, &argv, environ)
        exit(127)
    }
    /// Whether macOS counts this process as an app of its own
    public static func standsAlone() -> Bool {
        typealias Responsible = @convention(c) (pid_t) -> pid_t
        return find("responsibility_get_pid_responsible_for_pid").map { unsafeBitCast($0, to: Responsible.self)(getpid()) == getpid() } ?? false
    }
}

public enum Tools {
    public static var folder: URL { CrewPaths.support.appendingPathComponent("tools") }

    public static func read(_ folder: URL = Tools.folder) -> (tools: [Tool], problems: [String]) {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        var tools: [Tool] = [], problems: [String] = []
        for url in ((try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? []).sorted(by: { $0.path < $1.path }) where url.pathExtension == "json" {
            guard let data = try? Data(contentsOf: url), let tool = try? JSONDecoder().decode(Tool.self, from: data) else {
                problems.append(url.lastPathComponent + ": " + t("읽을 수 없습니다", "cannot be read")); continue
            }
            if let p = tool.problem { problems.append("\(url.lastPathComponent): \(p)") } else { tools.append(tool) }
        }
        return (tools, problems)
    }

    /// MacCrew's own program file, set by the app. A tool is started through it (`Apart`), so that it does not get MacCrew's permissions.
    public nonisolated(unsafe) static var through: String?

    public static func run(_ command: [String], timeout: TimeInterval = 15) -> ShellResult {
        let program = Tool.expand(command[0]), args = command.dropFirst().map(Tool.expand)
        return through.map { Shell.run($0, ["--apart", program] + args, timeout: timeout) } ?? Shell.run(program, args, timeout: timeout)
    }
    public static func isOn(_ t: Tool) -> Bool? { t.status.map { run($0, timeout: 5).ok } }
}
