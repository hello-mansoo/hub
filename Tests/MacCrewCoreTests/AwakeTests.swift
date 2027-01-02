import CrewKit
import Foundation
import Testing
@testable import MacCrewCore

/// Runs the real loop, not as root, against a stand-in for `pmset` that writes down what it was told.
@Suite struct AwakeLoopTests {
    final class Stand {
        let dir: String, program: Process
        var flag: String { dir + "/on-1" }
        init(battery: String = "Now drawing from 'AC Power'\n -InternalBattery-0 (id=1)\t80%; charged") throws {
            dir = FileManager.default.temporaryDirectory.appendingPathComponent("crew awake \(UUID().uuidString)").path
            try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
            try battery.write(toFile: dir + "/batt", atomically: true, encoding: .utf8)
            try """
            #!/bin/sh
            cd '\(dir)'
            case "$1 $2" in
              "-a disablesleep") date +%s > when; echo "$3" > now; echo "$3" >> told ;;
              "-g batt") cat batt ;;
              "-g ") echo " SleepDisabled		$(cat now)" ;;
            esac
            """.write(toFile: dir + "/pmset", atomically: true, encoding: .utf8)
            try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: dir + "/pmset")
            program = Process(); program.executableURL = URL(fileURLWithPath: "/bin/sleep"); program.arguments = ["30"]
            try program.run()
        }
        deinit { program.terminate(); try? FileManager.default.removeItem(atPath: dir) }
        func start(_ flagText: String) throws {
            try flagText.write(toFile: flag, atomically: true, encoding: .utf8)
            let r = Shell.run("/bin/sh", ["-c", LidAwake.script(flag: flag, pid: program.processIdentifier, program: "sleep", pmset: dir + "/pmset", every: 0.1, full: 2)], timeout: 5)
            #expect(r.ok, "\(r.err)")
        }
        var told: [String] { ((try? String(contentsOfFile: dir + "/told", encoding: .utf8)) ?? "").split(separator: "\n").map(String.init) }
        func settles(_ want: [String], within s: Double = 8) async -> Bool {
            let end = Date().addingTimeInterval(s)
            while Date() < end { if told == want { return true }; try? await Task.sleep(for: .milliseconds(50)) }
            return told == want
        }
    }

    @Test func staysOnUntilTheFlagIsTakenAway() async throws {
        let s = try Stand(); try s.start("0 20\n")
        try await Task.sleep(for: .milliseconds(900))
        #expect(s.told == ["1"])
        try FileManager.default.removeItem(atPath: s.flag)
        #expect(await s.settles(["1", "0"]))
    }
    @Test func stopsWhenHubIsGone() async throws {
        let s = try Stand(); try s.start("0 20\n")
        s.program.terminate()
        #expect(await s.settles(["1", "0"]))
    }
    @Test func stopsWhenTheTimeIsUp() async throws {
        let end = Int(Date().timeIntervalSince1970) + 4, s = try Stand(); try s.start("\(end) 20\n")
        #expect(await s.settles(["1", "0"], within: 20))
        // Not before the time, however slow this machine is
        let off = Int(try String(contentsOfFile: s.dir + "/when", encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)) ?? 0
        #expect(off >= end)
    }
    @Test func stopsOnALowBatteryButNotOnThePlug() async throws {
        let low = "Now drawing from 'Battery Power'\n -InternalBattery-0 (id=1)\t18%; discharging; 1:02 remaining"
        let s = try Stand(battery: low); try s.start("0 20\n")
        #expect(await s.settles(["1", "0"]))
        let plugged = try Stand(battery: low.replacingOccurrences(of: "Battery Power", with: "AC Power")); try plugged.start("0 20\n")
        try await Task.sleep(for: .milliseconds(900))
        #expect(plugged.told == ["1"])
    }
    @Test func putsItBackWhenTheSystemUndoesIt() async throws {
        let s = try Stand(); try s.start("0 20\n")
        try "0".write(toFile: s.dir + "/now", atomically: true, encoding: .utf8)
        #expect(await s.settles(["1", "1"]))
    }
    @Test func aStrangeFlagFileTurnsItOff() async throws {
        let s = try Stand(); try s.start("$(touch '/tmp/crew-owned') 20\n")
        #expect(await s.settles(["1", "0"]))
        #expect(!FileManager.default.fileExists(atPath: "/tmp/crew-owned"))
    }
}

@Suite struct AwakeTextTests {
    @Test func flagGoesThereAndBack() {
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        #expect(LidAwake.flagText(.init(hours: 2, batteryFloor: 30), now: now) == "1800007200 30\n")
        #expect(LidAwake.readFlag("0 20\n")! == (nil, 20))
        #expect(LidAwake.readFlag("x") == nil)
    }
    @Test func readsPmset() {
        #expect(PowerState.pmsetSaysDisabled("System-wide power settings:\n SleepDisabled\t\t1\nCurrently in use:"))
        #expect(!PowerState.pmsetSaysDisabled(" SleepDisabled\t\t0\n"))
        #expect(!PowerState.pmsetSaysDisabled(""))
    }
    @Test func theScriptSurvivesAppleScript() {
        // osacompile reads it the way osascript will, without running it
        let source = LidAwake.appleScript(LidAwake.script(flag: "/Users/a b/it's/on-1", pid: 1), prompt: "덮개 \"테스트\"")
        let out = FileManager.default.temporaryDirectory.appendingPathComponent("\(UUID().uuidString).scpt")
        defer { try? FileManager.default.removeItem(at: out) }
        let r = Shell.run("/usr/bin/osacompile", ["-o", out.path, "-e", source])
        #expect(r.ok, "\(r.err)")
    }
}

