import CrewKit
import Foundation
import IOKit

/// Something running, added up by app. CPU time is counted by macOS from the start of a program, so one look is enough:
/// MacCrew does not have to sit and watch, which would cost battery itself.
public struct ProgramUse: Identifiable, Equatable {
    public var id: String { path }
    public var name: String
    /// The app, or the program file when it is not in one
    public var path: String
    public var pids: [Int32]
    public var cpu: TimeInterval
    /// How long the oldest of its processes has been running
    public var age: TimeInterval
    /// Belongs to this user, so it can be closed without a password
    public var mine: Bool
    /// Share of one processor core at this moment, 1 = a whole core. nil when it was not measured.
    public var now: Double?
    /// CPU time for each day it has been running. Short-lived programs are not blown up to a day.
    public var perDay: TimeInterval { cpu / max(1, age / 86400) }
    public init(name: String, path: String, pids: [Int32], cpu: TimeInterval, age: TimeInterval, mine: Bool) {
        self.name = name; self.path = path; self.pids = pids; self.cpu = cpu; self.age = age; self.mine = mine
    }
}

public enum Programs {
    public struct Process: Equatable { public var pid: Int32, uid: UInt32, cpu: TimeInterval, age: TimeInterval, path: String }

    /// `ps` may look at programs of other users (the bank programs run as root); MacCrew itself may not
    public static func processes() -> [Process] { parse(Shell.run("/bin/ps", ["-axww", "-o", "pid=,uid=,time=,etime=,comm="], timeout: 10).out) }

    public static func parse(_ out: String) -> [Process] {
        out.split(separator: "\n").compactMap { line in
            let c = line.split(maxSplits: 4, omittingEmptySubsequences: true, whereSeparator: { $0 == " " })
            guard c.count == 5, let pid = Int32(c[0]), let uid = UInt32(c[1]) else { return nil }
            return Process(pid: pid, uid: uid, cpu: seconds(c[2]), age: seconds(c[3]), path: c[4].trimmingCharacters(in: .whitespaces))
        }
    }

    /// "554:13.64", "01:02:03", "19-02:37:28"
    public static func seconds(_ s: Substring) -> TimeInterval {
        let days = s.split(separator: "-")
        let clock = (days.last ?? "").split(separator: ":").reduce(0.0) { $0 * 60 + (Double($1) ?? 0) }
        return clock + (days.count == 2 ? (Double(days[0]) ?? 0) * 86400 : 0)
    }

    /// Two looks, `seconds` apart: what each app uses now, and since it started. Blocks for that long.
    public static func use(over seconds: TimeInterval = 2) -> (all: [Process], apps: [ProgramUse]) {
        let first = processes(), start = Date()
        Thread.sleep(forTimeInterval: seconds)
        let second = processes(), passed = Date().timeIntervalSince(start)
        return (second, byApp(second, before: first, passed: passed))
    }

    public static func byApp(_ all: [Process], before: [Process]? = nil, passed: TimeInterval = 1, me: UInt32 = getuid()) -> [ProgramUse] {
        var found: [String: ProgramUse] = [:]
        let earlier = Dictionary((before ?? []).map { ($0.pid, $0.cpu) }) { a, _ in a }
        for p in all where p.pid > 1 && !p.path.isEmpty {
            // A command line tool may give only its name
            let parts = p.path.split(separator: "/")
            let end = parts.firstIndex { $0.hasSuffix(".app") || $0.hasSuffix(".appex") } ?? parts.count - 1
            let path = (p.path.hasPrefix("/") ? "/" : "") + parts[...end].joined(separator: "/")
            let name = parts[end].hasSuffix(".appex") ? String(parts[end].dropLast(6)) : parts[end].hasSuffix(".app") ? String(parts[end].dropLast(4)) : String(parts[end])
            var u = found[path] ?? ProgramUse(name: name, path: path, pids: [], cpu: 0, age: 0, mine: true)
            u.pids.append(p.pid); u.cpu += p.cpu; u.age = max(u.age, p.age); u.mine = u.mine && p.uid == me
            if before != nil { u.now = (u.now ?? 0) + max(0, p.cpu - (earlier[p.pid] ?? p.cpu)) / max(0.1, passed) }
            found[path] = u
        }
        return found.values.sorted { $0.perDay > $1.perDay }
    }
}

