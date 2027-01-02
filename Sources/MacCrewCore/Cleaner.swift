import CrewKit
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
            guard Docker.here(docker) else { return done(false, Words("Docker가 다른 컴퓨터를 보고 있어 그대로 두었습니다", "Docker works on another computer now, so nothing was touched")) }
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
        if let line = try? e.encode(s) { Problems.keep(String(decoding: line, as: UTF8.self), in: log) }
    }
}

/// What became of one thing that was asked to go
public struct Gone {
    let item: DiskItem
    /// Of its places those that are still there, and how large they are now
    let left: [String: Int64]

    /// Looks only at the places that were asked to go. What nothing happened to is not in the answer.
    public static func look(_ asked: [DiskItem], _ summary: CleanSummary) -> [Gone] {
        let ok = Set(summary.results.filter(\.ok).map(\.id))
        return asked.compactMap { i in
            guard let paths = i.action.paths else { return ok.contains(i.id) ? Gone(item: i, left: [:]) : nil }
            let here = paths.filter { var s = stat(); return lstat($0, &s) == 0 }
            if here.count == paths.count && !ok.contains(i.id) { return nil }
            return Gone(item: i, left: Dictionary(here.map { ($0, size($0)) }) { a, _ in a })
        }
    }
    static func size(_ path: String) -> Int64 {
        var s = stat(); guard lstat(path, &s) == 0 else { return 0 }
        if s.st_mode & S_IFMT != S_IFDIR { return Int64(s.st_blocks) * 512 }
        return TreeWalker(roots: [path], splitDepth: 0, threads: 2).run().sizes[path]?.bytes ?? 0
    }
}

extension Action {
    /// What is deleted or moved. nil when somebody else does it, such as Docker.
    var paths: [String]? { switch self { case .remove(let p), .trash(let p): p; default: nil } }
}

extension DiskReport {
    /// Takes out of the list what was deleted, so that the whole disk need not be measured again. Right as well for a result that
    /// was measured while something was being deleted: what it did not see is not subtracted a second time.
    public mutating func settle(_ gone: [Gone], free: Int64, trash: DiskItem? = nil) {
        self.free = free
        for g in gone {
            guard let at = items.firstIndex(where: { $0.id == g.item.id }) else { continue }
            var i = items[at]; let before = i.bytes
            guard let asked = g.item.action.paths.map(Set.init), let mine = i.action.paths else {
                items.remove(at: at); subtract(before, at: nil, part: i.id); continue
            }
            func stays(_ p: String) -> Bool { !asked.contains(p) || g.left[p] != nil }
            func size(_ paths: [String]) -> Int64 { paths.reduce(0) { $0 + (g.left[$1] ?? 0) } }
            let stay = mine.filter(stays)
            if i.pieces.isEmpty {
                if asked.isSuperset(of: mine) { i.bytes = size(stay) }
                else if stay.count < mine.count { i.bytes = max(0, before - max(0, g.item.bytes - size(Array(asked)))) }
                subtract(before - i.bytes, at: mine.first, part: i.id)
            } else {
                i.pieces = i.pieces.compactMap { p in
                    var p = p; let was = p.bytes, first = p.paths.first
                    if asked.isSuperset(of: p.paths) { p.bytes = size(p.paths) }
                    p.paths.removeAll { !stays($0) }
                    if p.paths.isEmpty { p.bytes = 0 }
                    subtract(was - p.bytes, at: first, part: i.id)
                    return p.paths.isEmpty ? nil : p
                }
                i.bytes = i.pieces.reduce(0) { $0 + $1.bytes }
            }
            if case .remove = i.action { i.action = .remove(stay) } else { i.action = .trash(stay) }
            i.places.removeAll { !stays($0) }
            if stay.isEmpty || i.bytes < 1_000_000 { items.remove(at: at) } else { items[at] = i }
        }
        if let trash {
            items.removeAll { $0.id == trash.id }; items.append(trash)
            if let p = parts.firstIndex(where: { $0.id == trash.id }) { parts[p].bytes = trash.bytes }
            else if !parts.isEmpty { parts.append(DiskPart(id: trash.id, name: trash.title, note: Catalog.trashNote, bytes: trash.bytes)) }
        }
        // What the folders do not explain
        if let u = parts.firstIndex(where: { $0.id == Catalog.unseen }) { parts[u].bytes = max(0, used - parts.reduce(0) { $0 + $1.bytes } + parts[u].bytes) }
        parts.removeAll { $0.bytes <= 0 }
    }
    private mutating func subtract(_ bytes: Int64, at path: String?, part id: String) {
        guard bytes > 0 else { return }
        func above(_ root: String, _ p: String) -> Bool { p == root || p.hasPrefix(root + "/") }
        // The Trash by its name; otherwise the part with the nearest folder above
        var best: (Int, Int)?
        for (n, p) in parts.enumerated() {
            if p.id == id { best = (n, .max); break }
            guard let path else { continue }
            for r in p.roots ?? [] where above(r, path) && r.count > best?.1 ?? 0 { best = (n, r.count) }
        }
        guard let n = best?.0 else { return }
        parts[n].bytes = max(0, parts[n].bytes - bytes)
        if let path, let c = parts[n].children.firstIndex(where: { above($0.path, path) }) { parts[n].children[c].bytes -= bytes }
        parts[n].children.removeAll { $0.bytes < 50_000_000 }
    }
}

public enum Usage {
    /// Folders some program of mine works in now (its current folder, or a program file it runs).
    /// nil when `lsof` did not finish. Its answer can never be empty, because MacCrew itself is in it.
    public static func openFolders() -> Set<String>? {
        let r = Shell.run("/usr/sbin/lsof", ["-nP", "-w", "-u", "\(getuid())", "-a", "-d", "cwd,txt", "-Fcn"], timeout: 30)
        guard r.status != 124, r.status != 127, r.out.contains("\nn/") else { return nil }
        return folders(in: r.out)
    }

    /// `lsof` names a program once (`c…`) and then its files (`n…`).
    /// Spotlight reads every new file for its index. That is nobody working in the folder, and a folder that was just made would look in use.
    static func folders(in out: String) -> Set<String> {
        var found = Set<String>(), spotlight = false
        for l in out.split(separator: "\n") {
            if l.hasPrefix("c") { spotlight = l.hasPrefix("cmdworker") } else if l.hasPrefix("n/"), !spotlight { found.insert(String(l.dropFirst())) }
        }
        return found
    }
}

public enum Docker {
    public static var path: String? {
        ["/usr/local/bin/docker", "/opt/homebrew/bin/docker", CrewPaths.home + "/.docker/bin/docker"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }
    /// Docker can be set to work on another computer (a context, DOCKER_HOST). What lies there is not on this disk and not ours to clear.
    public static func here(_ docker: String) -> Bool {
        here(host: ProcessInfo.processInfo.environment["DOCKER_HOST"] ?? "", context: Shell.run(docker, ["context", "show"], timeout: 5).out.trimmingCharacters(in: .whitespacesAndNewlines))
    }
    public static func here(host: String, context: String) -> Bool {
        (host.isEmpty || host.hasPrefix("unix:")) && (["default", "desktop-linux", "orbstack", "rancher-desktop"].contains(context) || context == "colima" || context.hasPrefix("colima-"))
    }
    /// What `docker system df` says may go: (build cache, unnamed images). nil when Docker is off.
    public static func reclaimable() -> (build: Int64, dangling: Int64)? {
        guard let docker = path, here(docker) else { return nil }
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
