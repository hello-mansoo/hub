import Foundation

public struct CleanResult: Codable, Equatable {
    public var id: String
    public var title: Words
    public var ok: Bool
    public var message: Words
    public init(id: String, title: Words, ok: Bool, message: Words) { self.id = id; self.title = title; self.ok = ok; self.message = message }
}

public struct CleanSummary: Codable {
    public var at: Date
    public var results: [CleanResult]
    public var freeBefore: Int64
    public var freeAfter: Int64
    /// What the disk really gained. Other programs write at the same time, so it can differ from the sum of the items.
    public var gained: Int64 { freeAfter - freeBefore }
    public init(at: Date, results: [CleanResult], freeBefore: Int64, freeAfter: Int64) { self.at = at; self.results = results; self.freeBefore = freeBefore; self.freeAfter = freeAfter }
}

public struct Cleaner {
    let rules: DeleteRules
    /// Bundle ids running now
    let running: () -> Set<String>
    /// Folders in use, or nil when that could not be found out: then nothing is deleted
    let busyPaths: () -> Set<String>?
    let trash: (URL) throws -> Void
    let log: URL?

    public init(rules: DeleteRules = DeleteRules(), running: @escaping () -> Set<String>, busyPaths: @escaping () -> Set<String>? = { Usage.openFolders() },
                trash: @escaping (URL) throws -> Void = { try FileManager.default.trashItem(at: $0, resultingItemURL: nil) },
                log: URL? = CrewPaths.support.appendingPathComponent("cleanup-log.jsonl")) {
        self.rules = rules; self.running = running; self.busyPaths = busyPaths; self.trash = trash; self.log = log
    }

    public func clean(_ items: [DiskItem], progress: (DiskItem) -> Void = { _ in }) -> CleanSummary {
        let before = Volume.now().free
        var results: [CleanResult] = []
        // Asked again here: an app may have been opened since the list was made
        let busy = busyPaths()
        for item in items {
            progress(item)
            results.append(clean(item, busy))
        }
        let summary = CleanSummary(at: Date(), results: results, freeBefore: before, freeAfter: Volume.now().free)
        write(summary)
        return summary
    }

    private func clean(_ item: DiskItem, _ busy: Set<String>?) -> CleanResult {
        func done(_ ok: Bool, _ message: Words) -> CleanResult { CleanResult(id: item.id, title: item.title, ok: ok, message: message) }
        if !running().isDisjoint(with: item.closeFirst) { return done(false, Words("앱이 켜져 있어 그대로 두었습니다", "The app is open, so nothing was touched")) }
        var around = Surroundings()
        around.home = rules.home; around.scratch = rules.scratch + "/s"; around.openFolders = busy ?? []
        /// Somebody works in it now, or has come back to the project since the list was made
        func inUse(_ path: String) -> Bool {
            if around.inUse(path) { return true }
            guard TreeWalker.generatedNames.contains((path as NSString).lastPathComponent) else { return false }
            if path.hasPrefix(around.scratch + "/") { return around.inUse(around.scratch + "/" + path.dropFirst(around.scratch.count + 1).prefix { $0 != "/" }) }
            return FileManager.default.fileExists(atPath: path) && !Catalog.idleProject(path, around)
        }
        let unknown = Words("무엇이 쓰는 중인지 확인하지 못해 그대로 두었습니다. 잠시 뒤 다시 해 보세요", "Could not find out what is in use, so nothing was touched. Try again in a while")
        switch item.action {
        case .none:
            return done(false, Words("지우는 항목이 아닙니다", "Nothing to delete here"))
        case .dockerBuildCache, .dockerDanglingImages:
            guard let docker = Docker.path else { return done(false, Words("Docker를 찾지 못했습니다", "Docker was not found")) }
            let args = item.action == .dockerBuildCache ? ["builder", "prune", "-f"] : ["image", "prune", "-f"]
            let r = Shell.run(docker, args, timeout: 180)
            return done(r.ok, r.ok ? Words("비웠습니다", "Cleared") : Words("Docker가 응답하지 않았습니다", "Docker did not answer"))
        case .remove(let paths):
            guard item.tier == .safe else { return done(false, Words("지워도 되는 항목이 아닙니다", "Not on the list of things that may go")) }
            guard busy != nil else { return done(false, unknown) }
            var failed: [Words] = []
            for path in paths {
                if let why = rules.refusal(path) { failed.append(why); continue }
                if inUse(path) { failed.append(Words("쓰는 중이라 그대로 두었습니다", "In use, so nothing was touched")); continue }
                do { try FileManager.default.removeItem(atPath: path) }
                catch CocoaError.fileNoSuchFile { }
                catch { failed.append(Words("일부 파일을 지우지 못했습니다", "Some files could not be deleted")) }
            }
            if failed.isEmpty { return done(true, Words("지웠습니다", "Deleted")) }
            if failed.count == paths.count { return done(false, failed[0]) }
            return done(true, Words("\(failed.count)곳은 남았습니다: \(failed[0].ko)", "\(failed.count) left: \(failed[0].en)"))
        case .trash(let paths):
            guard busy != nil else { return done(false, unknown) }
            var failed = 0
            for path in paths {
                if inUse(path) || rules.trashRefusal(path) != nil { failed += 1; continue }
                do { try trash(URL(fileURLWithPath: path)) } catch { failed += 1 }
            }
            return failed == 0 ? done(true, Words("휴지통으로 옮겼습니다", "Moved to the Trash")) : done(false, Words("\(failed)개를 옮기지 못했습니다", "\(failed) could not be moved"))
        }
    }

