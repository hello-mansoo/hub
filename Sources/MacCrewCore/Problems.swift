import Foundation

/// What went wrong, written down where it happens, and made into a mail that the person sees whole before sending it. MacCrew itself sends nothing.
public enum Problems {
    public struct Mail { public let subject, body: String; public let url: URL }

    private static let door = NSLock()
    private static var file: URL { CrewPaths.support.appendingPathComponent("errors.log") }

    /// One line in errors.log. The newest two hundred stay.
    public static func note(_ topic: String, _ what: String, file: URL? = nil) {
        let f = ISO8601DateFormatter(); f.timeZone = .current
        let line = "\(f.string(from: Date()).prefix(19)) \(Shared.version) \(topic): \(hide(what).replacingOccurrences(of: "\n", with: " | "))"
        keep(String(line.prefix(1500)), in: file ?? self.file)
    }
    /// One more line at the end of a file that never holds more than the newest two hundred
    public static func keep(_ line: String, in file: URL) {
        door.lock(); defer { door.unlock() }
        let old = (try? String(contentsOf: file, encoding: .utf8))?.split(separator: "\n").suffix(199) ?? []
        try? (old.joined(separator: "\n") + (old.isEmpty ? "" : "\n") + line + "\n").write(to: file, atomically: true, encoding: .utf8)
    }
    public static func recent(file: URL? = nil) -> [String] { (try? String(contentsOf: file ?? self.file, encoding: .utf8))?.split(separator: "\n").reversed().map(String.init) ?? [] }

    /// Takes out what is private: the names of the person, of their folders and files. Folders that every Mac has stay readable.
    public static func hide(_ text: String, home: String = CrewPaths.home, user: String = NSUserName()) -> String {
        var s = text.replacingOccurrences(of: home, with: "~")
        s = replace(s, "(~|/Users|/Volumes|/private|/var)/[^\\n\"“”‘’'<>|:,;()]*") { path in
            let parts = path.split(separator: "/", omittingEmptySubsequences: true).map(String.init)
            if parts.first == "~", parts.count > 1, parts[1] == "Library" { return parts.count > 4 ? parts.prefix(4).joined(separator: "/") + "/…" : path }
            return (parts.first == "~" ? "~" : "/" + (parts.first ?? "")) + "/…"
        }
        s = replace(s, "“[^”/~\\n]+”") { _ in "“…”" }
        s = replace(s, "(?<![\\w])(\"[^\"/~\\n]+\"|'[^'/~\\n]+')(?![\\w])") { String($0.prefix(1)) + "…" + String($0.prefix(1)) }
        return user.count < 3 ? s : replace(s, "(?i)(?<![\\p{L}\\d])" + NSRegularExpression.escapedPattern(for: user) + "(?![\\p{L}\\d])") { _ in "…" }
    }
    private static func replace(_ s: String, _ pattern: String, _ by: (String) -> String) -> String {
        guard let r = try? NSRegularExpression(pattern: pattern) else { return s }
        var out = s
        for m in r.matches(in: s, range: NSRange(s.startIndex..., in: s)).reversed() { if let a = Range(m.range, in: s), let b = Range(m.range, in: out) { out.replaceSubrange(b, with: by(String(s[a]))) } }
        return out
    }

    /// The program, the system and the machine, in one line
    public static var about: String {
        func ask(_ name: String) -> String { var n = 0; sysctlbyname(name, nil, &n, nil, 0); var b = [CChar](repeating: 0, count: max(1, n)); sysctlbyname(name, &b, &n, nil, 0); return String(cString: b) }
        #if arch(arm64)
        let chip = "Apple silicon"
        #else
        let chip = "Intel"
        #endif
        return "MacCrew \(Shared.version) · macOS \(SelfCheck.system) · \(ask("hw.model")) · \(chip) · \(ProcessInfo.processInfo.physicalMemory >> 30) GB · \(Words.english ? "en" : "ko")"
    }

    /// As many of the newest lines as a mail program takes from a link
    public static func mail(_ topic: Words? = nil, _ what: String = "", lines: [String]? = nil, limit: Int = 6000) -> Mail {
        let what = hide(what), first = what.split(separator: "\n").first.map(String.init) ?? ""
        let subject = "[MacCrew \(Shared.version)] " + (topic.map { first.isEmpty ? $0.text : "\($0.text): \(first.prefix(80))" } ?? t("문제 알림", "A problem"))
        var body = t("무엇을 하다가 생긴 일인지 한 줄만 적어 주세요:", "What were you doing when it happened? One line is enough:") + "\n\n\n---\n"
            + t("아래는 원인을 찾는 데 쓰는 기록입니다. 보내기 싫은 줄은 지우세요.", "What follows helps to find the cause. Delete any line you would rather not send.") + "\n\n" + about + "\n"
        if let topic { body += "\(topic.en): \(what.prefix(600))\n" }
        func link(_ b: String) -> String {
            let free = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
            func code(_ s: String) -> String { s.replacingOccurrences(of: "\n", with: "\r\n").addingPercentEncoding(withAllowedCharacters: free) ?? "" }
            return "mailto:\(Shared.contact)?subject=\(code(subject))&body=\(code(b))"
        }
        for line in lines ?? recent() { if link(body + line + "\n").count > limit { break }; body += line + "\n" }
        return Mail(subject: subject, body: body, url: URL(string: link(body))!)
    }

    /// What macOS wrote down when MacCrew ended by itself after that moment: the kind of end, and where in the program
    public static func crash(after: Date, folder: String = CrewPaths.home + "/Library/Logs/DiagnosticReports") -> String? {
        let f = FileManager.default
        let all = ((try? f.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasPrefix("MacCrew-") && $0.hasSuffix(".ips") }.map { folder + "/" + $0 }
        let new = all.compactMap { p in ((try? f.attributesOfItem(atPath: p))?[.modificationDate] as? Date).map { (p, $0) } }.filter { $0.1 > after }.max { $0.1 < $1.1 }
        guard let new, let text = try? String(contentsOfFile: new.0, encoding: .utf8), let cut = text.firstIndex(of: "\n"),
              let j = try? JSONSerialization.jsonObject(with: Data(text[text.index(after: cut)...].utf8)) as? [String: Any] else { return nil }
        let e = j["exception"] as? [String: Any], end = (j["termination"] as? [String: Any])?["indicator"] as? String
        let images = (j["usedImages"] as? [[String: Any]])?.map { $0["name"] as? String ?? "?" } ?? [], threads = j["threads"] as? [[String: Any]] ?? [], n = j["faultingThread"] as? Int ?? 0
        let frames = (n < threads.count ? threads[n]["frames"] as? [[String: Any]] : nil)?.prefix(12).map { f -> String in
            let i = f["imageIndex"] as? Int ?? -1
            return (images.indices.contains(i) ? images[i] : "?") + " " + (f["symbol"] as? String ?? "+\(f["imageOffset"] as? Int ?? 0)")
        } ?? []
        return ([e?["type"] as? String, e?["signal"] as? String, end].compactMap { $0 }.joined(separator: " ") + "\n" + frames.joined(separator: "\n"))
    }
}