/// What a program is, for the names nobody recognises
public enum Known {
    public static func about(_ u: ProgramUse) -> Words? {
        if let b = BankProgram.all.first(where: { $0.owns(u.path + "/") || $0.owns(u.path) }) { return Words("은행 보안 프로그램 · ", "Bank security program · ") + b.maker }
        return table[u.name] ?? (u.path.hasPrefix("/System/") || u.path.hasPrefix("/usr/") || u.path.hasPrefix("/sbin/") ? Words("macOS의 일부", "Part of macOS") : nil)
    }
    static let table: [String: Words] = [
        "WindowServer": Words("화면을 그리는 macOS. 움직이는 화면이 많으면 늘어납니다", "macOS drawing the screen. More movement, more work"),
        "Storage": Words("시스템 설정의 저장 공간 화면. 설정을 닫아도 남을 수 있고, 꺼도 됩니다", "The Storage page of System Settings. May stay after Settings closes; safe to close"),
        "mds_stores": Words("Spotlight 색인. 파일이 많이 바뀌면 늘어납니다", "The Spotlight index. Grows when many files change"),
        "mds": Words("Spotlight 색인", "The Spotlight index"), "fseventsd": Words("파일이 바뀐 것을 알리는 macOS", "macOS noting changed files"),
        "trustd": Words("인증서를 확인하는 macOS", "macOS checking certificates"), "kernel_task": Words("macOS의 중심. 맥이 뜨거우면 일부러 늘어납니다", "The core of macOS. Grows on purpose when the Mac is hot"),
        "launchd": Words("모든 프로그램을 시작하는 macOS", "macOS starting every program"), "airportd": Words("Wi-Fi", "Wi-Fi"), "bluetoothd": Words("블루투스", "Bluetooth"),
        "Finder": Words("파일 창과 바탕화면", "File windows and the desktop"), "Docker": Words("컨테이너가 켜져 있으면 계속 씁니다", "Keeps working while containers run"),
        "claude": Words("Claude Code 세션", "Claude Code sessions"), "node": Words("JavaScript 프로그램", "JavaScript programs"),
    ]
    /// May be closed from MacCrew: an app of this user, never a part of macOS that the Mac needs
    public static func closable(_ u: ProgramUse) -> Bool {
        guard u.mine, u.path.hasPrefix("/") else { return false }
        if u.path.hasPrefix("/System/") { return u.name == "Storage" && u.path.hasSuffix(".appex") }
        return u.path.hasSuffix(".app")
    }
}

public func spanText(_ s: TimeInterval) -> String {
    let m = Int(s / 60)
    if m < 1 { return t("1분 미만", "under a minute") }
    if m < 60 { return t("\(m)분", "\(m) min") }
    if m < 60 * 48 { return m % 60 == 0 ? t("\(m / 60)시간", "\(m / 60) h") : t("\(m / 60)시간 \(m % 60)분", "\(m / 60) h \(m % 60) min") }
    return t("\(m / 1440)일", "\(m / 1440) days")
}

/// Security programs that Korean banks and public offices ask for. They start by themselves at boot and never stop,
/// though only the sites that want them need them. To add one: what it is, where it lives, and the jobs that start it.
public struct BankProgram: Identifiable, Equatable {
    public struct Job: Equatable {
        public var label: String
        public var file: String
        /// Runs as root, so a password is needed
        public var system: Bool
    }
    public var id: String
    public var name: String
    public var maker: Words
    public var places: [String]
    public var jobs: [Job]

    private static func agent(_ label: String, _ file: String? = nil) -> Job { Job(label: label, file: "/Library/LaunchAgents/\(file ?? label).plist", system: false) }
    private static func daemon(_ label: String, _ file: String? = nil) -> Job { Job(label: label, file: "/Library/LaunchDaemons/\(file ?? label).plist", system: true) }