    private func write(_ s: CleanSummary) {
        guard let log else { return }
        let e = JSONEncoder(); e.dateEncodingStrategy = .iso8601
        guard var line = try? e.encode(s) else { return }
        line.append(0x0A)
        if let h = try? FileHandle(forWritingTo: log) { h.seekToEndOfFile(); h.write(line); try? h.close() } else { try? line.write(to: log) }
    }
}

public enum Usage {
    /// Folders some program of mine works in now (its current folder, or a program file it runs).
    /// nil when `lsof` did not finish. Its answer can never be empty, because MacCrew itself is in it.
    public static func openFolders() -> Set<String>? {
        let r = Shell.run("/usr/sbin/lsof", ["-nP", "-w", "-u", "\(getuid())", "-a", "-d", "cwd,txt", "-Fn"], timeout: 30)
        guard r.status != 124, r.status != 127, r.out.contains("\nn/") else { return nil }
        return Set(r.out.split(separator: "\n").filter { $0.hasPrefix("n/") }.map { String($0.dropFirst()) })
    }
}

public enum Docker {
    public static var path: String? {
        ["/usr/local/bin/docker", "/opt/homebrew/bin/docker", CrewPaths.home + "/.docker/bin/docker"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }
    /// What `docker system df` says may go: (build cache, unnamed images). nil when Docker is off.
    public static func reclaimable() -> (build: Int64, dangling: Int64)? {
        guard let docker = path else { return nil }
        let r = Shell.run(docker, ["system", "df", "--format", "{{.Type}}\t{{.Reclaimable}}"], timeout: 12)
        guard r.ok else { return nil }
        var build: Int64 = 0
        for line in r.out.split(separator: "\n") {
            let c = line.split(separator: "\t")
            if c.count == 2, c[0] == "Build Cache" { build = parse(String(c[1])) }
        }
        let d = Shell.run(docker, ["images", "-f", "dangling=true", "--format", "{{.Size}}"], timeout: 12)
        return (build, d.out.split(separator: "\n").reduce(0) { $0 + parse(String($1)) })
    }
    /// "1.24GB (30%)" → bytes
    public static func parse(_ text: String) -> Int64 {
        let t = text.split(separator: " ").first.map(String.init) ?? ""
        for (unit, by) in [("TB", 1e12), ("GB", 1e9), ("MB", 1e6), ("kB", 1e3), ("B", 1.0)] where t.hasSuffix(unit) {
            return Int64((Double(t.dropLast(unit.count)) ?? 0) * by)
        }
        return 0
    }
}
