import CrewKit
import Foundation
import Testing
@testable import MacCrewCore

@Suite struct ProblemTests {
    init() { _ = asMacCrew }
    private func hide(_ s: String) -> String { Problems.hide(s, home: "/Users/jordan", user: "jordan") }

    @Test func privateNamesDoNotLeaveTheMac() {
        #expect(hide("“family-photos.zip” couldn’t be removed") == "“…” couldn’t be removed")
        #expect(hide("open /Users/jordan/Documents/divorce papers/letter.pdf: Permission denied") == "open ~/…: Permission denied")
        #expect(hide("/Users/jordan/Library/Caches/com.example.app/secret/x.db is busy") == "~/Library/Caches/com.example.app/…")
        #expect(hide("/Volumes/Jordans Disk/tax 2026.xlsx") == "/Volumes/…")
        #expect(hide("killed by Jordan") == "killed by …")
        #expect(hide("can't read 'my diary.txt' now") == "can't read '…' now")
        #expect(hide("The download could not be read (404)") == "The download could not be read (404)")
        // What macOS writes when something fails for real
        do { try FileManager.default.removeItem(atPath: CrewPaths.home + "/not here/secret-name.txt"); Issue.record("it should fail") }
        catch { let s = Problems.hide("\(error.localizedDescription) \(error)"); #expect(!s.contains("secret-name") && !s.contains(NSUserName()) && !s.contains("not here"), "\(s)") }
    }

    @Test func aFileOfLinesStaysSmall() throws {
        let h = FakeHome(), file = URL(fileURLWithPath: h.home + "/errors.log")
        for i in 1...450 { Problems.note("test", "number \(i)\nsecond line", file: file) }
        let all = Problems.recent(file: file)
        #expect(all.count == 200 && all[0].hasSuffix("test: number 450 | second line") && all[199].contains("number 251"))
        Problems.note("test", String(repeating: "x", count: 100_000), file: file)
        #expect(Problems.recent(file: file)[0].count == 1500)
    }

    @Test func theMailHoldsTheErrorAndFitsIntoALink() throws {
        let lines = (1...400).map { "2027-01-01T10:00:00 1.0.0 disk: number \($0)" }
        let m = Problems.mail(Words("디스크 정리", "Clean up"), "“my file.zip” is in use & cannot go", lines: lines)
        // Other tests change the language meanwhile
        #expect(["Clean up", "디스크 정리"].contains { m.subject == "[MacCrew \(Shared.version)] \($0): “…” is in use & cannot go" })
        #expect(m.url.absoluteString.count <= 6000 && m.url.absoluteString.hasPrefix("mailto:\(Shared.contact)?subject="))
        #expect(m.body.contains(Problems.about.prefix(30)) && m.body.contains("number 1\n") && !m.body.contains("number 400"))
        let parts = URLComponents(url: m.url, resolvingAgainstBaseURL: false)!.queryItems!
        #expect(parts.map(\.name) == ["subject", "body"] && parts[0].value == m.subject && parts[1].value == m.body.replacingOccurrences(of: "\n", with: "\r\n"))
        #expect(!Problems.about.contains(NSUserName()) && !Problems.about.contains(Host.current().localizedName ?? "no name"))
    }

    @Test func theLastCrashIsFoundOnce() throws {
        let h = FakeHome(), path = h.home + "/MacCrew-2027-01-01-100000.ips"
        let body: [String: Any] = ["exception": ["type": "EXC_BREAKPOINT", "signal": "SIGTRAP"], "termination": ["indicator": "Trace/BPT trap: 5"], "faultingThread": 1, "usedImages": [["name": "MacCrew"], ["name": "libswiftCore.dylib"]],
                                   "threads": [["frames": []], ["frames": [["imageIndex": 1, "symbol": "_assertionFailure", "imageOffset": 5], ["imageIndex": 0, "imageOffset": 77]]]]]
        try ("{\"bug_type\":\"309\"}\n" + String(decoding: JSONSerialization.data(withJSONObject: body), as: UTF8.self)).write(toFile: path, atomically: true, encoding: .utf8)
        h.file("Other-2027.ips")
        #expect(Problems.crash(after: Date(timeIntervalSinceNow: -60), folder: h.home) == "EXC_BREAKPOINT SIGTRAP Trace/BPT trap: 5\nlibswiftCore.dylib _assertionFailure\nMacCrew +77")
        #expect(Problems.crash(after: Date(timeIntervalSinceNow: 60), folder: h.home) == nil)
        try "{}\nnot json".write(toFile: path, atomically: true, encoding: .utf8)
        #expect(Problems.crash(after: .distantPast, folder: h.home) == nil)
    }
}

@Suite struct WildFolderTests {
    /// Quitting, or a window that closes, may stop the measuring at any moment: it must end then, and not hang
    @Test func measuringEndsWheneverItIsStopped() async {
        let h = FakeHome(); for i in 0..<400 { h.file("a\(i % 9)/b\(i % 7)/c\(i % 5)/d\(i % 3)/e/f/g/\(i).txt") }
        for round in 0..<300 {
            let w = TreeWalker(roots: [h.home], threads: 6)
            let ended = DispatchSemaphore(value: 0)
            Thread.detachNewThread { _ = w.run(); ended.signal() }
            if round % 10 > 0 { usleep(UInt32(round * 20)) }
            w.cancel()
            #expect(ended.wait(timeout: .now() + 10) == .success, "stopped after \(round * 20) µs")
        }
    }

    /// A copy that ran wild: folders in folders, deeper than a path can name. macOS itself may not remove such a one; then it is said, quickly, and nothing hangs.
    @Test func foldersInFoldersWithoutEndAreNoTrouble() {
        let h = FakeHome(); h.file("node_modules/a/x.js", kb: 100)
        let back = open(".", O_RDONLY), name = String(repeating: "d", count: 8); defer { fchdir(back); close(back) }
        var at = open(h.home + "/node_modules", O_RDONLY)
        for _ in 0..<600 { mkdirat(at, name, 0o755); let next = openat(at, name, O_RDONLY); close(at); at = next }
        #expect(at >= 0); close(at)
        let w = h.walk()
        #expect((w.generated[h.home + "/node_modules"]?.bytes ?? 0) >= 100 * 1024)
        let item = DiskItem(id: "x", tier: .safe, title: Words("x"), why: Words("x"), bytes: 1, places: [], action: .remove([h.home + "/node_modules"]))
        let r = Cleaner(rules: DeleteRules(home: h.home, scratch: h.scratch), running: { [] }, busyPaths: { [] }, trash: { _ in }, log: nil).clean([item])
        #expect(r.results[0].ok == !h.exists("node_modules"), "\(r.results[0].message.en)")
        #expect(Shell.run("/bin/rm", ["-rf", h.home + "/node_modules"]).ok)
    }
}
