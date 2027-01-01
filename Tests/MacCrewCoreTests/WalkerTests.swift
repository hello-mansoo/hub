import CrewKit
import Foundation
import Testing
@testable import MacCrewCore

@Suite struct WalkerTests {
    func du(_ p: String) -> Int64 { Int64(Shell.run("/usr/bin/du", ["-sk", p]).out.split(separator: "\t")[0])! * 1024 }

    @Test func agreesWithDuThroughLinksAndDepth() throws {
        let h = FakeHome()
        for i in 0..<300 { h.file("a/b\(i % 7)/c/d/e/f\(i)", kb: i % 40 + 1) }
        let original = h.file("links/one", kb: 500)
        try FileManager.default.linkItem(atPath: original, toPath: h.home + "/links/two")
        try FileManager.default.createSymbolicLink(atPath: h.home + "/links/away", withDestinationPath: "/System")
        for threads in [1, 3] {
            let out = h.walk(threads: threads)
            // du also counts the blocks of the folders themselves, which are zero on APFS
            #expect(out.sizes[h.home]!.bytes == du(h.home))
            #expect(out.sizes[h.home + "/links"]!.files == 2)  // one file under two names, and the symbolic link
        }
    }

    /// Threads that share one deep folder must find the same as one thread alone, every time
    @Test func manyThreadsFindTheSameAsOne() {
        let h = FakeHome(), deep = "a/b/c/d/e/f/g/h/i/j"
        for i in 0..<160 { h.file("\(deep)/p\(i % 40)/q\(i)/f", kb: i % 9 + 1) }
        for i in 0..<30 { h.file("\(deep)/app/node_modules/m\(i)/node_modules/n/f", kb: 3) }
        func walk(_ threads: Int) -> TreeWalker.Output { TreeWalker(roots: [h.home], interest: [h.home + "/" + deep, h.home + "/\(deep)/p3"], threads: threads).run() }
        let one = walk(1)
        #expect(one.generated.count == 1 && one.sizes[h.home + "/\(deep)/p3"] != nil)
        for _ in 0..<25 { let many = walk(6); #expect(many.sizes == one.sizes && many.generated == one.generated) }
    }

    @Test func namesTheOutermostGeneratedFolderOnly() {
        let h = FakeHome()
        h.file("p/q/r/s/app/node_modules/x/node_modules/y/i.js", kb: 8)
        h.file("web/node_modules/z/i.js", kb: 4)
        #expect(Set(h.walk().generated.keys) == [h.home + "/p/q/r/s/app/node_modules", h.home + "/web/node_modules"])
    }

    @Test func countsAFolderItCannotOpenInsteadOfHidingIt() throws {
        let h = FakeHome()
        h.file("shut/x", kb: 4)
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: h.home + "/shut")
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: h.home + "/shut") }
        #expect(h.walk().sizes[h.home]!.denied == 1)
    }

    @Test func findsBigFiles() {
        let h = FakeHome()
        h.file("Movies/long.mov", kb: 3000); h.file("Movies/short.mov", kb: 10)
        #expect(h.walk(big: 2_000_000).bigFiles.map(\.path) == [h.home + "/Movies/long.mov"])
    }
}
