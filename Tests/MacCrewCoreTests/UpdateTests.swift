import CrewKit
import Foundation
import Security
import Testing
@testable import MacCrewCore

@Suite struct UpdateTests {
    init() { _ = asMacCrew }

    /// The foundation is crewkit's, the identity stays MacCrew's: a changed name here would lose the settings, the log and the way to a new version of everybody who has the app
    @Test func crewkitKnowsThisAsMacCrew() {
        #expect(Crew.app.name == "MacCrew" && Crew.app.id == "com.mansoo.hub" && Crew.app.version == Shared.version)
        #expect(CrewPaths.support.path == NSHomeDirectory() + "/Library/Application Support/MacCrew")
        #expect(Updates.changes("1.2.3") == "https://github.com/hello-mansoo/maccrew/releases/tag/v1.2.3")
        #expect(Problems.about.hasPrefix("MacCrew \(Shared.version) · macOS "))
    }
    @Test func nothingHereTalksToAServer() { let there = NSClassFromString("CrewKit.Station") != nil; #expect(!there, "traits: [] is missing in Package.swift") }
    @Test func onlyAHigherNumberIsNewer() {
        #expect(Updates.newer("1.10.0", than: "1.9.9")); #expect(Updates.newer("2.0.0", than: "1.99.99"))
        for v in ["1.4.0", "1.3.9", "0.9.9", "1.5", "v1.5.0", "1.5.0/../..", "", "1.5.0-beta", "-1.5.0"] { #expect(!Updates.newer(v, than: "1.4.0"), "\(v)") }
    }
    @Test func itLooksOnceAnHour() {
        let t = Date(timeIntervalSince1970: 1_800_000_000)
        #expect(!Updates.soon(since: nil, now: t)); #expect(Updates.soon(since: t, now: t)); #expect(Updates.soon(since: t, now: t + 3000)); #expect(!Updates.soon(since: t, now: t + 3595))
        #expect(!Updates.soon(since: t + 86400, now: t), "the clock of the Mac was set back")
    }
    /// What scripts/try-update.sh does with two whole MacCrews, here with a tiny app
    @Test func anAppOfSomebodyElseIsRefused() throws {
        func rule(_ s: String) -> SecRequirement { var r: SecRequirement?; SecRequirementCreateWithString(s as CFString, [], &r); return r! }
        let f = FileManager.default, app = f.temporaryDirectory.path + "/MacCrew-test-\(UUID().uuidString).app", ours = rule("identifier \"com.example.tiny\""); defer { try? f.removeItem(atPath: app) }
        try f.createDirectory(atPath: app + "/Contents/MacOS", withIntermediateDirectories: true); try f.createDirectory(atPath: app + "/Contents/Resources", withIntermediateDirectories: true)
        try f.copyItem(atPath: "/usr/bin/true", toPath: app + "/Contents/MacOS/Tiny")
        NSDictionary(dictionary: ["CFBundleIdentifier": "com.example.tiny", "CFBundleExecutable": "Tiny", "CFBundlePackageType": "APPL", "CFBundleShortVersionString": "1.5.0"]).write(toFile: app + "/Contents/Info.plist", atomically: true)
        #expect(Shell.run("/usr/bin/codesign", ["--force", "--sign", "-", app]).ok)
        try Updates.check(app, "1.5.0", like: ours)
        #expect(throws: Updates.Problem.self, "another version") { try Updates.check(app, "1.6.0", like: ours) }
        #expect(throws: Updates.Problem.self, "another signature") { try Updates.check(app, "1.5.0", like: rule("identifier \"com.mansoo.hub\"")) }
        #expect(throws: Updates.Problem.self, "nothing to compare with") { try Updates.check(app, "1.5.0", like: nil) }
        #expect(throws: Updates.Problem.self, "no app") { try Updates.check("/nowhere.app", "1.5.0", like: ours) }
        try "x".write(toFile: app + "/Contents/Resources/added.txt", atomically: true, encoding: .utf8)
        #expect(throws: Updates.Problem.self, "changed after it was signed") { try Updates.check(app, "1.5.0", like: ours) }
    }
}
