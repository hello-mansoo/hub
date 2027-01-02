import CrewKit
import Foundation

public struct RunningApp: Equatable {
    public var id: String, name: String
    public init(id: String, name: String) { self.id = id; self.name = name }
}

/// Everything the rules look at besides the sizes, so a test can hand in a made-up Mac.
public struct Surroundings {
    public var home = CrewPaths.home
    public var scratch = "/private/tmp/claude-\(getuid())/s"
    public var now = Date()
    public var running: [RunningApp] = []
    public var openFolders: Set<String> = []
    public var docker: (build: Int64, dangling: Int64)?
    public var appName: (String) -> String? = { _ in nil }
    public init() {}
    /// What is in use could not be found out, so everything counts as in use
    public var blind = false
    func inUse(_ path: String) -> Bool { blind || openFolders.contains { $0 == path || $0.hasPrefix(path + "/") } }
}

/// Turns sizes into a list a person can decide on. To teach MacCrew a new place, add it here and to `DeleteRules`.
public enum Catalog {
    static let day: TimeInterval = 86400

    /// Left alone until the owner lets them go
    public static let keptAtFirst = Set(CacheRule.all.filter(\.pinned).map(\.id))

    /// Folders deeper than the walker records by itself
    public static func interest(home: String = CrewPaths.home) -> Set<String> {
        func children(_ p: String) -> [String] { ((try? FileManager.default.contentsOfDirectory(atPath: p)) ?? []).filter { !$0.hasPrefix(".DS") }.map { p + "/" + $0 } }
        func expand(_ pattern: String) -> [String] {
            pattern.split(separator: "/").reduce([home]) { found, part in
                part.hasSuffix("*") ? found.flatMap(children).filter { ($0 as NSString).lastPathComponent.hasPrefix(part.dropLast()) } : found.map { $0 + "/" + part }
            }
        }
        var all = Set(CacheRule.all.flatMap(\.paths).flatMap(expand) + expand("Library/Caches/ms-playwright/*") + expand("Library/Caches/*/" + CacheRule.sparkle))
        for app in children(home + "/Library/Application Support") { for c in CacheRule.electron { all.insert(app + "/" + c) } }
        for area in ["workspaces", "research-archives", "research-data"] { all.formUnion(expand("orca/\(area)/*/*")) }
        return all
    }

    public static func items(_ w: TreeWalker.Output, _ s: Surroundings, kept: Set<String> = keptAtFirst) -> [DiskItem] {
        var items = safe(w, s) + review(w, s) + keep(w, s)
        for i in items.indices where kept.contains(items[i].id) && items[i].tier != .keep {
            items[i].tier = .keep
        }
        return items.sorted { $0.bytes > $1.bytes }
    }

    // MARK: may go

