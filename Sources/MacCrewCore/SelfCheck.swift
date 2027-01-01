import Foundation

/// Tries everything MacCrew leans on in macOS, for the day after an update. Changes nothing outside a folder of its own.
public struct Check: Identifiable, Equatable {
    public enum Result { case good, look, bad }
    public var id: String { name.en }
    public var name: Words
    public var result: Result
    public var note: Words
}

public enum SelfCheck {
    public static var system: String {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        return "\(v.majorVersion).\(v.minorVersion)" + (v.patchVersion > 0 ? ".\(v.patchVersion)" : "")
    }

    public static func run() -> [Check] {
        var all: [Check] = []
        func add(_ name: Words, _ ok: Bool, _ good: Words, _ bad: Words, or: Check.Result = .bad) { all.append(Check(name: name, result: ok ? .good : or, note: ok ? good : bad)) }
        let fm = FileManager.default

        // Sizes: a folder of our own, measured by us and by du
        let own = CrewPaths.home + "/Library/Caches/com.mansoo.hub.check"
        try? fm.removeItem(atPath: own)
        try? fm.createDirectory(atPath: own + "/a/b", withIntermediateDirectories: true)
        for i in 1...5 { fm.createFile(atPath: own + "/a/b/\(i)", contents: Data(repeating: 1, count: i * 100_000)) }
        let mine = TreeWalker(roots: [own]).run().sizes[own]?.bytes ?? -1
        let du = Int64(Shell.run("/usr/bin/du", ["-sk", own]).out.split(separator: "\t").first ?? "") ?? -2
        add(Words("크기 재기", "Measuring"), mine == du * 1024 && mine > 0, Words("du와 같은 값", "Agrees with du"), Words("du와 값이 다릅니다 (\(mine) / \(du * 1024))", "Differs from du (\(mine) / \(du * 1024))"))

        // Deleting: the same folder, through the same rules as everything else
        let item = DiskItem(id: "check", tier: .safe, title: Words("check"), why: Words(""), bytes: mine, places: [own], action: .remove([own]))
        _ = Cleaner(running: { [] }, busyPaths: { [] }, log: nil).clean([item])
        add(Words("지우기", "Deleting"), !fm.fileExists(atPath: own), Words("시험 폴더를 지웠습니다", "Removed the test folder"), Words("시험 폴더를 지우지 못했습니다", "Could not remove the test folder"))

        add(Words("전체 디스크 접근", "Full Disk Access"), DiskAccess.full(), Words("켜져 있습니다", "On"), Words("꺼져 있어 일부 폴더를 못 잽니다", "Off, so some folders are not measured"), or: .look)

        let power = Shell.run("/usr/bin/pmset", ["-g"], timeout: 5), state = PowerState.read()
        add(Words("덮개 상태 읽기", "Reading the lid setting"), power.ok && power.out.contains("sleep") && PowerState.pmsetSaysDisabled(power.out) == state.sleepDisabled,
            Words("두 방법의 답이 같습니다", "Both ways agree"), Words("시스템 값을 읽지 못합니다", "The system value cannot be read"))

        let screen = ScreenAwake(); screen.set(true)
        let held = Shell.run("/usr/bin/pmset", ["-g", "assertions"], timeout: 5).out.contains("pid \(getpid())"); screen.set(false)
        add(Words("화면 켜 두기", "Keeping the screen on"), held, Words("시스템이 요청을 받았습니다", "The system took the request"), Words("시스템이 요청을 받지 않습니다", "The system did not take the request"))

        let list = Shell.run("/bin/launchctl", ["list"], timeout: 10), off = Shell.run("/bin/launchctl", ["print-disabled", Jobs.domain], timeout: 10)
        add(Words("자동 작업 읽기", "Reading login jobs"), Jobs.parseList(list.out).count > 5 && off.ok && off.out.contains("=>"), Words("launchctl이 답합니다", "launchctl answers"), Words("launchctl의 답을 읽지 못합니다", "The answer of launchctl cannot be read"))
        let marked = Jobs.read().filter(\.quarantined)
        add(Words("자동 작업 파일", "Login job files"), marked.isEmpty, Words("macOS 27이 막는 격리 표시가 없습니다", "None carries the quarantine mark macOS 27 refuses"),
            Words("격리 표시가 있어 macOS 27에서 켜지지 않습니다: ", "Will not load on macOS 27, quarantine mark: ") + marked.map(\.label).joined(separator: ", "), or: .look)

        if let me = Tools.through {
            add(Words("도구에 권한 넘기지 않기", "Keeping permissions from tools"), Tools.run([me, "--responsible"]).ok && !Shell.run(me, ["--responsible"]).ok, Words("도구는 MacCrew의 권한 없이 실행됩니다", "Tools run without MacCrew's permissions"), Words("도구를 따로 실행할 수 없어 도구가 켜지지 않습니다", "Tools cannot be started apart, so they stay off"))
        }
        if Bundle.main.bundlePath.hasSuffix(".app") {
            let sign = Shell.run("/usr/bin/codesign", ["--verify", "--strict", Bundle.main.bundlePath], timeout: 10)
            add(Words("앱 서명", "Signature"), sign.ok, Words("온전합니다", "Intact"), Words("서명이 깨졌습니다. 다시 설치하세요", "Broken. Install MacCrew again"))
        }
        return all
    }
}