    public static let all: [BankProgram] = [
        .init(id: "touchen", name: "TouchEn nxWeb", maker: Words("라온시큐어", "RaonSecure"), places: ["/Applications/raonsecure/"], jobs: [daemon("com.raon.TouchEN_TEWeb_Agent")]),
        .init(id: "nprotect", name: "nProtect Online Security", maker: Words("잉카인터넷", "INCA Internet"), places: ["/Applications/nProtect/"], jobs: [daemon("com.nprotect.nosintgdmn"), daemon("com.nprotect.kext.nProtectFW")]),
        .init(id: "astx", name: "AhnLab Safe Transaction", maker: Words("안랩", "AhnLab"), places: ["/Applications/AhnLab/ASTx/", "/tmp/astxd", "/private/tmp/astxd"], jobs: [agent("com.astx.firewall.Agent", "com.ahnlab.astxagent"), daemon("com.astx.firewall.Daemon", "com.ahnlab.astxd")]),
        .init(id: "delfino", name: "Delfino", maker: Words("위즈베라", "Wizvera"), places: ["/Applications/Delfino/"], jobs: [agent("com.wizvera.delfino")]),
        .init(id: "veraport", name: "Veraport", maker: Words("위즈베라", "Wizvera"), places: ["/Applications/Veraport/"], jobs: [agent("com.wizvera.veraport")]),
        .init(id: "magicline", name: "MagicLine4NX", maker: Words("드림시큐리티", "Dream Security"), places: ["/Applications/MagicLine4NX/"], jobs: [agent("com.dreamsecurity.MagicLine4NX")]),
        .init(id: "anysign", name: "AnySign4PC", maker: Words("한컴위드", "Hancom WITH"), places: ["/Applications/SoftForum/"], jobs: [daemon("com.softforum.anysign")]),
        .init(id: "ipinside", name: "IPinside", maker: Words("인터리젠", "Interezen"), places: ["/Applications/IPinside.app/"], jobs: [daemon("com.interezen.nwsdaemon")]),
        .init(id: "crossex", name: "CrossEX", maker: Words("이니라인", "iniLINE"), places: ["/Library/Application Support/iniLINE/CrossEX/"], jobs: [agent("kr.co.iniline.crossex-service")]),
        .init(id: "unisign", name: "UniSign CRS", maker: Words("한국전자인증", "CrossCert"), places: ["/Applications/UniSignCRSV3/"], jobs: [agent("com.ccdaemon.agent"), agent("com.unicrslocalserver.agent")]),
    ]
    func owns(_ path: String) -> Bool { places.contains { $0.hasSuffix("/") ? path.hasPrefix($0) : path == $0 } }
}

public struct BankState: Identifiable, Equatable {
    public var id: String { program.id }
    public var program: BankProgram
    public var pids: [Int32]
    public var cpu: TimeInterval
    public var age: TimeInterval
    /// Starts by itself at the next boot or login
    public var atStart: Bool
    public var running: Bool { !pids.isEmpty }
    public init(program: BankProgram, pids: [Int32], cpu: TimeInterval, age: TimeInterval, atStart: Bool) { self.program = program; self.pids = pids; self.cpu = cpu; self.age = age; self.atStart = atStart }
}

public enum Banks {
    public static func read(_ processes: [Programs.Process] = Programs.processes(), installed: (String) -> Bool = { FileManager.default.fileExists(atPath: $0) }) -> [BankState] {
        let off = Jobs.parseDisabled(Shell.run("/bin/launchctl", ["print-disabled", Jobs.domain]).out).union(Jobs.parseDisabled(Shell.run("/bin/launchctl", ["print-disabled", "system"]).out))
        return state(processes, off: off, installed: installed)
    }
    public static func state(_ processes: [Programs.Process], off: Set<String>, installed: (String) -> Bool) -> [BankState] {
        BankProgram.all.compactMap { b in
            let own = processes.filter { b.owns($0.path) }
            guard !own.isEmpty || b.places.contains(where: installed) else { return nil }
            return BankState(program: b, pids: own.map(\.pid), cpu: own.reduce(0) { $0 + $1.cpu }, age: own.map(\.age).max() ?? 0, atStart: b.jobs.contains { installed($0.file) && !off.contains($0.label) })
        }.sorted { ($0.cpu, $1.program.name) > ($1.cpu, $0.program.name) }
    }