    static func safe(_ w: TreeWalker.Output, _ s: Surroundings) -> [DiskItem] {
        let caches = s.home + "/Library/Caches", support = s.home + "/Library/Application Support"
        func size(_ p: String) -> Int64 { w.sizes[p]?.bytes ?? 0 }
        func children(_ p: String) -> [String] { w.sizes.keys.filter { $0.hasPrefix(p + "/") && !$0.dropFirst(p.count + 1).contains("/") } }
        var items: [DiskItem] = []
        func add(_ id: String, _ title: Words, _ why: Words, _ after: Words, _ paths: [String], close: [String] = [], least: Int64 = 20_000_000, ticked: Bool = true, open: Bool = true) {
            let paths = paths.filter { size($0) > 0 }.sorted()
            let bytes = paths.reduce(0) { $0 + size($1) }
            guard bytes >= least else { return }
            var item = DiskItem(id: id, tier: .safe, title: title, why: why, after: after, bytes: bytes, places: paths, action: .remove(paths), closeFirst: close, ticked: ticked)
            if open && paths.count > 1 { item.pieces = largest(paths.map { Piece(name: ($0 as NSString).lastPathComponent, place: folder(of: $0, s), paths: [$0], bytes: size($0)) }) }
            items.append(item)
        }

        let below = w.sizes.keys.filter { $0.hasPrefix(s.home + "/") }
        for rule in CacheRule.all {
            let paths = below.filter { path in !path.hasSuffix("/LocalHistory") && rule.paths.contains { CacheRule.matches($0, String(path.dropFirst(s.home.count + 1))) } }
            add(rule.id, rule.title, rule.why, rule.after, paths, close: rule.close)
        }

        // Every browser kind keeps its newest build: projects of today test with it
        let builds = Dictionary(grouping: children(caches + "/ms-playwright").filter { CacheRule.testBrowser(($0 as NSString).lastPathComponent) }) { ($0 as NSString).lastPathComponent.split(separator: "-").dropLast().joined(separator: "-") }
        let old = builds.values.flatMap { $0.sorted { revision($0) < revision($1) }.dropLast() }
        add("playwright", Words("예전 테스트용 브라우저 \(old.count)개", "\(old.count) old test browsers"), Words("Playwright가 새 판을 받으면서 남긴 옛 판. 종류마다 최신 판은 남깁니다", "Older Playwright builds. The newest of each kind stays"),
            Words("옛 판을 쓰는 프로젝트는 npx playwright install로 다시 받습니다", "A project pinned to one gets it back with npx playwright install"), old, ticked: false)

        let apps = Set(w.sizes.keys.filter { $0.hasPrefix(support + "/") }.map { support + "/" + $0.dropFirst(support.count + 1).prefix { $0 != "/" } })
        for app in apps {
            let name = (app as NSString).lastPathComponent
            add("app:" + name, Words("\(name) 앱 캐시", "\(name) app cache"), Words("앱이 화면을 빨리 띄우려고 쌓아 둔 사본", "Copies the app keeps to start faster"), Words("앱을 열면 다시 만듭니다", "Made again when the app opens"),
                CacheRule.electron.map { app + "/" + $0 }, close: owner(name, s), least: 50_000_000, ticked: CacheRule.chromium(app), open: false)
        }
        // By Apple's rule an app must be able to make anything in Library/Caches again
        let named = Set(CacheRule.all.flatMap(\.paths).compactMap { p in p.hasPrefix("Library/Caches/") ? String(p.split(separator: "/")[2]) : nil } + ["ms-playwright", "CloudKit"])
        for cache in children(caches) {
            let name = (cache as NSString).lastPathComponent
            if named.contains(name) || name.hasPrefix("com.apple.") { continue }
            let id = name.replacingOccurrences(of: ".ShipIt", with: "").replacingOccurrences(of: "-updater", with: ""), title = s.appName(id) ?? id.split(separator: ".").last.map(String.init) ?? id
            let close = id.contains(".") ? [id] : owner(id, s)
            let sparkle = cache + "/" + CacheRule.sparkle, updates = CacheRule.onlyUpdates(name) ? cache : sparkle
            add("update:" + name, Words("\(title) 업데이트 파일", "\(title) updates"), Words("앱이 스스로 업데이트하려고 내려받은 설치 파일. 앱에 저장한 내용은 들어 있지 않습니다", "New versions the app downloaded to update itself. Nothing you saved in the app"),
                Words("새 버전이 있으면 다시 받습니다", "Downloaded again if there is a newer version"), [updates], close: close, least: 50_000_000)
            // What else is in there differs from app to app, so a person decides
            let rest = updates == cache ? 0 : size(cache) - size(sparkle)
            if rest >= 100_000_000, let names = try? FileManager.default.contentsOfDirectory(atPath: cache) {
                let paths = names.filter { $0 != CacheRule.sparkle }.map { cache + "/" + $0 }.sorted()
                items.append(DiskItem(id: "cache:" + name, tier: .safe, title: Words("\(title) 캐시", "\(title) cache"), why: Words("앱이 쌓아 둔 사본. 무엇이 들었는지는 앱마다 달라서 미리 고르지 않았습니다", "Copies the app keeps. What is inside differs from app to app, so it is not ticked for you"),
                                      after: Words("앱이 필요할 때 다시 만듭니다", "Made again when the app needs them"), bytes: rest, places: [cache], action: .remove(paths), closeFirst: close, ticked: false))
            }
        }

        // What a finished piece of work left in the temporary folder
        let finished = sessions(w, s).filter { $0.busy == nil }
        let made = w.generated.filter { g in finished.contains { g.key.hasPrefix($0.path + "/") } }
        let madeBytes = made.values.reduce(0) { $0 + $1.bytes }
        if madeBytes >= 20_000_000 {
            var item = DiskItem(id: "scratch-builds", tier: .safe, title: Words("끝난 Claude 작업의 빌드 폴더", "Build folders of finished Claude work"),
                                  why: Words("임시 폴더에 남은 node_modules와 빌드 결과 \(made.count)개. 하루 넘게 쓰지 않은 작업만", "\(made.count) node_modules and build folders in temporary work nobody used for a day"),
                                  after: Words("필요하면 npm install로 다시 만듭니다", "npm install makes them again"), bytes: madeBytes, places: finished.map(\.path), action: .remove(made.keys.sorted()))
            item.pieces = projects(made.map { ($0.key, $0.value.bytes, nil) }, s)
            items.append(item)
        }
        let idle = w.generated.compactMap { path, t in lastTouched(path, s).flatMap { isIdle($0, s) ? (path: path, bytes: t.bytes, touched: Optional($0)) : nil } }
        let idleBytes = idle.reduce(0) { $0 + $1.bytes }, idlePaths = idle.map(\.path).sorted()
        if idleBytes >= 50_000_000 {
            let pieces = projects(idle, s)
            var item = DiskItem(id: "idle-modules", tier: .safe, title: Words("오래 안 쓴 프로젝트의 node_modules", "node_modules of idle projects"),
                                  why: Words("한 달 넘게 손대지 않은 프로젝트 \(pieces.count)개. 코드와 잠금 파일은 그대로 둡니다", "\(pieces.count) projects untouched for a month. Code and lock files stay"),
                                  after: Words("다시 쓸 때 npm install을 한 번 합니다", "Run npm install once when you come back"), bytes: idleBytes, places: idlePaths, action: .remove(idlePaths))
            item.pieces = pieces
            items.append(item)
        }
        if let t = trash(home: s.home, bytes: size(s.home + "/.Trash")) { items.append(t) }
        if let d = s.docker {
            if d.build >= 50_000_000 { items.append(DiskItem(id: "docker-build", tier: .safe, title: Words("Docker 빌드 캐시", "Docker build cache"), why: Words("이미지를 만들며 남은 중간 단계", "Steps left over from building images"), after: Words("다음 빌드가 한 번 느려집니다", "The next build is slower once"), bytes: d.build, places: [], action: .dockerBuildCache)) }
            if d.dangling >= 50_000_000 { items.append(DiskItem(id: "docker-images", tier: .safe, title: Words("이름 없는 Docker 이미지", "Unnamed Docker images"), why: Words("새로 빌드하면서 이름을 잃은 옛 이미지. 데이터(볼륨)는 건드리지 않습니다", "Old images that lost their name to a newer build. Volumes are not touched"), after: Words("쓰는 곳이 없습니다", "Nothing uses them"), bytes: d.dangling, places: [], action: .dockerDanglingImages)) }
        }
        return items
    }

