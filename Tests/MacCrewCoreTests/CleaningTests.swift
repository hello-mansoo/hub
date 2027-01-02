import CrewKit
import Foundation
import Testing
@testable import MacCrewCore

@Suite struct DeleteRulesTests {
    @Test func allowsOnlyPlacesThatComeBack() {
        let r = DeleteRules(home: "/Users/x", scratch: "/private/tmp/claude-501")
        let yes = ["/Users/x/Library/Caches/pip", "/Users/x/Library/Caches/JetBrains/IntelliJIdea2023.2/index", "/Users/x/Library/Caches/Google/Chrome", "/Users/x/.npm/_cacache", "/Users/x/Library/Application Support/Notion/Code Cache",
                   "/Users/x/.Trash/old.zip", "/Users/x/work/app/node_modules", "/private/tmp/claude-501/s/12/scratchpad/w/node_modules", "/Users/x/.gradle/caches"]
        let no = ["/", "", "relative", "/Users/x", "/Users/x/Library", "/Users/x/Library/Caches", "/Users/x/Desktop/a.mov", "/Users/x/.Trash", "/Users/x/Library/Caches/../Mail", "/Users/x/Library/Caches//a",
                  "/Users/x/Library/Application Support/Notion", "/Users/x/Library/Application Support/Notion/notion.db", "/Users/x/Library/Application Support/a/b/Cache", "/Users/x/.npm", "/Users/x/.gradle", "/Users/x/.gradle/gradle.properties",
                  "/Users/x/Library/Caches/JetBrains/IntelliJIdea2023.2/LocalHistory", "/Users/x/Library/Caches/JetBrains/IntelliJIdea2023.2/caches", "/Users/x/Library/Caches/JetBrains/IntelliJIdea2023.2", "/Users/x/Library/Caches/JetBrains", "/Users/x/Library/Caches/Google", "/Users/x/Library/Caches/Google/AndroidStudio2023.1/caches", "/Users/x/.nvm/versions/node/lib/node_modules", "/Users/x/Library/thing/node_modules", "/Users/x/node_modules", "/Users/y/work/app/node_modules",
                  "/private/tmp/claude-501/s/12", "/private/tmp/claude-501/s/12/scratchpad", "/private/tmp/claude-501-evil/s/1/node_modules", "/Users/x/orca/research-data/x", "/usr/local/lib/node_modules"]
        for p in yes { #expect(r.refusal(p) == nil, "\(p)") }
        for p in no { #expect(r.refusal(p) != nil, "\(p)") }
    }

    @Test func refusesLinksAtTheEndAndOnTheWay() throws {
        let h = FakeHome(), fm = FileManager.default, r = DeleteRules(home: h.home, scratch: h.scratch)
        h.file("Documents/precious/Cache/x")
        try fm.createDirectory(atPath: h.home + "/Library/Caches", withIntermediateDirectories: true)
        try fm.createSymbolicLink(atPath: h.home + "/Library/Caches/link", withDestinationPath: h.home + "/Documents/precious")
        #expect(r.refusal(h.home + "/Library/Caches/link") != nil)
        #expect(r.refusal(h.home + "/Library/Caches/link/Cache") != nil)
    }
}

@Suite struct CleanerTests {
    func cleaner(_ h: FakeHome, running: Set<String> = [], busy: Set<String>? = [], trash: @escaping (URL) throws -> Void = { _ in Issue.record("nothing should go to the Trash") }) -> Cleaner {
        Cleaner(rules: DeleteRules(home: h.home, scratch: h.home + "/tmp-claude"), running: { running }, busyPaths: { busy }, trash: trash, log: nil)
    }
    func item(_ paths: [String], tier: Tier = .safe, close: [String] = []) -> DiskItem {
        DiskItem(id: "t", tier: tier, title: Words("t"), why: Words(""), bytes: 1, places: paths, action: .remove(paths), closeFirst: close)
    }

    @Test func deletesACacheAndNothingElse() {
        let h = FakeHome()
        h.file("Library/Caches/pip/a"); h.file("Library/Caches/other/b"); h.file("Desktop/c")
        #expect(cleaner(h).clean([item([h.home + "/Library/Caches/pip"])]).results[0].ok)
        #expect(!h.exists("Library/Caches/pip") && h.exists("Library/Caches/other/b") && h.exists("Desktop/c"))
    }
    @Test func waitsForTheAppToClose() {
        let h = FakeHome(); h.file("Library/Caches/Google/Chrome/a")
        #expect(!cleaner(h, running: ["com.google.Chrome"]).clean([item([h.home + "/Library/Caches/Google/Chrome"], close: ["com.google.Chrome"])]).results[0].ok)
        #expect(h.exists("Library/Caches/Google/Chrome/a"))
    }
    @Test func leavesAFolderSomebodyWorksIn() {
        let h = FakeHome(); h.file("web/node_modules/a"); h.file("web/package.json", daysOld: 60); h.file("web/package-lock.json", daysOld: 60)
        let modules = item([h.home + "/web/node_modules"])
        // A terminal or a server in the project counts, not only one inside node_modules
        for busy in ["/web/node_modules/a", "/web", "/web/src"] { #expect(!cleaner(h, busy: [h.home + busy]).clean([modules]).results[0].ok) }
        #expect(h.exists("web/node_modules/a"))
        #expect(cleaner(h).clean([modules]).results[0].ok && !h.exists("web/node_modules"))
    }
    @Test func leavesAProjectSomebodyCameBackTo() {
        let h = FakeHome(); h.file("web/node_modules/a"); h.file("web/package-lock.json", daysOld: 60); h.file("web/package.json", daysOld: 0)
        #expect(!cleaner(h).clean([item([h.home + "/web/node_modules"])]).results[0].ok)
        #expect(h.exists("web/node_modules/a"))
    }
    @Test func deletesNothingWhenItCannotSeeWhatIsInUse() {
        let h = FakeHome(); h.file("Library/Caches/pip/a"); let movie = h.file("Movies/a.mov")
        let i = DiskItem(id: "f", tier: .review, title: Words("a"), why: Words(""), bytes: 1, places: [movie], action: .trash([movie]))
        #expect(cleaner(h, busy: nil).clean([item([h.home + "/Library/Caches/pip"]), i]).results.allSatisfy { !$0.ok })
        #expect(h.exists("Library/Caches/pip/a") && h.exists("Movies/a.mov"))
        #expect(Usage.openFolders()?.isEmpty == false)
    }
    @Test func spotlightReadingAFileIsNotWork() {
        let out = "p10\ncmdworker_shared\nftxt\nn/home/a/node_modules/x.js\np11\ncnode\nfcwd\nn/home/b\nftxt\nn/usr/local/bin/node\np12\ncmdworker\nfcwd\nn/\np13\nczsh\nfcwd\nn/home/c\n"
        #expect(Usage.folders(in: out) == ["/home/b", "/usr/local/bin/node", "/home/c"])
    }
    @Test func trashesOnlyAPersonsOwnFiles() {
        let r = DeleteRules(home: "/Users/x", scratch: "/private/tmp/claude-501")
        for p in ["/Users/x/Movies/a.mov", "/Users/x/Desktop/trip/day1", "/private/tmp/claude-501/s/12"] { #expect(r.trashRefusal(p) == nil, "\(p)") }
        for p in ["/", "/Users/x", "/Users/x/Movies", "/Users/x/Library/Mail", "/Users/x/.ssh/id", "/Users/x/work/app", "/Applications/A.app", "/Users/x/Pictures/Photos Library.photoslibrary", "/Users/x/Pictures/Photos Library.photoslibrary/originals/1.heic",
                  "/Users/x/Documents/../Library/Mail", "/Users/y/Movies/a.mov", "/private/tmp/claude-501/s", "/private/tmp/other"] { #expect(r.trashRefusal(p) != nil, "\(p)") }
    }
    @Test func neverDeletesAPersonalFileEvenIfAskedTo() {
        let h = FakeHome(); h.file("Desktop/movie.mov"); h.file("Library/Caches/x/a")
        #expect(!cleaner(h).clean([item([h.home + "/Desktop/movie.mov"])]).results[0].ok)
        #expect(!cleaner(h).clean([item([h.home + "/Library/Caches/x"], tier: .review)]).results[0].ok)
        #expect(!cleaner(h).clean([item([h.home + "/Library/Caches/x"], tier: .keep)]).results[0].ok)
        #expect(h.exists("Desktop/movie.mov") && h.exists("Library/Caches/x/a"))
    }
    @Test func movesAPersonalFileToTheTrash() {
        let h = FakeHome(), path = h.file("Movies/a.mov")
        var moved: [String] = []
        let i = DiskItem(id: "f", tier: .review, title: Words("a"), why: Words(""), bytes: 1, places: [path], action: .trash([path]))
        #expect(cleaner(h, trash: { moved.append($0.path) }).clean([i]).results[0].ok)
        #expect(moved == [path])
    }
}

@Suite struct CatalogTests {
    @Test func sortsAMacIntoWhatMayGoAndWhatStays() {
        let h = FakeHome(), mb = 1024
        h.file("Library/Caches/Google/Chrome/a", kb: 60 * mb)
        h.file("Library/Caches/JetBrains/IntelliJIdea2023.2/index/a", kb: 40 * mb); h.file("Library/Caches/JetBrains/IntelliJIdea2023.2/LocalHistory/h", kb: 30 * mb); h.file("Library/Caches/JetBrains/IntelliJIdea2023.2/caches/c", kb: 30 * mb)
        h.file("Library/Caches/ms-playwright/chromium-1208/a", kb: 30 * mb); h.file("Library/Caches/ms-playwright/chromium-1243/a", kb: 30 * mb)
        // Profiles in which somebody is signed in lie in the same folder
        for p in ["mcp-chrome-1a2b3c4", "mcp-chrome-1234567"] { h.file("Library/Caches/ms-playwright/\(p)/a", kb: 30 * mb); #expect(DeleteRules(home: h.home).refusal(h.home + "/Library/Caches/ms-playwright/" + p) != nil) }
        #expect(DeleteRules(home: h.home).refusal(h.home + "/Library/Caches/ms-playwright") != nil)
        h.file(".npm/_cacache/a", kb: 30 * mb)
        h.file("tmp-claude/s/100/scratchpad/w/node_modules/a", kb: 50 * mb, daysOld: 3); h.file("tmp-claude/s/100/scratchpad/film.mov", kb: 110 * mb, daysOld: 3)
        h.file("tmp-claude/s/200/scratchpad/w/node_modules/a", kb: 120 * mb)
        for (name, old) in [("old-app", 60.0), ("new-app", 1.0)] {
            h.file("\(name)/package.json", daysOld: old); h.file("\(name)/package-lock.json", daysOld: old); h.file("\(name)/node_modules/m/a", kb: 60 * mb, daysOld: 400)
        }
        h.file("no-lock/package.json", daysOld: 90); h.file("no-lock/node_modules/a", kb: 60 * mb, daysOld: 400)
        let w = TreeWalker(roots: [h.home], interest: Catalog.interest(home: h.home)).run()
        let items = Catalog.items(w, h.around())
        func of(_ id: String) -> DiskItem? { items.first { $0.id == id } }

        #expect(of("chrome")?.tier == .safe && of("chrome")?.closeFirst == ["com.google.Chrome"])
        #expect(of("editors")?.action == .remove([h.home + "/Library/Caches/JetBrains/IntelliJIdea2023.2/index"]))
        #expect(of("playwright")?.action == .remove([h.home + "/Library/Caches/ms-playwright/chromium-1208"]))
        #expect(of("npm")?.tier == .keep)  // the owner asked to leave it
        #expect(Catalog.items(w, h.around(), kept: []).first { $0.id == "npm" }?.tier == .safe)
        #expect(of("scratch-builds")?.action == .remove([h.home + "/tmp-claude/s/100/scratchpad/w/node_modules"]))
        #expect(of("scratch:100")?.tier == .review && of("scratch:100")?.busy == nil && of("scratch:100")!.bytes < 130_000_000)
        #expect(of("scratch:200")?.busy != nil)
        #expect(of("idle-modules")?.action == .remove([h.home + "/old-app/node_modules"]))
        // Whatever is offered for deletion must also pass the last check
        let rules = DeleteRules(home: h.home, scratch: h.home + "/tmp-claude")
        for i in items {
            if case .remove(let paths) = i.action { for p in paths { #expect(rules.refusal(p) == nil, "\(p)") } }
            if case .trash(let paths) = i.action { for p in paths { #expect(rules.trashRefusal(p) == nil, "\(p)") } }
            // The list a person opens shows everything that would go, and nothing else
            if !i.pieces.isEmpty, case .remove(let paths) = i.action { #expect(i.pieces.flatMap(\.paths).sorted() == paths.sorted(), "\(i.id)") }
        }
    }

    @Test func showsWhichProjectsAndLeavesOutTheOnesToKeep() throws {
        let h = FakeHome(), mb = 1024
        for (name, kb) in [("web", 50 * mb), ("study/shop", 30 * mb)] {
            h.file("\(name)/package.json", daysOld: 90); h.file("\(name)/yarn.lock", daysOld: 90); h.file("\(name)/node_modules/a", kb: kb, daysOld: 400)
        }
        h.file("web/.next/a", kb: 5 * mb, daysOld: 400)
        let item = try #require(Catalog.items(h.walk(), h.around()).first { $0.id == "idle-modules" })
        #expect(item.pieces.map(\.name) == ["web", "shop"])
        #expect(item.pieces.map(\.place) == ["~", "~/study"] && item.pieces[0].paths.count == 2)
        #expect(item.pieces.allSatisfy { abs($0.changed!.timeIntervalSinceNow + 90 * 86400) < 600 })
        #expect(item.pieces.reduce(0) { $0 + $1.bytes } == item.bytes)
        #expect(item.without([]) == item && item.without(Set(item.pieces.map(\.id))) == nil)
        let less = try #require(item.without([item.pieces[0].id]))
        #expect(less.action == .remove([h.home + "/study/shop/node_modules"]) && less.bytes == item.pieces[1].bytes)
        #expect(Cleaner(rules: DeleteRules(home: h.home, scratch: h.home + "/tmp-claude"), running: { [] }, busyPaths: { [] }, log: nil).clean([less]).results[0].ok)
        #expect(h.exists("web/node_modules/a") && h.exists("web/.next/a") && !h.exists("study/shop/node_modules"))
        // A project left out stays left out when a part of it is gone
        let kept: Set = [item.pieces[0].id]
        try FileManager.default.removeItem(atPath: h.home + "/web/.next")
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -90 * 86400)], ofItemAtPath: h.home + "/web/package.json")
        let again = try #require(Catalog.items(h.walk(), h.around()).first { $0.id == "idle-modules" })
        #expect(again.pieces.count == 1 && again.without(kept) == nil)
    }

    /// An app's downloaded updates are known; the rest of an unknown app's cache is for a person to decide
    @Test func ticksOnlyWhatItKnows() throws {
        let h = FakeHome(), mb = 1024
        h.file("Library/Caches/com.example.chat/org.sparkle-project.Sparkle/PersistentDownloads/a.zip", kb: 60 * mb); h.file("Library/Caches/com.example.chat/media/b", kb: 110 * mb)
        h.file("Library/Caches/notes-updater/pending/a.zip", kb: 60 * mb); h.file("Library/Caches/com.example.notes.ShipIt/a", kb: 60 * mb)
        let items = Catalog.items(h.walk(), h.around())
        let update = try #require(items.first { $0.id == "update:com.example.chat" }), cache = try #require(items.first { $0.id == "cache:com.example.chat" })
        #expect(update.ticked && update.action == .remove([h.home + "/Library/Caches/com.example.chat/org.sparkle-project.Sparkle"]) && update.closeFirst == ["com.example.chat"])
        #expect(!cache.ticked && cache.action == .remove([h.home + "/Library/Caches/com.example.chat/media"]))
        #expect(Set(items.filter { $0.id.hasPrefix("update:") }.map(\.id)).count == 3 && items.filter { $0.id.hasPrefix("cache:") }.count == 1)
    }

    @Test func readsTheSwapOfThisMac() {
        let s = Swap.now()
        #expect(s.bytes >= 0 && s.used >= 0 && s.used <= s.bytes)
    }

    /// A rule whose path the last check refuses would offer something that can never be deleted
    @Test func everyCacheRuleMayDeleteWhatItNames() {
        let rules = DeleteRules(home: "/Users/x", scratch: "/private/tmp/claude-501")
        for r in CacheRule.all { for p in r.paths { #expect(rules.refusal("/Users/x/" + p.replacingOccurrences(of: "*", with: "1")) == nil, "\(r.id): \(p)") } }
        #expect(Set(CacheRule.all.map(\.id)).count == CacheRule.all.count)
    }

    @Test func withoutThePermissionItStaysOutOfPlacesMacOSAsksAbout() {
        let h = FakeHome()
        for p in Privacy.asked { h.file(p + "/a", kb: 64) }
        h.file("Library/Caches/pip/a", kb: 64)
        #expect(Scanner.walker(home: h.home, full: false, system: []).run().sizes[h.home]!.files == 1)
        #expect(Scanner.walker(home: h.home, full: true, system: []).run().sizes[h.home]!.files == Privacy.asked.count + 1)
    }

    /// Made-up sizes: writing gigabytes for a test would take a while
    @Test func offersTheInnermostLargeFolderAndNeverAWholeTopic() {
        var w = TreeWalker.Output(), s = Surroundings(); s.home = "/Users/x"
        func size(_ p: String, _ gb: Double) { var t = TreeWalker.Totals(); t.bytes = Int64(gb * 1e9); t.files = 9; w.sizes["/Users/x/" + p] = t }
        size("Desktop", 40); size("Desktop/life", 30); size("Desktop/life/photos", 12); size("Desktop/life/papers", 0.4); size("Desktop/films", 9); size("Library/thing", 20); size("work/big", 20); size("orca/research-archives/study/2026-01-01", 5)
        w.bigFiles = [.init(path: "/Users/x/Desktop/films/a.mov", bytes: 8_500_000_000, modified: 0)]
        let ids = Set(Catalog.review(w, s).map(\.id))
        #expect(ids == ["folder:/Users/x/Desktop/life/photos", "file:/Users/x/Desktop/films/a.mov", "research:/Users/x/orca/research-archives/study/2026-01-01"])
    }

    @Test func theQuickLookFindsTheSameCaches() {
        let h = FakeHome(), mb = 1024
        h.file("Library/Caches/Google/Chrome/a", kb: 60 * mb); h.file("Library/Caches/ms-playwright/chromium-1/a", kb: 30 * mb); h.file("Library/Caches/ms-playwright/chromium-2/a", kb: 30 * mb)
        h.file("Library/Application Support/Notes App/Code Cache/a", kb: 60 * mb); h.file(".gradle/caches/a", kb: 30 * mb)
        func safe(_ w: TreeWalker) -> [String: Int64] { Dictionary(uniqueKeysWithValues: Catalog.items(w.run(), h.around()).filter { $0.tier == .safe }.map { ($0.id, $0.bytes) }) }
        let quick = safe(Scanner.quick(home: h.home))
        #expect(quick == safe(Scanner.walker(home: h.home, system: [])))
        #expect(quick.count >= 4, "\(quick)")
    }

    @Test func neverEntersAPrivatePlace() {
        let h = FakeHome()
        for p in Privacy.never { h.file(p + "/secret/file", kb: 64) }
        h.file("Documents/a", kb: 64)
        let w = Scanner.walker(home: h.home, system: []).run()
        #expect(w.sizes[h.home]!.files == 1)
        #expect(!w.sizes.keys.contains { path in Privacy.never.contains { path.hasPrefix(h.home + "/" + $0) } })
    }

    @Test func everySentenceHasBothLanguages() {
        for r in CacheRule.all { for s in [r.title, r.why, r.after] { #expect(!s.ko.isEmpty && !s.en.isEmpty && !s.en.contains { $0 >= "가" && $0 <= "힣" }) } }
    }

    @Test func theWorkInUseIsLeftAlone() {
        let h = FakeHome()
        h.file("tmp-claude/s/1/scratchpad/w/node_modules/a", kb: 120_000, daysOld: 5)
        let w = TreeWalker(roots: [h.home]).run()
        let s = h.around { $0.openFolders = [h.home + "/tmp-claude/s/1/scratchpad"] }
        #expect(!Catalog.items(w, s).contains { $0.id == "scratch-builds" })
        #expect(Catalog.items(w, s).first { $0.id == "scratch:1" }?.busy != nil)
    }

    @Test func thePartsAddUpToWhatIsUsed() {
        let h = FakeHome()
        h.file("Desktop/a", kb: 900); h.file("Library/Caches/b", kb: 700); h.file("Library/Mail/c", kb: 300); h.file("work/d", kb: 500); h.file(".claude/e", kb: 200)
        let w = h.walk()
        let parts = Catalog.parts(w, home: h.home, used: 3_000_000_000, data: 2_000_000_000, swap: 400_000_000)
        #expect(parts.reduce(0) { $0 + $1.bytes } == 3_000_000_000)
        #expect(parts.first { $0.id == "macos" }?.bytes == 600_000_000 && parts.first { $0.id == "swap" }?.bytes == 400_000_000)
        #expect(parts.last?.id == Catalog.unseen && parts.last!.bytes < 2_000_000_000)
        #expect(parts.first { $0.id == "appdata" }!.bytes < 400_000)
    }
}

/// What a person chose holds after the next look at the disk, and after a restart
@Suite struct ChoiceTests {
    func list(_ items: DiskItem...) -> DiskReport { DiskReport(at: Date(), seconds: 1, total: 1, free: 0, items: items, parts: [], denied: 0) }
    func row(_ id: String, ticked: Bool = true, _ action: Action = .remove(["/x"]), _ tier: Tier = .safe) -> DiskItem { DiskItem(id: id, tier: tier, title: Words(id), why: Words(""), bytes: 50_000_000, places: [], action: action, ticked: ticked) }

    @Test func aPinHoldsOnAResultThatIsOlder() {
        var r = list(row("temp"), row("npm", .remove(["/x"]), .keep), row("docker", ticked: false, .none, .keep), row("film", ticked: false, .trash(["/x"]), .review)); r.pin(["temp"])
        #expect(r.items.map(\.tier) == [.keep, .safe, .keep, .review] && r.ticks(before: nil, [], unticked: []) == ["npm"])
    }
    @Test func whatWasUntickedStaysUnticked() {
        let r = list(row("temp"), row("chrome"), row("trash", ticked: false))
        #expect(r.ticks(before: nil, [], unticked: ["temp"]) == ["chrome"])  // after a restart
        #expect(r.ticks(before: list(row("temp"), row("chrome")), ["temp"], unticked: []) == ["temp"])  // after another look at the disk
    }
    @Test func aTrashThatGotSomethingNewIsNotTicked() {
        let emptied = list(row("chrome")), again = list(row("chrome"), row("trash", ticked: false)), ticked: Set = ["chrome", "trash", "temp"]
        #expect(emptied.ticks(after: ticked, filled: false) == ["chrome"] && again.ticks(after: ticked, filled: true) == ["chrome"] && again.ticks(after: ticked, filled: false) == ["chrome", "trash"])
    }
    @Test func dockerOnAnotherComputerIsLeftAlone() {
        #expect(Docker.here(host: "", context: "default") && Docker.here(host: "unix:///var/run/docker.sock", context: "default") && Docker.here(host: "", context: "desktop-linux") && Docker.here(host: "", context: "colima-work"))
        #expect(!Docker.here(host: "tcp://10.0.0.5:2375", context: "default") && !Docker.here(host: "ssh://me@server", context: "colima") && !Docker.here(host: "", context: "server") && !Docker.here(host: "", context: ""))
    }
    /// A file edited in place changes no folder above it
    @Test func aProjectEditedDeepInsideIsNotIdle() throws {
        let h = FakeHome(), fm = FileManager.default
        for p in ["idle", "alive"] { h.file("work/\(p)/node_modules/a.js", kb: 60_000, daysOld: 90); for f in ["package.json", "package-lock.json", "src/a/b/page.js"] { h.file("work/\(p)/\(f)", daysOld: f.hasPrefix("src") && p == "alive" ? 0 : 90) } }
        for p in ["idle", "alive"] { for d in ["/src/a/b", "/src/a", "/src", ""] { try fm.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -90 * 86400)], ofItemAtPath: h.home + "/work/" + p + d) } }
        #expect(Catalog.items(h.walk(), h.around()).first { $0.id == "idle-modules" }?.action == .remove([h.home + "/work/idle/node_modules"]))
    }
    @Test func aCacheOfAnUnknownAppIsNotTicked() {
        let h = FakeHome(), support = "Library/Application Support/"
        h.file(support + "Chat/Cache/f", kb: 60_000); h.file(support + "Chat/Local State"); h.file(support + "Tool/Cache/f", kb: 60_000)
        let items = Catalog.items(h.walk(), h.around()); #expect(items.first { $0.id == "app:Chat" }?.ticked == true && items.first { $0.id == "app:Tool" }?.ticked == false)
    }
}

@Suite struct SettleTests {
    let MB: Int64 = 1_000_000
    func summary(_ ids: [String: Bool], free: Int64) -> CleanSummary { CleanSummary(at: Date(), results: ids.map { CleanResult(id: $0.key, title: Words(""), ok: $0.value, message: Words("")) }, freeBefore: 0, freeAfter: free) }

    /// Two idle projects and a cache on a made-up disk
    func made(_ h: FakeHome) -> DiskReport {
        for p in ["old", "older"] { h.file("work/\(p)/node_modules/a.js", kb: 60_000, daysOld: 50); h.file("work/\(p)/package.json", daysOld: 50); h.file("work/\(p)/package-lock.json", daysOld: 50) }
        h.file("Library/Caches/pip/x", kb: 70_000)
        let w = h.walk()
        return DiskReport(at: Date(), seconds: 1, total: 1000 * MB, free: 700 * MB, items: Catalog.items(w, h.around()), parts: Catalog.parts(w, home: h.home, used: 300 * MB), denied: 0)
    }
    func sum(_ r: DiskReport) -> Int64 { r.parts.reduce(0) { $0 + $1.bytes } }

    @Test func whatIsGoneLeavesTheListAndTheParts() throws {
        let h = FakeHome(); var r = made(h)
        let modules = try #require(r.items.first { $0.id == "idle-modules" }), pip = try #require(r.items.first { $0.id == "pip" })
        let work = try #require(r.parts.first { $0.id == "work" }?.bytes), caches = try #require(r.parts.first { $0.id == "caches" }?.bytes)
        // One project is left out by the person
        let asked = [try #require(modules.without([modules.pieces[0].id])), pip]
        for i in asked { for p in i.action.paths! { try FileManager.default.removeItem(atPath: p) } }
        r.settle(Gone.look(asked, summary(["idle-modules": true, "pip": true], free: 830 * MB)), free: 830 * MB)
        let rest = try #require(r.items.first { $0.id == "idle-modules" })
        #expect(rest.pieces == [modules.pieces[0]] && rest.action == .remove(modules.pieces[0].paths) && rest.bytes == modules.pieces[0].bytes)
        #expect(!r.items.contains { $0.id == "pip" } && r.free == 830 * MB)
        #expect(r.parts.first { $0.id == "work" }?.bytes == work - modules.pieces[1].bytes && (r.parts.first { $0.id == "caches" }?.bytes ?? 0) == caches - pip.bytes)
        #expect(sum(r) <= r.used)
        // The same as measuring again
        let again = Catalog.items(h.walk(), h.around()).first { $0.id == "idle-modules" }
        #expect(again?.bytes == rest.bytes && again?.action == rest.action)
    }
    @Test func whatCouldNotGoStays() throws {
        let h = FakeHome(); var r = made(h); let before = r
        let pip = try #require(r.items.first { $0.id == "pip" })
        #expect(Gone.look([pip], summary(["pip": false], free: 0)).isEmpty)
        // Half of it went: the rest is looked at, and only that
        try FileManager.default.removeItem(atPath: pip.action.paths![0] + "/x"); h.file("Library/Caches/pip/left", kb: 30_000)
        let gone = Gone.look([pip], summary(["pip": true], free: 740 * MB)); r.settle(gone, free: 740 * MB)
        #expect(try #require(r.items.first { $0.id == "pip" }).bytes == Gone.size(pip.action.paths![0]) && r.items.count == before.items.count)
        #expect(abs(Gone.size(pip.action.paths![0]) - 30_000 * 1024) < 200_000)
    }
    @Test func aResultMeasuredMeanwhileDoesNotBringItBack() throws {
        let h = FakeHome(); var early = made(h)
        let modules = try #require(early.items.first { $0.id == "idle-modules" })
        for p in modules.action.paths! { try FileManager.default.removeItem(atPath: p) }
        let gone = Gone.look([modules], summary(["idle-modules": true], free: 820 * MB))
        early.settle(gone, free: 820 * MB); #expect(!early.items.contains { $0.id == "idle-modules" })
        // Measured after the delete: nothing is subtracted a second time
        let w = h.walk(); var late = DiskReport(at: Date(), seconds: 1, total: 1000 * MB, free: 820 * MB, items: Catalog.items(w, h.around()), parts: Catalog.parts(w, home: h.home, used: 180 * MB), denied: 0)
        let same = late; late.settle(gone, free: 820 * MB); #expect(late == same)
    }
    @Test func whatIsThrownAwayIsInTheTrash() throws {
        let h = FakeHome(); let file = h.file("Movies/trip.mov", kb: 80_000); let w = h.walk()
        var r = DiskReport(at: Date(), seconds: 1, total: 1000 * MB, free: 700 * MB, items: [], parts: Catalog.parts(w, home: h.home, used: 300 * MB), denied: 0)
        let movie = DiskItem(id: file, tier: .review, title: Words("trip.mov"), why: Words(""), bytes: w.sizes[h.home + "/Movies"]!.bytes, places: [file], action: .trash([file]))
        r.items = [movie]
        try FileManager.default.createDirectory(atPath: h.home + "/.Trash", withIntermediateDirectories: true); try FileManager.default.moveItem(atPath: file, toPath: h.home + "/.Trash/trip.mov")
        let trash = try #require(Catalog.trash(home: h.home))
        r.settle(Gone.look([movie], summary([file: true], free: 700 * MB)), free: 700 * MB, trash: trash)
        #expect(r.items == [trash] && trash.bytes >= 80_000 * 1024 && r.parts.first { $0.id == "trash" }?.bytes == trash.bytes && !r.parts.contains { $0.id == "own" })
        r.settle(Gone.look([trash], summary(["trash": true], free: 700 * MB)), free: 700 * MB); #expect(r.items.count == 1)
        for p in trash.action.paths! { try FileManager.default.removeItem(atPath: p) }
        r.settle(Gone.look([trash], summary(["trash": true], free: 782 * MB)), free: 782 * MB); #expect(r.items.isEmpty && !r.parts.contains { $0.id == "trash" })
    }
    @Test func aResultOfAnOlderVersionCanBeRead() throws {
        let h = FakeHome(); let r = made(h); var old = try JSONSerialization.jsonObject(with: JSONEncoder().encode(r)) as! [String: Any]
        old["parts"] = (old["parts"] as! [[String: Any]]).map { var p = $0; p["roots"] = nil; return p }
        let read = try JSONDecoder().decode(DiskReport.self, from: JSONSerialization.data(withJSONObject: old))
        #expect(read.parts.allSatisfy { $0.roots == nil } && read.items == r.items)
    }
}