@Suite struct BatteryTests {
    let ps = """
      542     0 554:13.64 19-02:37:28 /Applications/raonsecure/TouchEnnxWeb/TouchEN_TEWeb_Agent
    63899     0  73:37.64 06-12:00:21 /Applications/nProtect/nProtect Online Security V1/NOS/nosmain.app/Contents/MacOS/nosmain
     4171   501  29:05.94 19-02:37:10 /Applications/Delfino/delfino.app/Contents/MacOS/delfino
     9001   501   1:00.00    10:00 /Applications/Chat.app/Contents/MacOS/Chat
     9002   501   2:00.00    05:00 /Applications/Chat.app/Contents/Frameworks/Helper.app/Contents/MacOS/Helper
    """
    @Test func readsTimesAndAddsUpByApp() {
        #expect(abs(Programs.seconds("554:13.64") - 33_253.64) < 0.001)
        #expect(Programs.seconds("19-02:37:28") == 1_651_048)
        let chat = Programs.byApp(Programs.parse(ps), me: 501).first { $0.name == "Chat" }
        #expect(chat?.cpu == 180 && chat?.pids.count == 2)
        #expect(chat?.perDay == 180 && chat?.mine == true)
        #expect(Programs.byApp(Programs.parse("1234 0 1:00.00 10:00 /System/com.apple.driver/com.apple.driver")).first?.name == "com.apple.driver")
    }
    @Test func knowsTheBankProgramsAndWhatStartsThem() {
        let all = Banks.state(Programs.parse(ps), off: ["com.wizvera.delfino"], installed: { $0.contains("raon") || $0.contains("elfino") || $0.contains("nprotect") || $0.contains("Veraport") })
        #expect(all.map(\.id) == ["touchen", "nprotect", "delfino", "veraport"])
        #expect(all[0].atStart && all[1].running && !all[2].atStart && !all[3].running)
        #expect(!BankProgram.all.contains { $0.owns("/Applications/Chat.app/Contents/MacOS/Chat") })
    }
    @Test func whatIsUsedNowIsTheDifferenceOfTwoLooks() {
        let first = Programs.parse(ps), second = Programs.parse(ps.replacingOccurrences(of: "1:00.00", with: "1:01.00"))
        let chat = Programs.byApp(second, before: first, passed: 2, me: 501).first { $0.name == "Chat" }
        #expect(chat?.now == 0.5)
    }
    @Test func closesAppsButNotMacOS() {
        func use(_ path: String, mine: Bool = true) -> ProgramUse { ProgramUse(name: "x", path: path, pids: [1], cpu: 1, age: 1, mine: mine) }
        #expect(Known.closable(use("/Applications/Chat.app")))
        #expect(!Known.closable(use("/Applications/Chat.app", mine: false)))
        #expect(!Known.closable(use("/System/Library/CoreServices/Finder.app")))
        #expect(!Known.closable(use("/usr/libexec/trustd")))
    }
    /// The scripts go to root, so the shell reads each one here first, and AppleScript too
    @Test func theSwitchesAreProperScripts() {
        for (on, minutes) in [(false, nil), (true, nil), (true, 60)] as [(Bool, Int?)] {
            let s = Banks.script(BankProgram.all, on: on, uid: 501, minutes: minutes)
            #expect(Shell.run("/bin/sh", ["-n", "-c", s]).ok)
            let out = FileManager.default.temporaryDirectory.appendingPathComponent("\(UUID().uuidString).scpt"); defer { try? FileManager.default.removeItem(at: out) }
            #expect(Shell.run("/usr/bin/osacompile", ["-o", out.path, "-e", LidAwake.appleScript(s, prompt: "x")]).ok)
        }
        let off = Banks.script([BankProgram.all[0]], on: false, uid: 501)
        #expect(off.contains("launchctl disable system/'com.raon.TouchEN_TEWeb_Agent'") && !off.contains("enable"))
        let visit = Banks.script([BankProgram.all[0]], on: true, uid: 501, minutes: 60)
        #expect(visit.range(of: "launchctl disable")!.lowerBound > visit.range(of: "launchctl bootstrap")!.lowerBound && visit.contains("sleep 3600.0731"))
    }
    /// The same loop with a folder of ours: it ends the program there and leaves the one beside it
    @Test func stopsOnlyWhatLivesInItsPlace() throws {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("crew bank \(UUID().uuidString)").path
        defer { try? FileManager.default.removeItem(atPath: dir) }
        // macOS kills a copy of its own /bin/sleep, so the stand-in is compiled here
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        try "#include <unistd.h>\nint main(void) { sleep(30); return 0; }".write(toFile: dir + "/agent.c", atomically: true, encoding: .utf8)
        #expect(Shell.run("/usr/bin/cc", ["-o", dir + "/agent", dir + "/agent.c"]).ok)
        var running: [Process] = []
        for place in ["bank", "other"] {
            try FileManager.default.createDirectory(atPath: dir + "/" + place, withIntermediateDirectories: true)
            try FileManager.default.copyItem(atPath: dir + "/agent", toPath: dir + "/" + place + "/agent")
            let p = Process(); p.executableURL = URL(fileURLWithPath: dir + "/" + place + "/agent"); p.arguments = []; try p.run(); running.append(p)
        }
        defer { running.forEach { $0.terminate() } }
        let program = BankProgram(id: "x", name: "x", maker: Words("x"), places: [dir + "/bank/"], jobs: [])
        // Seen by somebody else who is signed in, it is not theirs to end
        #expect(Shell.run("/bin/sh", ["-c", Banks.script([program], on: false, uid: getuid() + 1)]).ok)
        usleep(400_000)
        #expect(running[0].isRunning && running[1].isRunning)
        #expect(Shell.run("/bin/sh", ["-c", Banks.script([program], on: false)]).ok)
        usleep(400_000)
        #expect(!running[0].isRunning && running[1].isRunning)
    }
}