    static func revision(_ path: String) -> Int { Int(path.split(separator: "-").last ?? "") ?? 0 }

    /// Ids of the running apps that own a folder with this name
    static func owner(_ folder: String, _ s: Surroundings) -> [String] {
        let known = ["Code": "com.microsoft.VSCode", "Claude": "com.anthropic.claudefordesktop", "discord": "com.hnc.Discord", "orca": "com.stablyai.orca", "Docker Desktop": "com.docker.docker", "Notion": "notion.id", "Slack": "com.tinyspeck.slackmacgap"]
        return Array(Set([known[folder]].compactMap { $0 } + s.running.filter { $0.name.caseInsensitiveCompare(folder) == .orderedSame }.map(\.id))).sorted()
    }

    struct Session { var path: String; var totals: TreeWalker.Totals; var busy: Words? }

    /// One folder for each Claude Code session. In use: a program works in it, or something changed within a day.
    static func sessions(_ w: TreeWalker.Output, _ s: Surroundings) -> [Session] {
        w.sizes.compactMap { path, t in
            guard path.hasPrefix(s.scratch + "/"), !path.dropFirst(s.scratch.count + 1).contains("/") else { return nil }
            let fresh = s.now.timeIntervalSince1970 - Double(t.newest) < day
            return Session(path: path, totals: t, busy: s.inUse(path) ? Words("지금 쓰는 작업입니다", "In use now") : fresh ? Words("하루 안에 쓴 작업입니다", "Used within a day") : nil)
        }
    }

