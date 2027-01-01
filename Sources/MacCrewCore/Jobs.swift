import CrewKit
import Foundation

/// A program macOS starts by itself at a login or at a set time (`~/Library/LaunchAgents`).
public struct Job: Identifiable, Equatable {
    public var id: String { label }
    public var label: String
    public var plist: String
    public var program: String
    public var when: String
    public var log: String?
    /// Made by the owner rather than brought by an app
    public var mine: Bool
    public var loaded = false
    public var disabled = false
    public var pid: Int?
    public var lastExit: Int?
    /// macOS 27 does not load a plist that still carries the mark of a download
    public var quarantined = false
    public init(label: String, plist: String, program: String, when: String, log: String?, mine: Bool, quarantined: Bool = false) {
        self.label = label; self.plist = plist; self.program = program; self.when = when; self.log = log; self.mine = mine; self.quarantined = quarantined
    }

    public var state: String {
        if let pid { return t("실행 중 (\(pid))", "Running (\(pid))") }
        if disabled { return t("꺼 둠", "Turned off") }
        if !loaded { return t("꺼짐", "Off") }
        if let lastExit, lastExit != 0 { return t("대기 중 · 마지막 실행 실패 (\(lastExit))", "Waiting · last run failed (\(lastExit))") }
        return t("대기 중", "Waiting")
    }
    public var on: Bool { loaded && !disabled }
}

public enum Jobs {
    public static let folder = CrewPaths.home + "/Library/LaunchAgents"
    static var domain: String { "gui/\(getuid())" }

    public static func read(folder: String = Jobs.folder, home: String = CrewPaths.home) -> [Job] {
        let names = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasSuffix(".plist") }.sorted()
        return names.compactMap { name in
            let path = folder + "/" + name
            guard let data = FileManager.default.contents(atPath: path),
                  let d = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any],
                  let label = d["Label"] as? String else { return nil }
            let args = d["ProgramArguments"] as? [String] ?? [d["Program"] as? String].compactMap { $0 }
            let mine = args.contains { $0.hasPrefix(home + "/") && !$0.hasPrefix(home + "/Library/") } && !label.hasPrefix("com.google.") && !label.hasPrefix("com.microsoft.")
            return Job(label: label, plist: path, program: args.joined(separator: " "), when: schedule(d),
                       log: d["StandardErrorPath"] as? String ?? d["StandardOutPath"] as? String, mine: mine,
                       quarantined: getxattr(path, "com.apple.quarantine", nil, 0, 0, 0) >= 0)
        }
    }

    /// Adds what launchd knows now. One `launchctl` call for all of them.
    public static func withState(_ jobs: [Job]) -> [Job] {
        let list = parseList(Shell.run("/bin/launchctl", ["list"], timeout: 10).out)
        let off = parseDisabled(Shell.run("/bin/launchctl", ["print-disabled", domain], timeout: 10).out)
        return jobs.map { job in
            var j = job
            if let s = list[j.label] { j.loaded = true; j.pid = s.pid; j.lastExit = s.exit }
            j.disabled = off.contains(j.label)
            return j
        }
    }

    public static func parseList(_ out: String) -> [String: (pid: Int?, exit: Int?)] {
        var all: [String: (pid: Int?, exit: Int?)] = [:]
        for line in out.split(separator: "\n") {
            let c = line.split(separator: "\t")
            if c.count == 3, c[2] != "Label" { all[String(c[2])] = (Int(c[0]), Int(c[1])) }
        }
        return all
    }

    public static func parseDisabled(_ out: String) -> Set<String> {
        // "com.example.job" => disabled   (older systems: => true)
        Set(out.split(separator: "\n").compactMap { line in
            guard let arrow = line.range(of: "=>") else { return nil }
            let value = line[arrow.upperBound...].trimmingCharacters(in: .whitespaces)
            guard value == "disabled" || value == "true" else { return nil }
            return line[..<arrow.lowerBound].trimmingCharacters(in: CharacterSet(charactersIn: " \t\""))
        })
    }

    public static func schedule(_ d: [String: Any]) -> String {
        var parts: [String] = []
        if let every = d["StartInterval"] as? Int { parts.append(every % 3600 == 0 ? t("\(every / 3600)시간마다", "every \(every / 3600) h") : every % 60 == 0 ? t("\(every / 60)분마다", "every \(every / 60) min") : t("\(every)초마다", "every \(every) s")) }
        let times = (d["StartCalendarInterval"] as? [[String: Int]]) ?? [d["StartCalendarInterval"] as? [String: Int]].compactMap { $0 }
        if !times.isEmpty {
            let texts = times.map(time)
            parts.append(texts.count > 3 ? texts.prefix(3).joined(separator: ", ") + t(" 외 \(texts.count - 3)번", " and \(texts.count - 3) more") : texts.joined(separator: ", "))
        }
        if d["KeepAlive"] as? Bool == true || d["KeepAlive"] is [String: Any] { parts.append(t("늘 실행", "always")) }
        else if d["RunAtLoad"] as? Bool == true { parts.append(t("로그인할 때", "at login")) }
        return parts.isEmpty ? t("부를 때만", "only when asked") : parts.joined(separator: " · ")
    }

    private static func time(_ at: [String: Int]) -> String {
        var day = t("매일", "daily")
        if let m = at["Month"], let d = at["Day"] { day = t("매년 \(m)월 \(d)일", "yearly \(m)/\(d)") }
        else if let d = at["Day"] { day = t("매달 \(d)일", "monthly on the \(d).") }
        else if let w = at["Weekday"] { day = t("매주 " + ["일", "월", "화", "수", "목", "금", "토", "일"][min(7, max(0, w))] + "요일", ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"][min(7, max(0, w))]) }
        guard let h = at["Hour"] else { return at.count < 2 && at["Minute"] != nil ? t("매시 \(at["Minute"] ?? 0)분", "hourly at :\(at["Minute"] ?? 0)") : day }
        return day + String(format: " %02d:%02d", h, at["Minute"] ?? 0)
    }

    @discardableResult public static func turnOn(_ j: Job) -> ShellResult {
        _ = Shell.run("/bin/launchctl", ["enable", "\(domain)/\(j.label)"])
        return Shell.run("/bin/launchctl", ["bootstrap", domain, j.plist])
    }
    /// Stays off after the next login too. The file is not touched.
    @discardableResult public static func turnOff(_ j: Job) -> ShellResult {
        let r = Shell.run("/bin/launchctl", ["bootout", "\(domain)/\(j.label)"])
        let d = Shell.run("/bin/launchctl", ["disable", "\(domain)/\(j.label)"])
        return j.loaded ? r : d
    }
    @discardableResult public static func runNow(_ j: Job) -> ShellResult { Shell.run("/bin/launchctl", ["kickstart", "\(domain)/\(j.label)"]) }
}