@Suite struct ShellTests {
    @Test func manyAtOnceAllAnswer() async {
        let all = await withTaskGroup(of: String.self) { g in
            for i in 0..<40 { g.addTask { Shell.run("/bin/echo", ["\(i)"]).out } }
            return await g.reduce(into: Set<String>()) { $0.insert($1) }
        }
        #expect(all.count == 40)
    }
    @Test func stopsALateProgramAndReadsALongAnswer() {
        let start = Date()
        #expect(Shell.run("/bin/sleep", ["20"], timeout: 0.3).status == 124)
        #expect(Date().timeIntervalSince(start) < 5)
        #expect(Shell.run("/usr/bin/seq", ["1", "60000"]).out.hasSuffix("60000\n"))
        #expect(Shell.run("/nowhere").status == 127)
    }
}

@Suite struct JobAndToolTests {
    @Test func saysWhenAJobRuns() {
        Words.english = false
        #expect(Jobs.schedule(["StartCalendarInterval": ["Hour": 9, "Minute": 33]]) == "매일 09:33")
        #expect(Jobs.schedule(["StartCalendarInterval": ["Month": 1, "Day": 5, "Hour": 23, "Minute": 50]]) == "매년 1월 5일 23:50")
        #expect(Jobs.schedule(["StartCalendarInterval": [["Day": 1, "Hour": 7, "Minute": 30], ["Day": 15, "Hour": 7, "Minute": 30]]]) == "매달 1일 07:30, 매달 15일 07:30")
        #expect(Jobs.schedule(["StartInterval": 300, "RunAtLoad": true]) == "5분마다 · 로그인할 때")
        #expect(Jobs.schedule([:]) == "부를 때만")
    }
    @Test func readsLaunchctl() {
        let l = Jobs.parseList("PID\tStatus\tLabel\n-\t-15\tcom.example.agent\n661\t0\tapp.example\n")
        #expect(l["com.example.agent"]?.exit == -15 && l["com.example.agent"]?.pid == nil && l["app.example"]?.pid == 661)
        #expect(Jobs.parseDisabled("\tdisabled services = {\n\t\t\"a.b\" => disabled\n\t\t\"c.d\" => enabled\n\t\t\"e.f\" => true\n\t}") == ["a.b", "e.f"])
    }
    @Test func refusesAHalfWrittenTool() {
        func tool(_ json: String) -> Tool? { try? JSONDecoder().decode(Tool.self, from: Data(json.utf8)) }
        #expect(tool(#"{"id":"a","name":"A","summary":"s","open":"https://x.y"}"#)?.problem == nil)
        #expect(tool(#"{"id":"a","name":"A","summary":"s","start":["/bin/a"],"stop":["/bin/b"],"status":["~/c"]}"#)?.problem == nil)
        #expect(tool(#"{"id":"a","name":"A","summary":"s","start":["/bin/a"]}"#)?.problem != nil)
        #expect(tool(#"{"id":"a","name":"A","summary":"s","start":["a"],"stop":["/bin/b"],"status":["/c"]}"#)?.problem != nil)
    }
    @Test func writesSizesLikeFinder() {
        #expect(sizeText(31_590_000_000) == "31.6GB"); #expect(sizeText(999_990_000) == "1.0GB"); #expect(sizeText(830_000_000) == "830MB"); #expect(sizeText(0) == "0MB"); #expect(sizeText(494_384_795_648) == "494GB")
        #expect(Docker.parse("1.24GB (30%)") == 1_240_000_000 && Docker.parse("0B") == 0)
    }
}