    static func largest(_ pieces: [Piece]) -> [Piece] { pieces.sorted { ($1.bytes, $0.name) < ($0.bytes, $1.name) } }
    static func folder(of path: String, _ s: Surroundings) -> String {
        let up = (path as NSString).deletingLastPathComponent
        return up.hasPrefix(s.home) ? "~" + up.dropFirst(s.home.count) : up
    }
    /// One piece for each project: its `node_modules` and `.next` go together
    static func projects(_ found: [(path: String, bytes: Int64, touched: Date?)], _ s: Surroundings) -> [Piece] {
        largest(Dictionary(grouping: found) { ($0.path as NSString).deletingLastPathComponent }.map { project, parts in
            Piece(name: (project as NSString).lastPathComponent, place: folder(of: project, s), paths: parts.map(\.path).sorted(), bytes: parts.reduce(0) { $0 + $1.bytes }, changed: parts.compactMap(\.touched).max())
        })
    }

    static func isIdle(_ touched: Date, _ s: Surroundings) -> Bool { s.now.timeIntervalSince(touched) > 30 * day }
    /// `node_modules` or `.next` of a project with a lock file that nobody touched for a month
    static func idleProject(_ path: String, _ s: Surroundings) -> Bool { lastTouched(path, s).map { isIdle($0, s) } ?? false }

    /// When somebody last changed the project around this `node_modules` or `.next`. nil when it must stay: in use, or nothing to install it again from.
    static func lastTouched(_ path: String, _ s: Surroundings) -> Date? {
        let name = (path as NSString).lastPathComponent
        guard ["node_modules", ".next"].contains(name), path.hasPrefix(s.home + "/"), DeleteRules(home: s.home, scratch: s.scratch).refusal(path) == nil else { return nil }
        let fm = FileManager.default
        let project = (path as NSString).deletingLastPathComponent
        guard fm.fileExists(atPath: project + "/package.json") else { return nil }
        var top = project, locked = false
        for _ in 0..<4 where top.count > s.home.count {
            if ["package-lock.json", "yarn.lock", "pnpm-lock.yaml", "bun.lockb", "bun.lock"].contains(where: { fm.fileExists(atPath: top + "/" + $0) }) { locked = true; break }
            top = (top as NSString).deletingLastPathComponent
        }
        guard locked, !s.inUse(top) else { return nil }
        func changed(_ p: String) -> Date { (try? fm.attributesOfItem(atPath: p)[.modificationDate] as? Date) ?? .distantPast }
        let looked = [project, top].flatMap { dir in ((try? fm.contentsOfDirectory(atPath: dir)) ?? []).filter { !TreeWalker.generatedNames.contains($0) }.map { dir + "/" + $0 } } + [top + "/.git/index", top + "/.git/HEAD"]
        let touched = looked.map(changed).max() ?? .distantPast
        // A file that was only edited, somewhere deep, leaves the folders above it as they were. Seen from here such a project looks idle, so look inside before saying so.
        return isIdle(touched, s) ? max(touched, newest(project)) : touched
    }
    /// The newest change of a file in a project, without what is made again
    private static func newest(_ project: String) -> Date {
        let keys: Set<URLResourceKey> = [.contentModificationDateKey, .isDirectoryKey]; var newest = Date.distantPast
        guard let all = FileManager.default.enumerator(at: URL(fileURLWithPath: project), includingPropertiesForKeys: Array(keys)) else { return newest }
        for case let file as URL in all {
            guard let v = try? file.resourceValues(forKeys: keys) else { continue }
            if v.isDirectory == true { if TreeWalker.generatedNames.contains(file.lastPathComponent) || file.lastPathComponent == ".git" { all.skipDescendants() } }
            else { newest = max(newest, v.contentModificationDate ?? .distantPast) }
        }
        return newest
    }

