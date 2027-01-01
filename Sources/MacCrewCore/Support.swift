import Foundation

/// Sizes the way Finder writes them: 1GB is 1,000,000,000 bytes.
public func sizeText(_ bytes: Int64) -> String {
    let b = Double(max(0, bytes))
    if b >= 99.95e9 { return String(format: "%.0fGB", b / 1e9) }
    if b >= 0.9995e9 { return String(format: "%.1fGB", b / 1e9) }
    if b >= 1e6 { return String(format: "%.0fMB", b / 1e6) }
    return b == 0 ? "0MB" : t("1MB 미만", "under 1MB")
}

public func agoText(_ date: Date, now: Date = Date()) -> String {
    let s = Int(now.timeIntervalSince(date))
    if s < 60 { return t("방금", "just now") }
    if s < 3600 { return t("\(s / 60)분 전", "\(s / 60) min ago") }
    if s < 86400 { return t("\(s / 3600)시간 전", "\(s / 3600) h ago") }
    if s < 86400 * 60 { return t("\(s / 86400)일 전", "\(s / 86400) d ago") }
    return t("\(s / 86400 / 30)달 전", "\(s / 86400 / 30) mo ago")
}

public enum CrewPaths {
    public static let home = FileManager.default.homeDirectoryForCurrentUser.path
    public static var support: URL {
        let url = URL(fileURLWithPath: home + "/Library/Application Support/MacCrew")
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }
    /// A path as a person reads it: the home folder is `~`.
    public static func short(_ path: String) -> String {
        path.hasPrefix(home) ? "~" + path.dropFirst(home.count) : path
    }
}

public struct ShellResult {
    public let status: Int32
    public let out: String
    public let err: String
    public var ok: Bool { status == 0 }
}

public enum Shell {
    private final class Box: @unchecked Sendable { var data = Data() }

    /// Runs a program without a shell. Stops it after `timeout` seconds (status 124).
    ///
    /// Each pipe has a thread of its own and the end is a signal, not `waitUntilExit`:
    /// that one needs the run loop of its thread and hangs when several threads wait at once.
    public static func run(_ path: String, _ args: [String] = [], timeout: TimeInterval = 20) -> ShellResult {
        let p = Process(), out = Pipe(), err = Pipe(), ended = DispatchSemaphore(value: 0)
        p.executableURL = URL(fileURLWithPath: path)
        p.arguments = args
        p.standardOutput = out
        p.standardError = err
        p.standardInput = FileHandle.nullDevice
        p.terminationHandler = { _ in ended.signal() }
        do { try p.run() } catch { return ShellResult(status: 127, out: "", err: error.localizedDescription) }
        let read = DispatchGroup(), o = Box(), e = Box()
        for (pipe, box) in [(out, o), (err, e)] {
            read.enter()
            Thread.detachNewThread { box.data = pipe.fileHandleForReading.readDataToEndOfFile(); read.leave() }
        }
        var late = false
        if ended.wait(timeout: .now() + timeout) == .timedOut {
            late = true
            p.terminate()
            if ended.wait(timeout: .now() + 2) == .timedOut { kill(p.processIdentifier, SIGKILL); ended.wait() }
        }
        // A program it left behind may hold the pipe open; its words are not ours to wait for
        guard read.wait(timeout: .now() + 2) == .success else { return ShellResult(status: late ? 124 : p.terminationStatus, out: "", err: "") }
        return ShellResult(status: late ? 124 : p.terminationStatus, out: String(decoding: o.data, as: UTF8.self), err: String(decoding: e.data, as: UTF8.self))
    }
}
