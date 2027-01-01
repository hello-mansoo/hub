import AppKit
import MacCrewCore

/// `MacCrew --cost`: does everything MacCrew does, over and over, and writes down what each costs the Mac and whether anything piles up.
/// Nothing is made up here: the real programs, the real disk. It deletes only files it has made itself.
@MainActor final class Cost {
    private struct State { var cpu = 0.0, memory: Int64 = 0, disk: Int64 = 0, kept: Int64 = 0, files = 0, threads = 0, windows = 0 }

    /// Seconds of processor, those of the small programs it starts (ps, pmset) included
    nonisolated private static func cpu() -> Double {
        [RUSAGE_SELF, RUSAGE_CHILDREN].reduce(0) { sum, who in
            var r = rusage(); getrusage(who, &r)
            return sum + Double(r.ru_utime.tv_sec + r.ru_stime.tv_sec) + Double(r.ru_utime.tv_usec + r.ru_stime.tv_usec) / 1e6
        }
    }
    private static func now() -> State {
        var u = rusage_info_current()
        _ = withUnsafeMutablePointer(to: &u) { $0.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(getpid(), RUSAGE_INFO_CURRENT, $0) } }
        var task = proc_taskinfo(); _ = proc_pidinfo(getpid(), PROC_PIDTASKINFO, 0, &task, Int32(MemoryLayout<proc_taskinfo>.size))
        var list = [proc_fdinfo](repeating: proc_fdinfo(), count: 4096); let files = proc_pidinfo(getpid(), PROC_PIDLISTFDS, 0, &list, Int32(list.count * MemoryLayout<proc_fdinfo>.size))
        let own = FileManager.default.enumerator(at: CrewPaths.support, includingPropertiesForKeys: [.fileSizeKey])?.compactMap { ($0 as? URL).flatMap { try? $0.resourceValues(forKeys: [.fileSizeKey]).fileSize } }.reduce(0, +) ?? 0
        return State(cpu: cpu(), memory: Int64(u.ri_phys_footprint), disk: Int64(u.ri_diskio_bytesread + u.ri_diskio_byteswritten), kept: Int64(own), files: Int(files) / MemoryLayout<proc_fdinfo>.size, threads: Int(task.pti_threadnum), windows: NSApp.windows.count)
    }

    /// How long the screen stood still, and how long another program waits for one small piece of the disk
    private final class Watch: @unchecked Sendable {
        var pause = 0.0, disk = 0.0, run = true, quiet = false, last = Date(), doing = "", during = ""
        init(_ folder: String) {
            let t = Timer(timeInterval: 0.03, repeats: true) { [self] t in if quiet { return }; let n = Date(); let p = n.timeIntervalSince(last) - 0.03; if p > pause { pause = p; during = doing }; last = n; if !run { t.invalidate() } }
            RunLoop.main.add(t, forMode: .common)
            let path = folder + "/needle"
            Thread.detachNewThread { [self] in
                let size = 16384, pieces = 8192; var b: UnsafeMutableRawPointer?; posix_memalign(&b, size, size); arc4random_buf(b, size)
                let f = open(path, O_RDWR | O_CREAT | O_TRUNC, 0o600); _ = fcntl(f, F_NOCACHE, 1); _ = fcntl(f, F_RDAHEAD, 0)
                for i in 0..<pieces { pwrite(f, b, size, off_t(i * size)) }
                _ = fcntl(f, F_FULLFSYNC)
                while run { if quiet { usleep(200_000); continue }; let s = Date(); pread(f, b, size, off_t(Int.random(in: 0..<pieces) * size)); disk = max(disk, Date().timeIntervalSince(s)); usleep(30_000) }
                close(f); unlink(path)
            }
        }
        func again() { during = ""; pause = 0; disk = 0; last = Date() }
    }

    static func run(_ app: AppDelegate) async {
        setvbuf(stdout, nil, _IOLBF, 0)
        let m = app.model, place = NSTemporaryDirectory() + "maccrew-cost", fm = FileManager.default
        try? fm.removeItem(atPath: place); try? fm.createDirectory(atPath: place, withIntermediateDirectories: true)
        // The very first time, programs load what they need from the disk
        var bad = false, most = 0.5
        func say(_ name: String, _ ok: Bool) { print(ok ? "✔" : "✘", name); fflush(stdout); if !ok { bad = true } }
        func rest(_ s: Double) async { try? await Task.sleep(for: .seconds(s)) }
        let watch = Watch(place); await rest(4)
        func number(_ x: Double, _ n: Int = 7, _ d: Int = 1) -> String { let s = String(format: "%.\(d)f", x); return String(repeating: " ", count: max(0, n - s.count)) + s }
        func test(_ name: String, _ times: Int, share: Double = .infinity, _ act: (Int) async -> Void) async {
            await rest(0.05); watch.again(); let a = now(), start = Date()
            // Without a breath now and then, a thousand small things would look like one long pause
            for i in 0..<times { await act(i); if i % 5 == 4 { await rest(0.001) } }
            await rest(0.03); let took = Date().timeIntervalSince(start) * 1000, b = now(), cpu = (b.cpu - a.cpu) * 1000, n = Double(times)
            say("\(name.padding(toLength: 46, withPad: " ", startingAt: 0)) ×\("\(times)".padding(toLength: 5, withPad: " ", startingAt: 0)) each \(number(took / n)) ms, processor \(number(cpu / n)) ms | longest pause of the screen \(number(watch.pause * 1000, 4, 0)) ms, of the disk for others \(number(watch.disk * 1000, 4, 0)) ms | disk \((b.disk - a.disk) >> 20) MB", watch.pause < most && cpu / took < share)
        }
        print("macOS \(SelfCheck.system), \(ProcessInfo.processInfo.activeProcessorCount) processors, \(ProcessInfo.processInfo.physicalMemory >> 30) GB of memory")
        func all(_ real: Bool) async {
            func n(_ x: Int) -> Int { real ? x : max(1, x / 50) }
            most = real ? 0.5 : 5
            // The watching costs something itself: none of it while nothing should happen
            if real { await rest(3); watch.quiet = true; await test("closed and left alone for 15 s", 1, share: 0.004) { _ in await rest(15) }; watch.quiet = false }
            await test("the ten-minute clock: a month of it", n(4320)) { _ in await m.clock() }
            await test("charger and battery messages", n(1000)) { _ in m.tick() }
            await test("the picture in the menu bar", n(1000)) { _ in m.changed() }
            await test("the panel: open, close", n(50)) { _ in app.clicked(); await rest(0.1); app.popover.performClose(nil); await rest(0.5) }
            await test("the window: open, close", n(30)) { _ in app.showWindow(); await rest(0.1); app.window?.close(); await rest(0.05) }
            app.showWindow(); await rest(2.5)
            await test("the window: from page to page", n(300)) { i in let p = Model.Page.allCases[i % Model.Page.allCases.count]; watch.doing = p.rawValue; m.page = p; await rest(0.02) }
            print("    longest on the page \(watch.during)"); watch.doing = ""
            await test("what starts by itself", n(50)) { _ in await Task.detached { _ = Jobs.withState(Jobs.read()); _ = AppWatch.barApps() }.value }
            await test("which programs use the battery (looks twice)", n(50)) { _ in await Task.detached { let u = Programs.use(over: 0.1); _ = Banks.read(u.all) }.value }
            m.usesAt = .distantPast; m.go(.battery); do { let s = Date(); while m.usesAt == .distantPast || m.lookingAtUse, Date().timeIntervalSince(s) < 20 { await rest(0.05) } }
            say("the battery page shows the last 2 seconds, not what was counted before", Date().timeIntervalSince(m.usesAt ?? .distantPast) < 5)
            await test("is there a new version", n(50)) { _ in _ = try? await Updates.latest() }
            await test("writing an error down", n(1000)) { i in Problems.note("cost", "line \(i)") }
            await test("making a report", n(50)) { _ in _ = Problems.mail(Words("x", "x"), "y") }
            await test("deleting 10,000 files in 500 folders", 1) { _ in
                let top = place + "/node_modules"
                await Task.detached { for d in 0..<500 { let p = "\(top)/p\(d % 25)/lib\(d)"; try? fm.createDirectory(atPath: p, withIntermediateDirectories: true); for f in 0..<20 { fm.createFile(atPath: "\(p)/\(f).js", contents: Data("module.exports = 1".utf8)) } } }.value
                watch.again(); await Task.detached(priority: .utility) { try? fm.removeItem(atPath: top) }.value
            }
            let w = Scanner.walker(full: DiskAccess.full())
            await test(real ? "measuring the whole disk, up to 45 s" : "measuring the disk for 5 s", 1) { _ in
                let t = Task.detached(priority: .utility) { _ = Scanner.report(w, AppWatch.surroundings(), kept: []) }, stop = Task { try await Task.sleep(for: .seconds(real ? 45 : 5)); w.cancel() }
                await t.value; stop.cancel()
            }
            print("    \(sizeText(w.bytesSoFar)) measured")
            app.window?.close()
            // The measuring that MacCrew began by itself when its window opened
            m.stopMeasuring(); let asked = Date(); while m.progress != nil, Date().timeIntervalSince(asked) < 60 { await rest(0.2) }
            if m.progress != nil { say("the measuring ends when it is stopped", false) }
            // As a person does it: an idle project, the button, and what MacCrew does afterwards
            let project = CrewPaths.home + "/maccrew-cost-project", modules = project + "/node_modules"
            await Task.detached {
                for d in 0..<50 { let p = "\(modules)/lib\(d)"; try? fm.createDirectory(atPath: p, withIntermediateDirectories: true); for f in 0..<20 { fm.createFile(atPath: "\(p)/\(f).js", contents: Data(repeating: 7, count: 4096)) } }
                for f in ["package.json", "package-lock.json"] { fm.createFile(atPath: "\(project)/\(f)", contents: Data("{}".utf8), attributes: [.modificationDate: Date(timeIntervalSinceNow: -90 * 86400)]) }
            }.value
            let item = DiskItem(id: "cost", tier: .safe, title: Words("cost"), why: Words(""), bytes: 4_096_000, places: [modules], action: .remove([modules]))
            if m.report == nil { m.report = DiskReport(at: Date(), seconds: 0, total: Volume.now().total, free: Volume.now().free, items: [], parts: [], denied: 0) }
            m.report!.items.append(item)
            for again in 0..<3 {
                m.outcome = nil
                await test("pressing Delete, and the 3 s after it", 1) { _ in m.clean([item]); let s = Date(); while m.outcome == nil, Date().timeIntervalSince(s) < 60 { await rest(0.02) }; await rest(3) }
                guard let r = m.outcome?.results.first, !r.ok else { break }
                // Something in use is left alone, and a person presses again a little later. Anything else is a fault.
                let held = await Task.detached { Shell.run("/usr/sbin/lsof", ["-nP", "-w", "-u", "\(getuid())", "-a", "-d", "cwd,txt", "-Fcn"], timeout: 30).out }.value
                var who = "", holders = Set<String>()
                for l in held.split(separator: "\n") { if l.hasPrefix("c") { who = String(l.dropFirst()) } else if l.hasPrefix("n" + project) { holders.insert(who) } }
                print("    not deleted: \(r.message.en). Held by: \(holders.sorted().joined(separator: ", "))")
                if again == 2 || !r.message.en.hasPrefix("In use") { break }
                await rest(5)
            }
            if fm.fileExists(atPath: modules) || m.outcome?.results.first?.ok != true || m.report!.items.contains(where: { $0.id == "cost" }) { say("what was deleted is gone and no longer in the list", false) }
            if m.progress != nil { say("the whole disk is not measured again after a delete", false) }
            try? fm.removeItem(atPath: project)
            await rest(3.5)
        }
        // Once in small, so that everything is loaded; what comes on top of that in the long run is what piles up
        print("-- once, to have everything loaded"); await all(false); await rest(2); let first = now()
        print("-- and now in earnest"); await all(true); await rest(2); let then = now()
        print("-- what piled up")
        say("memory \(first.memory >> 20) → \(then.memory >> 20) MB", then.memory - first.memory < 40 << 20)
        say("open files \(first.files) → \(then.files), threads \(first.threads) → \(then.threads), windows \(first.windows) → \(then.windows)", then.files - first.files < 20 && then.threads - first.threads < 15 && then.windows - first.windows < 4)
        say("files of its own on the disk \(first.kept >> 10) → \(then.kept >> 10) KB", then.kept < 5 << 20)
        watch.run = false; await rest(0.3); try? fm.removeItem(atPath: place)
        exit(bad ? 1 : 0)
    }
}
