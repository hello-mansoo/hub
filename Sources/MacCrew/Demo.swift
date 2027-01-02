import CrewKit
import Foundation
import MacCrewCore

/// A made-up Mac for pictures and for trying the screens. It reads and deletes nothing.
@MainActor enum Demo {
    static func gb(_ n: Double) -> Int64 { Int64(n * 1e9) }

    static func fill(_ m: Model) {
        func rule(_ id: String, _ size: Double) -> DiskItem {
            let r = CacheRule.all.first { $0.id == id }!
            return DiskItem(id: id, tier: r.pinned ? .keep : .safe, title: r.title, why: r.why, after: r.after, bytes: gb(size), places: ["/demo"], action: .remove([]), closeFirst: r.close)
        }
        func file(_ name: String, _ place: Words, _ size: Double, days: Double) -> DiskItem {
            DiskItem(id: name, tier: .review, title: Words(name), why: place, after: Catalog.toTrash, bytes: gb(size), places: ["/demo"], action: .trash([]), changed: Date(timeIntervalSinceNow: -days * 86400), ticked: false)
        }
        var modules = DiskItem(id: "idle-modules", tier: .safe, title: Words("오래 안 쓴 프로젝트의 node_modules", "node_modules of idle projects"), why: Words("한 달 넘게 손대지 않은 프로젝트 8개. 코드와 잠금 파일은 그대로 둡니다", "8 projects untouched for a month. Code and lock files stay"),
                               after: Words("다시 쓸 때 npm install을 한 번 합니다", "Run npm install once when you come back"), bytes: gb(14.2), places: ["/demo"], action: .remove([]))
        modules.pieces = [("shop-admin", 3.4, 14.0), ("weather-app", 2.6, 9), ("portfolio-2024", 2.2, 22), ("chat-prototype", 1.9, 5), ("landing-page", 1.5, 3), ("game-of-life", 1.2, 31), ("todo-tutorial", 0.8, 27), ("blog-theme", 0.6, 7)]
            .map { Piece(name: $0.0, place: "~/work", paths: ["/demo/" + $0.0], bytes: gb($0.1), changed: Date(timeIntervalSinceNow: -$0.2 * 30.4 * 86400)) }
        let docker = DiskItem(id: "docker-build", tier: .safe, title: Words("Docker 빌드 캐시", "Docker build cache"), why: Words("이미지를 만들며 남은 중간 단계", "Steps left over from building images"), after: Words("다음 빌드가 한 번 느려집니다", "The next build is slower once"), bytes: gb(3.1), places: [], action: .dockerBuildCache)
        let items = [modules, rule("chrome", 5.8), docker, rule("gradle", 2.7), rule("editors", 1.9), rule("xcode", 1.2), rule("packages", 0.7), rule("npm", 1.1), rule("pip", 0.4),
                     file("summer-photos.zip", Words("다운로드", "Downloads"), 4.2, days: 210), file("conference-talk.mov", Words("바탕화면 › 영상", "Desktop › Video"), 3.6, days: 800), file("screen-recording.mov", Words("동영상", "Movies"), 1.8, days: 95)]
        func part(_ id: String, _ ko: String, _ en: String, _ size: Double) -> DiskPart { DiskPart(id: id, name: Words(ko, en), note: Words(""), bytes: gb(size)) }
        m.report = DiskReport(at: Date(), seconds: 41, total: gb(494), free: gb(38.4), items: items,
                              parts: [part("own", "내 파일", "My files", 131), part("work", "작업 폴더", "Projects", 96), part("macos", "macOS", "macOS", 69.8), part("swap", "스왑", "Swap", 3.2), part("appdata", "앱 데이터", "App data", 52), part("apps", "앱", "Apps", 37), part("docker", "Docker", "Docker", 28), part("caches", "캐시", "Caches", 21), part("unseen", "재지 않은 곳", "Not measured", 17.6)], denied: 0)
        m.ticked = Set(items.filter(\.ticked).map(\.id))
        m.access = true
        m.swap = Swap(bytes: gb(3.2), used: gb(2.1))
        m.power.batteryPercent = 82
        m.power.onBattery = true
        func use(_ name: String, _ now: Double, hours: Double, days: Double, system: Bool = false) -> ProgramUse {
            var u = ProgramUse(name: name, path: (system ? "/System/" : "/Applications/") + name + (system ? "" : ".app"), pids: [1], cpu: hours * 3600, age: days * 86400, mine: !system); u.now = now; return u
        }
        m.uses = [use("WindowServer", 0.21, hours: 20, days: 8, system: true), use("Video Call", 0.17, hours: 3.1, days: 2), use("Browser", 0.12, hours: 6.4, days: 8), use("Code Editor", 0.06, hours: 4.2, days: 8), use("Music", 0.02, hours: 1.1, days: 8)]
        m.banks = [("touchen", 3.9), ("nprotect", 0.9), ("delfino", 0.3)].map { id, hours in BankState(program: BankProgram.all.first { $0.id == id }!, pids: [1], cpu: hours * 3600, age: 8 * 86400, atStart: true) }
        m.usesAt = Date()
        m.barApps = [BarApp(id: "a", name: "Window Tiler", url: URL(fileURLWithPath: "/demo"), running: true), BarApp(id: "b", name: "Clipboard Shelf", url: URL(fileURLWithPath: "/demo"), running: false)]
        m.tools = [Tool(id: "backup", name: "Photo backup", summary: t("사진을 외장 디스크로 복사", "Copies photos to the external disk"), icon: "externaldrive", start: ["/demo"], stop: ["/demo"], status: ["/demo"])]
        m.toolOn = ["backup": true]
        var job = Job(label: "com.example.nightly-report", plist: "/demo", program: "", when: t("매일 02:00", "daily 02:00"), log: nil, mine: true); job.loaded = true; job.lastExit = 0
        m.jobs = [job]
    }

    static func clean(_ m: Model, _ items: [DiskItem]) {
        m.cleaning = items[0].title
        Task {
            try? await Task.sleep(for: .seconds(1.2))
            finish(m, items)
        }
    }
    static func finish(_ m: Model, _ items: [DiskItem]) {
        guard let r = m.report else { return }
        let bytes = items.reduce(0) { $0 + $1.bytes }
        m.cleaning = nil
        m.report!.items.removeAll { i in items.contains { $0.id == i.id } }
        m.report!.free += bytes
        m.outcome = CleanSummary(at: Date(), results: items.map { CleanResult(id: $0.id, title: $0.title, ok: true, message: Words("지웠습니다", "Deleted")) }, freeBefore: r.free, freeAfter: r.free + bytes)
        m.changed()
    }
}
