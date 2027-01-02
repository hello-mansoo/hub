import AppKit
import CrewKit
import CrewUI
import MacCrewCore

/// What the same program does from a terminal: `MacCrew --scan`. Reads only.
enum CommandLineMode {
    static func run(_ args: [String]) -> Bool {
        if args.count > 2, args[1] == "--apart" { Apart.become(Array(args.dropFirst(2))) }
        if args.contains("--scan") { scan(); return true }
        if args.contains("--check") {
            let all = SelfCheck.run()
            for c in all { print(c.result == .good ? "✔" : c.result == .look ? "!" : "✘", c.name.text, "·", c.note.text) }
            if args.contains("--strict") && all.contains(where: { $0.result == .bad }) { exit(1) }
            return true
        }
        if args.contains("--battery") {
            let u = Programs.use()
            for p in u.apps.sorted(by: { ($0.now ?? 0) > ($1.now ?? 0) }).prefix(12) { print("\(Int((p.now ?? 0) * 100))%\t\(spanText(p.perDay))\t\(p.name)\t\(Known.about(p)?.text ?? "")\(Known.closable(p) ? " [+]" : "")") }
            for b in Banks.read(u.all) { print(b.running ? "on " : "off", b.atStart ? "starts by itself" : "stays off", b.program.name, spanText(b.cpu), spanText(b.age)) }
            return true
        }
        if args.contains("--update") {
            let done = DispatchSemaphore(value: 0); nonisolated(unsafe) var code: Int32 = 1
            Task.detached {
                do {
                    let v = try await Updates.latest()
                    if Updates.newer(v, than: Updates.version) { print("\(Updates.version) → \(v)"); try await Install.update(to: v) } else { print("\(Updates.version) is the newest") }
                    code = 0
                } catch { print("✘ \(error.localizedDescription)") }
                done.signal()
            }
            done.wait(); exit(code)
        }
        // Print what MacCrew would have root run, for reading and for scripts/try-*.sh
        if let i = args.firstIndex(of: "--lid-script"), i + 2 < args.count, let pid = Int32(args[i + 2]) { print(LidAwake.script(flag: args[i + 1], pid: pid)); return true }
        if let i = args.firstIndex(of: "--bank-script"), i + 1 < args.count {
            print(Banks.script(BankProgram.all, on: args[i + 1] != "off", minutes: args[i + 1] == "visit" ? (i + 2 < args.count ? Int(args[i + 2]) : nil) ?? 60 : nil))
            return true
        }
        if args.contains("--responsible") { exit(Apart.standsAlone() ? 0 : 1) }
        if args.contains("--shut") {
            let roots = args.drop { $0 != "--shut" }.dropFirst()
            let o = TreeWalker(roots: roots.isEmpty ? [CrewPaths.home] : Array(roots)).run()
            for r in roots { print(sizeText(o.sizes[r]?.bytes ?? 0), r) }
            print(o.shut.sorted().map(CrewPaths.short).joined(separator: "\n"))
            return true
        }
        return false
    }

    static func scan() {
        let walker = Scanner.walker(full: !CommandLine.arguments.contains("--no-permission"))
        if CommandLine.arguments.contains("--quick") {
            let r = Scanner.report(Scanner.quick(), AppWatch.surroundings(), kept: Catalog.keptAtFirst)
            print("\(String(format: "%.1f", r.seconds)) s"); for i in r.items(.safe) { print("  \(sizeText(i.bytes))\t\(i.title.text)") }
            return
        }
        let r = Scanner.report(walker, AppWatch.surroundings(), kept: Catalog.keptAtFirst)
        print("\(sizeText(r.used)) 사용 / \(sizeText(r.total)) · \(sizeText(r.free)) 남음 · \(String(format: "%.0f", r.seconds))초 · 못 연 폴더 \(r.denied)개 · 전체 접근 \(DiskAccess.full() ? "있음" : "없음")")
        for (tier, title) in [(Tier.safe, "지워도 되는 것"), (.review, "보고 정할 것"), (.keep, "남겨 둘 것")] {
            let items = r.items(tier)
            print("\n\(title)  \(sizeText(items.reduce(0) { $0 + $1.bytes }))")
            for i in items { print("  \(sizeText(i.bytes))\t\(i.title.text)\(i.busy.map { " [\($0.text)]" } ?? "")\t\(i.why.text)") }
        }
        if CommandLine.arguments.contains("--places") { for i in r.items where i.tier == .safe { print("\n\(i.title.text)"); for p in i.places.prefix(60) { print("   ", CrewPaths.short(p)) } } }
        print("\n구성")
        for p in r.parts { print("  \(sizeText(p.bytes))\t\(p.name.text)\t" + p.children.prefix(4).map { "\(CrewPaths.short($0.path)) \(sizeText($0.bytes))" }.joined(separator: ", ")) }
    }
}

enum AppWatch {
    static func running() -> [RunningApp] {
        NSWorkspace.shared.runningApplications.compactMap { a in a.bundleIdentifier.map { RunningApp(id: $0, name: a.localizedName ?? "") } }
    }
    static func surroundings() -> Surroundings {
        var s = Surroundings()
        s.running = running()
        if let open = Usage.openFolders() { s.openFolders = open } else { s.blind = true }
        s.docker = s.running.contains { $0.id == "com.docker.docker" } ? Docker.reclaimable() : nil
        s.appName = { id in
            NSWorkspace.shared.urlForApplication(withBundleIdentifier: id).map { FileManager.default.displayName(atPath: $0.path).replacingOccurrences(of: ".app", with: "") }
        }
        return s
    }
}
