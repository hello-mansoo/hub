import CrewKit
import Foundation
@testable import MacCrewCore

/// main.swift says which app this is before anything else. Here the tests say it, once for all of them.
let asMacCrew: Void = { Crew.app = Shared.crew }()

/// A made-up home folder. Nothing in these tests touches the real one.
final class FakeHome {
    let home: String
    init() {
        _ = asMacCrew; Words.english = false
        let base = FileManager.default.temporaryDirectory.appendingPathComponent("crew-test-\(UUID().uuidString)").path
        try! FileManager.default.createDirectory(atPath: base, withIntermediateDirectories: true)
        let real = realpath(base, nil)!; defer { free(real) }
        home = String(cString: real)
    }
    deinit { try? FileManager.default.removeItem(atPath: home) }
    var scratch: String { home + "-none" }

    @discardableResult func file(_ path: String, kb: Int = 1, daysOld: Double = 0) -> String {
        let p = home + "/" + path
        try! FileManager.default.createDirectory(atPath: (p as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: p, contents: Data(repeating: 7, count: kb * 1024))
        if daysOld > 0 { try! FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -daysOld * 86400)], ofItemAtPath: p) }
        return p
    }
    func exists(_ path: String) -> Bool { FileManager.default.fileExists(atPath: home + "/" + path) }
    func walk(threads: Int = 3, big: Int64 = 300_000_000) -> TreeWalker.Output {
        TreeWalker(roots: [home], interest: Catalog.interest(home: home), bigFileBytes: big, threads: threads).run()
    }
    func around(_ change: (inout Surroundings) -> Void = { _ in }) -> Surroundings {
        var s = Surroundings(); s.home = home; s.scratch = home + "/tmp-claude/s"; change(&s); return s
    }
}