    // MARK: look first

    public static let toTrash = Words("휴지통으로 옮깁니다", "Goes to the Trash")

    static func review(_ w: TreeWalker.Output, _ s: Surroundings) -> [DiskItem] {
        var items: [DiskItem] = []
        for x in sessions(w, s) {
            let made = w.generated.filter { $0.key.hasPrefix(x.path + "/") }.values.reduce(0) { $0 + $1.bytes }
            let bytes = x.busy == nil ? x.totals.bytes - made : x.totals.bytes
            if bytes < 100_000_000 { continue }
            items.append(DiskItem(id: "scratch:" + (x.path as NSString).lastPathComponent, tier: .review, title: Words("Claude 작업 임시 폴더", "Temporary folder of Claude work"), why: Words("작업 중에 만든 화면 사진, 영상, 복사본. 남길 것이 있는지 보고 지우세요", "Screenshots, recordings and copies made on the way. Look for anything to keep"),
                                  after: toTrash, bytes: bytes, places: [x.path], action: .trash([x.path]), busy: x.busy, changed: Date(timeIntervalSince1970: Double(x.totals.newest)), ticked: false))
        }
        let own = DeleteRules.own, rules = DeleteRules(home: s.home, scratch: (s.scratch as NSString).deletingLastPathComponent)
        let files = w.bigFiles.filter { $0.bytes >= 500_000_000 }
        // A folder that is large by its many files: the innermost one, so that a whole part of somebody's life is never one tick.
        // One that is large by a few huge files shows those instead.
        func place(_ path: String) -> (name: String, rest: [String])? {
            guard path.hasPrefix(s.home + "/") else { return nil }
            let rest = path.dropFirst(s.home.count + 1).split(separator: "/").map(String.init)
            return rest.first.flatMap { own[$0] }.map { ($0, rest) }
        }
        let large = w.sizes.filter { path, t in
            guard t.bytes >= 1_000_000_000, place(path) != nil, rules.trashRefusal(path) == nil else { return false }
            return files.filter { $0.path.hasPrefix(path + "/") }.reduce(0) { $0 + $1.bytes } < t.bytes / 2
        }
        let whole = large.keys.filter { path in !large.keys.contains { $0.hasPrefix(path + "/") } }
        for path in whole {
            guard let t = large[path], let (place, rest) = place(path), let name = rest.last else { continue }
            items.append(DiskItem(id: "folder:" + path, tier: .review, title: Words(name), why: Words("폴더 · " + ([place] + rest.dropFirst().dropLast()).joined(separator: " › ") + " · 파일 \(t.files)개", "Folder · " + rest.dropLast().joined(separator: " › ") + " · \(t.files) files"), after: toTrash,
                                  bytes: t.bytes, places: [path], action: .trash([path]), busy: s.inUse(path) ? Words("쓰는 중입니다", "In use") : nil, changed: Date(timeIntervalSince1970: Double(t.newest)), ticked: false))
        }
        for f in files {
            guard let (place, rest) = place(f.path), let name = rest.last, rules.trashRefusal(f.path) == nil, !whole.contains(where: { f.path.hasPrefix($0 + "/") }) else { continue }
            items.append(DiskItem(id: "file:" + f.path, tier: .review, title: Words(name), why: Words(([place] + rest.dropFirst().dropLast()).joined(separator: " › "), rest.dropLast().joined(separator: " › ")), after: toTrash,
                                  bytes: f.bytes, places: [f.path], action: .trash([f.path]), busy: s.inUse(f.path) ? Words("쓰는 중입니다", "In use") : nil, changed: Date(timeIntervalSince1970: Double(f.modified)), ticked: false))
        }
        let phone = s.home + "/Library/Application Support/MobileSync"
        if let t = w.sizes[phone], t.bytes >= 100_000_000 {
            items.append(DiskItem(id: "phone-backup", tier: .review, title: Words("아이폰·아이패드 백업", "iPhone and iPad backups"), why: Words("맥에 저장한 기기 백업. Finder에서 기기를 연결하고 ‘백업 관리’에서 고릅니다", "Connect the device, then choose Manage Backups in Finder"), bytes: t.bytes, places: [phone], action: .none, ticked: false))
        }
        let downloads = s.home + "/Downloads"
        let installers = ((try? FileManager.default.contentsOfDirectory(atPath: downloads)) ?? []).filter { ["dmg", "pkg", "iso"].contains(($0 as NSString).pathExtension.lowercased()) }.map { downloads + "/" + $0 }
            .compactMap { p -> (String, Int64)? in
                guard let a = try? FileManager.default.attributesOfItem(atPath: p), let size = a[.size] as? Int64, size < 500_000_000, let d = a[.modificationDate] as? Date, s.now.timeIntervalSince(d) > 30 * day else { return nil }
                return (p, size)
            }
        if installers.reduce(0, { $0 + $1.1 }) >= 50_000_000 {
            var item = DiskItem(id: "installers", tier: .review, title: Words("예전 설치 파일 \(installers.count)개", "\(installers.count) old installers"), why: Words("다운로드에 남은 dmg·pkg. 설치가 끝났으면 필요 없습니다", "dmg and pkg files left in Downloads"), after: toTrash,
                                  bytes: installers.reduce(0) { $0 + $1.1 }, places: installers.map(\.0), action: .trash(installers.map(\.0)), ticked: false)
            item.pieces = largest(installers.map { Piece(name: ($0.0 as NSString).lastPathComponent, place: folder(of: $0.0, s), paths: [$0.0], bytes: $0.1) })
            items.append(item)
        }
        for (path, t) in w.sizes where path.hasPrefix(s.home + "/orca/research-archives/") && path.dropFirst(s.home.count + 1).split(separator: "/").count == 4 && t.bytes >= 300_000_000 {
            let changed = Date(timeIntervalSince1970: Double(t.newest))
            let busy = s.inUse(path) ? Words("지금 쓰는 폴더입니다", "In use now") : s.now.timeIntervalSince(changed) < 7 * day ? Words("일주일 안에 쓴 폴더입니다", "Used within a week") : nil
            items.append(DiskItem(id: "research:" + path, tier: .review, title: Words("연구 기록 ", "Research ") + (path as NSString).lastPathComponent, why: Words("끝난 연구의 입력과 결과. 아직 읽는 곳이 있는지 확인하고 지우세요", "Inputs and results of finished research. Check that nothing still reads them"), after: toTrash,
                                  bytes: t.bytes, places: [path], action: .trash([path]), busy: busy, changed: changed, ticked: false))
        }
        return items
    }