    /// Turns programs on or off. They stay that way after a restart; nothing is deleted.
    ///
    /// `minutes`: on for a while, for one visit to a bank. The jobs are marked off again as soon as they have started,
    /// so a restart in between leaves them off too, and one sleeping `sh` stops them when the time is up. It leaves alone
    /// what was turned on for good in the meantime, and a second visit starts the hour again.
    public static func script(_ programs: [BankProgram], on: Bool, uid: UInt32 = getuid(), minutes: Int? = nil) -> String {
        func q(_ s: String) -> String { LidAwake.quote(s) }
        func domain(_ j: BankProgram.Job) -> String { j.system ? "system" : "gui/\(uid)" }
        func each(_ list: [BankProgram], _ line: (BankProgram.Job) -> String) -> String { list.flatMap(\.jobs).map(line).joined(separator: "\n") }
        // Of this person, or of the system. Somebody else may be signed in as well and be at their bank.
        func stop(_ list: [BankProgram]) -> String {
            each(list) { "/bin/launchctl bootout \(domain($0))/\(q($0.label)) 2>/dev/null" } + """

            /bin/ps -axww -o pid=,uid=,comm= | while read -r P U C; do [ "$U" -eq \(uid) ] || [ "$U" -lt 500 ] || continue; case "$C" in \(list.flatMap(\.places).map { q($0) + ($0.hasSuffix("/") ? "*" : "") }.joined(separator: "|"))) /bin/kill "$P" 2>/dev/null ;; esac; done
            """
        }
        // The odd fraction marks the sleep as ours
        let forget = "/usr/bin/pkill -f '^/bin/sleep [0-9]*[.]0731$'"
        let disable = each(programs) { "/bin/launchctl disable \(domain($0))/\(q($0.label))" }
        if !on { return disable + "\n" + stop(programs) + "\ntrue" }
        let start = each(programs) { "/bin/launchctl enable \(domain($0))/\(q($0.label)); [ -f \(q($0.file)) ] && /bin/launchctl bootstrap \(domain($0)) \(q($0.file)) 2>/dev/null" }
        guard let minutes else { return start + "\ntrue" }
        let later = programs.compactMap { p in
            p.jobs.first.map { "if /bin/launchctl print-disabled \(domain($0)) | /usr/bin/grep -q \(q("\"\($0.label)\" => disabled")); then\n\(stop([p]))\nfi" }
        }.joined(separator: "\n")
        return forget + "\n" + start + "\n" + disable + "\n( trap '' HUP; /bin/sleep \(minutes * 60).0731 || exit 0\n" + later + "\n) </dev/null >/dev/null 2>&1 &\ntrue"
    }

    /// Needs the password once if any of them runs as root. Blocks: never on the main thread.
    public static func set(_ programs: [BankProgram], on: Bool, minutes: Int? = nil) -> LidAwake.Failure? {
        let text = script(programs, on: on, minutes: minutes)
        let root = programs.contains { $0.jobs.contains(where: \.system) }
        let prompt = on ? t("MacCrew가 은행 보안 프로그램을 켜려고 합니다.", "MacCrew wants to start the bank security programs.") : t("MacCrew가 은행 보안 프로그램을 끄려고 합니다.", "MacCrew wants to stop the bank security programs.")
        let r = root ? Shell.run("/usr/bin/osascript", ["-e", LidAwake.appleScript(text, prompt: prompt)], timeout: 300) : Shell.run("/bin/sh", ["-c", text], timeout: 30)
        return r.ok ? nil : r.err.contains("-128") ? .cancelled : .failed(r.err.trimmingCharacters(in: .whitespacesAndNewlines))
    }
}

/// Calls back when the lid, the power source or the sleep setting changes. macOS does the waiting, so it costs nothing in between.
public final class PowerEvents {
    private var port: IONotificationPortRef?
    private var notifier: io_object_t = 0
    private let changed: () -> Void
    public init(_ changed: @escaping () -> Void) {
        self.changed = changed
        guard let port = IONotificationPortCreate(kIOMainPortDefault) else { return }
        self.port = port
        IONotificationPortSetDispatchQueue(port, .main)
        let root = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPMrootDomain"))
        guard root != 0 else { return }
        let me = Unmanaged.passUnretained(self).toOpaque()
        IOServiceAddInterestNotification(port, root, kIOGeneralInterest, { me, _, _, _ in Unmanaged<PowerEvents>.fromOpaque(me!).takeUnretainedValue().changed() }, me, &notifier)
        IOObjectRelease(root)
    }
    deinit { if notifier != 0 { IOObjectRelease(notifier) }; if let port { IONotificationPortDestroy(port) } }
}