    // MARK: stays

    static func keep(_ w: TreeWalker.Output, _ s: Surroundings) -> [DiskItem] {
        [("docker", Words("Docker"), Words("프로젝트의 데이터베이스가 들어 있습니다", "Holds the databases of your projects"), [s.home + "/Library/Containers/com.docker.docker"]),
         ("research-data", Words("연구 데이터", "Research data"), Words("연구가 지금도 읽는 자료", "Still read by running research"), [s.home + "/orca/research-data"]),
         ("ai-records", Words("Claude·Codex 대화 기록", "Claude and Codex transcripts"), Words("지우면 예전 작업을 다시 찾을 수 없습니다", "Without them earlier work cannot be found again"), [s.home + "/.claude/projects", s.home + "/.codex/sessions"])]
            .compactMap { id, title, why, places in
                let bytes = places.reduce(0) { $0 + (w.sizes[$1]?.bytes ?? 0) }
                return bytes < 50_000_000 ? nil : DiskItem(id: id, tier: .keep, title: title, why: why, bytes: bytes, places: places, action: .none, ticked: false)
            }
    }

    /// `bytes`: nil to look at the Trash now
    public static func trash(home: String = CrewPaths.home, bytes: Int64? = nil) -> DiskItem? {
        let trash = home + "/.Trash", bytes = bytes ?? Gone.size(trash)
        guard bytes >= 1_000_000, let names = try? FileManager.default.contentsOfDirectory(atPath: trash) else { return nil }
        let count = names.filter { $0 != ".DS_Store" }.count
        return DiskItem(id: "trash", tier: .safe, title: Words("휴지통", "Trash"), why: Words("직접 버린 파일 \(count)개", "\(count) things you threw away"), after: Words("비우면 되돌릴 수 없습니다", "Cannot be undone"), bytes: bytes,
                        places: [trash], action: .remove(names.map { trash + "/" + $0 }), ticked: false)
    }
    static let trashNote = Words("비우면 바로 늘어나는 자리", "Free again as soon as it is emptied")

    // MARK: what the disk is made of

    /// Folders of the system that share the disk of the home folder
    public static let system = ["/Library", "/System/Volumes/Data/System", "/private/var", "/Users/Shared"]

    /// `used` is the whole disk, `data` the volume with the home folder on it. The rest of the disk belongs to macOS.
    public static func parts(_ w: TreeWalker.Output, home: String = CrewPaths.home, used: Int64, data: Int64? = nil, swap: Int64 = 0) -> [DiskPart] {
        func size(_ p: String) -> Int64 { w.sizes[p]?.bytes ?? 0 }
        func children(_ p: String) -> [String] { w.sizes.keys.filter { $0.hasPrefix(p + "/") && !$0.dropFirst(p.count + 1).contains("/") } }
        func part(_ id: String, _ name: Words, _ note: Words, _ roots: [String], minus: [String] = [], open: Bool = true) -> DiskPart {
            let bytes = roots.reduce(0) { $0 + size($1) } - minus.reduce(0) { $0 + size($1) }
            // A folder with a part of its own inside is shown one level deeper
            let kids = (open && roots.count < 3 ? roots.flatMap(children) : roots)
                .flatMap { k in minus.contains { $0.hasPrefix(k + "/") } ? children(k) : [k] }.filter { !minus.contains($0) }
            return DiskPart(id: id, name: name, note: note, bytes: max(0, bytes), children: kids.map { .init(path: $0, bytes: size($0)) }.filter { $0.bytes > 50_000_000 }.sorted { $0.bytes > $1.bytes }.prefix(8).map { $0 }, roots: roots)
        }
        let library = home + "/Library", caches = library + "/Caches", docker = library + "/Containers/com.docker.docker", folders = "/private/var/folders"
        let own = ["Desktop", "Documents", "Downloads", "Movies", "Music", "Pictures", "Public"].map { home + "/" + $0 }
        let cacheRoots = [caches] + [".npm", ".gradle", ".cache", ".yarn"].map { home + "/" + $0 }
        let ai = [home + "/.claude", home + "/.codex"], apps = ["/Applications", home + "/Applications"]
        let taken = Set(own + cacheRoots + ai + apps + [library, home + "/.Trash"])
        var parts = [
            part("own", Words("내 파일", "My files"), Words("바탕화면, 문서, 다운로드, 동영상, 사진", "Desktop, Documents, Downloads, Movies, Pictures"), own),
            part("work", Words("작업 폴더", "Projects"), Words("프로젝트와 연구 자료, 개발 도구", "Code, research and developer tools"), children(home).filter { !taken.contains($0) } + ["/opt", "/usr/local"]),
            part("appdata", Words("앱 데이터", "App data"), Words("앱이 저장한 내용. Docker와 캐시는 따로 셉니다", "What apps saved. Docker and caches are counted apart"), [library], minus: [caches, docker]),
            part("apps", Words("앱", "Apps"), Words("설치한 프로그램", "Installed programs"), apps),
            part("docker", Words("Docker", "Docker"), Words("컨테이너와 데이터베이스", "Containers and databases"), [docker], open: false),
            part("caches", Words("캐시", "Caches"), Words("앱과 개발 도구가 다시 만들 수 있는 사본", "Copies apps and tools can make again"), cacheRoots),
            part("temp", Words("임시 파일", "Temporary files"), Words("작업 중에 잠깐 쓰는 자리", "Used for a while during work"), ["/private/tmp", folders], open: false),
            part("ai", Words("AI 대화 기록", "AI transcripts"), Words("Claude와 Codex", "Claude and Codex"), ai, open: false),
            part("trash", Words("휴지통", "Trash"), trashNote, [home + "/.Trash"], open: false),
        ]
        let data = min(used, data ?? used)
        let systemHere = system.reduce(0) { $0 + size($1) } - size(folders)
        let mine = parts.reduce(0) { $0 + $1.bytes }
        let swap = min(swap, used - data)  // on a volume of its own, next to the one with the home folder
        parts.append(DiskPart(id: "swap", name: Words("스왑", "Swap"), note: Words("메모리가 모자라 디스크를 대신 쓰는 양. 재시동하면 줄어듭니다", "Disk used in place of memory. Shrinks after a restart"), bytes: swap))
        parts.append(DiskPart(id: "macos", name: Words("macOS"), note: Words("시스템과 업데이트 준비 파일", "The system and prepared updates"), bytes: used - data - swap + systemHere))
        parts = parts.filter { $0.bytes > 0 }.sorted { $0.bytes > $1.bytes }
        let rest = data - mine - systemHere
        if rest > 500_000_000 { parts.append(DiskPart(id: unseen, name: Words("재지 않은 곳", "Not measured"), note: Words("권한이 없거나, 비밀번호와 메시지처럼 일부러 열지 않는 곳", "Shut by macOS, or never opened on purpose: passwords, messages, mail"), bytes: rest)) }
        return parts
    }
    public static let unseen = "unseen"
}

public enum Scanner {
    /// `full`: also the places macOS would ask about without Full Disk Access
    public static func walker(home: String = CrewPaths.home, full: Bool = true, system: [String] = ["/Applications", "/opt", "/usr/local", "/private/tmp"] + Catalog.system) -> TreeWalker {
        TreeWalker(roots: [home] + system, interest: Catalog.interest(home: home), skip: Privacy.paths(home: home).union(full ? [] : Privacy.asked.map { home + "/" + $0 }))
    }
    /// Only the places of caches: the first list is there within seconds while the rest is measured
    public static func quick(home: String = CrewPaths.home) -> TreeWalker {
        let places = ([home + "/Library/Caches"] + Catalog.interest(home: home).filter { !$0.hasPrefix(home + "/orca/") && !$0.hasPrefix(home + "/Library/Group Containers/") }).filter { FileManager.default.fileExists(atPath: $0) }.sorted()
        // One below another would be counted twice
        let roots = places.reduce(into: [String]()) { found, p in if !found.contains(where: { p == $0 || p.hasPrefix($0 + "/") }) { found.append(p) } }
        return TreeWalker(roots: roots, interest: Set(places), skip: Privacy.paths(home: home).union(Privacy.asked.map { home + "/" + $0 }))
    }
    public static func report(_ walker: TreeWalker, _ around: Surroundings, kept: Set<String>) -> DiskReport {
        let start = Date()
        let out = walker.run()
        let v = Volume.now()
        return DiskReport(at: Date(), seconds: Date().timeIntervalSince(start), total: v.total, free: v.free, items: Catalog.items(out, around, kept: kept),
                          parts: Catalog.parts(out, used: v.total - v.free, data: Volume.used(), swap: Swap.now().bytes), denied: out.shut.filter { $0.hasPrefix(CrewPaths.home + "/") }.count)
    }
}
