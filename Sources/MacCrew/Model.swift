import AppKit
import CrewKit
import CrewUI
import MacCrewCore
import ServiceManagement
import SwiftUI
import UserNotifications

/// A program that lives in the menu bar
struct BarApp: Identifiable, Equatable {
    var id: String, name: String, url: URL, running: Bool
}

@MainActor final class Model: ObservableObject {
    enum Page: String, CaseIterable { case home, disk, battery, awake, programs, settings }
    enum AwakeStep: Equatable { case idle, asking, failed(String) }

    @Published var page: Page = .home
    @Published var tier: Tier = .safe
    @Published var showParts = false
    // disk
    @Published var report: DiskReport?
    @Published var progress: Double?
    @Published var ticked: Set<String> = []
    @Published var kept: Set<String> { didSet { store.set(kept.sorted(), forKey: "kept") } }
    @Published var confirming = false { didSet { if confirming { asked = Date() } } }
    private var asked = Date.distantPast
    @Published var cleaning: Words?
    /// How many of the chosen things are done, for the line that says so
    @Published var cleanStep = 0
    @Published var cleanTotal = 0
    @Published var outcome: CleanSummary?
    @Published var access = DiskAccess.full()
    @Published var running: Set<String> = []
    // awake
    @Published var power = PowerState()
    @Published var awakeStep = AwakeStep.idle
    @Published var hours: Double { didSet { store.set(hours, forKey: "awakeHours"); if lidOn { LidAwake.change(options) }; if !demo { until = flagUntil() } } }
    @Published var floor: Int { didSet { store.set(floor, forKey: "awakeFloor"); if lidOn { LidAwake.change(options) } } }
    @Published var darkOnClose: Bool { didSet { store.set(darkOnClose, forKey: "darkOnClose") } }
    @Published var until: Date?
    @Published var screenOn = false
    @Published var awakeNote: String?
    // battery
    @Published var uses: [ProgramUse] = []
    @Published var banks: [BankState] = []
    @Published var usesAt: Date?
    @Published var lookingAtUse = false
    @Published var bankStep = AwakeStep.idle
    @Published var bankUntil: Date?
    /// Say so when a bank program that was turned off runs again
    @Published var bankWatch: Bool { didSet { store.set(bankWatch, forKey: "bankWatch"); if bankWatch { askToNotify() } } }
    /// Turned off here; running anyway means something started them
    private var banksOff: Set<String> { didSet { store.set(banksOff.sorted(), forKey: "banksOff") } }
    // programs
    @Published var jobs: [Job] = []
    @Published var tools: [Tool] = []
    @Published var toolOn: [String: Bool] = [:]
    @Published var toolProblems: [String] = []
    @Published var barApps: [BarApp] = []
    @Published var programNote: String?
    // settings
    @Published var showIcon: Bool { didSet { store.set(showIcon, forKey: "showIcon"); changed() } }
    @Published var showFree: Bool { didSet { store.set(showFree, forKey: "showFree"); changed() } }
    @Published var atLogin = false
    @Published var english: Bool { didSet { Words.english = english; store.set(english, forKey: "english"); refreshPrograms() } }
    @Published var checks: [Check] = []
    @Published var checking = false
    @Published var checkedSystem: String? { didSet { store.set(checkedSystem, forKey: "checkedSystem") } }

    // problems
    struct Trouble: Equatable { var topic: Words, text: String, crash = false }
    enum Reported { case opened, copied }
    @Published var trouble: Trouble?
    @Published var reported: Reported?

    // new versions
    enum UpdateStep: Equatable { case idle, looking, current, fetching, failed(String), updated }
    @Published var newest: String? { didSet { store.set(newest, forKey: "newest") } }
    @Published var updateStep = UpdateStep.idle
    @Published var tellNew: Bool { didSet { store.set(tellNew, forKey: "tellNew") } }

    /// Pieces of an item a person wants to keep, such as one project. Remembered, so that the next look leaves them alone too.
    @Published var leftOut: Set<String> { didSet { store.set(leftOut.sorted(), forKey: "leftOut") } }
    /// Rows a person unticked although their rule ticks them
    private var unticked: Set<String> { didSet { store.set(unticked.sorted(), forKey: "unticked") } }
    @Published var swap = Swap(bytes: 0, used: 0)
    /// Rows that show their pieces
    @Published var unfolded: Set<String> = []

    /// The menu bar icon follows
    var changed: () -> Void = {}
    /// Is a window or the panel open?
    var watched: () -> Bool = { false }
    let demo: Bool
    private let store: UserDefaults
    private let screen = ScreenAwake()
    private var walker: TreeWalker?
    private var events: PowerEvents?
    private var slow: Timer?
    private var lidWasClosed = false
    private var triedForNew: Date?
    private var reportFile: URL { CrewPaths.support.appendingPathComponent("report.json") }

    init(demo: Bool = false) {
        self.demo = demo
        store = demo ? UserDefaults(suiteName: "com.mansoo.hub.demo")! : .standard
        if demo { store.removePersistentDomain(forName: "com.mansoo.hub.demo") }
        kept = Set(store.stringArray(forKey: "kept") ?? Array(Catalog.keptAtFirst))
        leftOut = Set(store.stringArray(forKey: "leftOut") ?? [])
        unticked = Set(store.stringArray(forKey: "unticked") ?? [])
        hours = store.double(forKey: "awakeHours")
        floor = store.object(forKey: "awakeFloor") as? Int ?? 20
        darkOnClose = store.object(forKey: "darkOnClose") as? Bool ?? true
        showIcon = store.object(forKey: "showIcon") as? Bool ?? true
        showFree = store.object(forKey: "showFree") as? Bool ?? true
        if let e = store.object(forKey: "english") as? Bool { Words.english = e }
        english = Words.english
        checkedSystem = store.string(forKey: "checkedSystem")
        newest = store.string(forKey: "newest")
        tellNew = store.object(forKey: "tellNew") as? Bool ?? true
        bankWatch = store.object(forKey: "bankWatch") as? Bool ?? true
        banksOff = Set(store.stringArray(forKey: "banksOff") ?? [])
        if demo { Demo.fill(self); return }
        // The first start remembers the version, so that the next one is noticed (observers do not run inside init)
        if checkedSystem == nil { checkedSystem = Problems.system; store.set(checkedSystem, forKey: "checkedSystem") }
        if let data = try? Data(contentsOf: reportFile), let old = try? JSONDecoder().decode(DiskReport.self, from: data) { take(old) }
        atLogin = SMAppService.mainApp.status == .enabled
        // macOS writes its report a moment after the end, so what came since the last start belongs to the run before this one
        let last = store.object(forKey: "startedAt") as? Date
        store.set(Date(), forKey: "startedAt")
        if let last { Task { if let c = await Task.detached(operation: { Problems.crash(after: last) }).value { failed(Words("갑자기 꺼짐", "Crash"), c, crash: true) } } }
        tick()
        // MacCrew waits for macOS to call; it does not ask every few seconds. The one clock it has runs every ten minutes,
        // together with other timers of the Mac (tolerance), and takes a few milliseconds.
        events = PowerEvents { [weak self] in MainActor.assumeIsolated { self?.tick() } }
        slow = Timer.scheduledTimer(withTimeInterval: 600, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.tenMinutes() } }
        slow?.tolerance = 120
        NotificationCenter.default.addObserver(forName: ProcessInfo.thermalStateDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.lidOn, self.power.lidClosed, ProcessInfo.processInfo.thermalState == .critical else { return }
                self.setLid(false)
                self.awakeNote = t("맥이 너무 뜨거워져서 껐습니다", "Turned off because the Mac got too hot")
            }
        }
    }

    // MARK: disk

    /// Free bytes now, without measuring anything
    var free: Int64 { demo ? (report?.free ?? 0) : Volume.now().free }
    func items(_ tier: Tier) -> [DiskItem] { report?.items(tier) ?? [] }
    func blocked(_ item: DiskItem) -> Bool { item.busy != nil || !running.isDisjoint(with: item.closeFirst) }
    var chosen: [DiskItem] { chosen(in: tier == .review && page == .disk ? .review : .safe) }
    var chosenSafe: [DiskItem] { chosen(in: .safe) }
    private func chosen(in tier: Tier) -> [DiskItem] { items(tier).filter { ticked.contains($0.id) && !blocked($0) }.compactMap { $0.without(leftOut) } }
    func isOn(_ p: Piece, of item: DiskItem) -> Bool { ticked.contains(item.id) && !leftOut.contains(p.id) }

    /// Opened by a person: what it shows should be from today
    func appeared() {
        if demo { return }
        access = DiskAccess.full()
        running = Set(AppWatch.running().map(\.id))
        // News of a while ago would stand where the button belongs
        if let o = outcome, Date().timeIntervalSince(o.at) > 60 { outcome = nil }
        tick()
        refreshPrograms()
        lookAtUse()
        lookForNew()
        // What could not be measured is not tried again with every opening, but an hour later, or when a person asks or gives the permission
        if let t = triedToMeasure, t.access == access, Date().timeIntervalSince(t.at) < 3600 { return }
        guard let r = report else { return scan() }
        if access && r.partial == true { return scan() }
        // Measuring reads a million files. On battery a person decides when to do it again.
        if Date().timeIntervalSince(r.at) > 86400 && !power.onBattery { scan() }
    }

    private var triedToMeasure: (at: Date, access: Bool)?
    func scan() {
        guard progress == nil, !demo else { return }
        progress = 0; triedToMeasure = (Date(), access)
        let first = report == nil
        let full = access, w = Scanner.walker(full: full), kept = kept, used = max(1, Volume.now().total - Volume.now().free)
        walker = w
        Task {
            // Cancelling wakes the sleep at once: without the second look it would write 97% after the end, and the page would measure for ever
            let watch = Task { while !Task.isCancelled { try? await Task.sleep(for: .milliseconds(400)); if Task.isCancelled { break }; progress = min(0.97, Double(w.bytesSoFar) / Double(used)) } }
            let around = await Task.detached { AppWatch.surroundings() }.value
            if first {
                var r = await Task.detached { Scanner.report(Scanner.quick(), around, kept: kept) }.value
                r.partial = true; r.parts = []
                take(r)
            }
            var r = await Task.detached(priority: .utility) { Scanner.report(w, around, kept: kept) }.value
            r.partial = !full
            watch.cancel()
            walker = nil; progress = nil
            take(r); deletedMeanwhile = []
            saveReport()
        }
    }

    func stopMeasuring() { walker?.cancel() }

    /// Deleted while the disk was being measured: the result may still have it
    private var deletedMeanwhile: [([Gone], DiskItem?)] = []
    private func saveReport() { if let r = report, let data = try? JSONEncoder().encode(r) { try? data.write(to: reportFile, options: .atomic) } }

    private func take(_ r: DiskReport) {
        var r = r
        for (gone, trash) in deletedMeanwhile { r.settle(gone, free: r.free, trash: trash) }
        r.pin(kept); ticked = r.ticks(before: report, ticked, unticked: unticked)
        // A question that stands on the screen was about the list before this one
        confirming = false
        report = r
        running = Set(AppWatch.running().map(\.id))
        changed()
    }

    /// Some of it ticked → all of it → nothing
    func toggle(_ item: DiskItem) {
        outcome = nil
        let some = item.pieces.filter { leftOut.contains($0.id) }.map(\.id)
        unticked.remove(item.id)
        if !ticked.contains(item.id) { ticked.insert(item.id); if some.count == item.pieces.count { leftOut.subtract(some) } }
        else if some.isEmpty { ticked.remove(item.id); unticked.insert(item.id) }
        else { leftOut.subtract(some) }
    }
    func toggle(_ p: Piece, of item: DiskItem) {
        outcome = nil
        if isOn(p, of: item) { leftOut.insert(p.id) }
        else if ticked.contains(item.id) { leftOut.remove(p.id) }
        else { leftOut.formUnion(item.pieces.map(\.id)); leftOut.remove(p.id); ticked.insert(item.id); unticked.remove(item.id) }
        if item.without(leftOut) == nil { ticked.remove(item.id); unticked.insert(item.id) }
    }

    /// The pin: keep it from now on, or let it go again
    func pin(_ item: DiskItem) {
        guard let i = report?.items.firstIndex(where: { $0.id == item.id }) else { return }
        if item.tier == .keep { kept.remove(item.id); report!.items[i].tier = .safe } else { kept.insert(item.id); report!.items[i].tier = .keep; ticked.remove(item.id) }
    }

    func clean(_ items: [DiskItem]) {
        // The second press of a double click is not an answer
        if confirming, Date().timeIntervalSince(asked) < 0.35 { return }
        confirming = false
        guard cleaning == nil, !items.isEmpty else { return }
        outcome = nil; cleanStep = 1; cleanTotal = items.count
        if demo { Demo.clean(self, items); return }
        cleaning = items[0].title
        Task {
            let summary = await Task.detached(priority: .utility) {
                Cleaner(running: { Set(AppWatch.running().map(\.id)) }).clean(items) { item in Task { @MainActor in guard self.cleaning != nil else { return }; self.cleaning = item.title; self.cleanStep = (items.firstIndex { $0.id == item.id } ?? 0) + 1 } }
            }.value
            let (gone, trash) = await Task.detached(priority: .utility) { (Gone.look(items, summary), items.contains { if case .trash = $0.action { true } else { false } } ? Catalog.trash() : nil) }.value
            cleaning = nil
            outcome = summary
            if let r = summary.results.first(where: { $0.message.en.contains("could not be") }) { failed(Words("디스크 정리", "Clean up"), "\(r.title.text): \(r.message.text)") }
            // Only what was deleted is looked at again. Measuring everything after each delete would be a minute of work for numbers that are known.
            report?.settle(gone, free: summary.freeAfter, trash: trash)
            if let r = report { ticked = r.ticks(after: ticked, filled: trash != nil) }
            if progress != nil { deletedMeanwhile.append((gone, trash)) }
            changed()
            saveReport()
        }
    }

    func openTrash() { if !demo { NSWorkspace.shared.open(URL(fileURLWithPath: CrewPaths.home + "/.Trash")) } }
    func reveal(_ paths: [String]) { NSWorkspace.shared.activateFileViewerSelecting(paths.prefix(30).map { URL(fileURLWithPath: $0) }) }
    func quit(_ item: DiskItem) {
        for a in NSWorkspace.shared.runningApplications where item.closeFirst.contains(a.bundleIdentifier ?? "") { a.terminate() }
        Task { try? await Task.sleep(for: .seconds(2)); running = Set(AppWatch.running().map(\.id)) }
    }
    func askForAccess() { NSWorkspace.shared.open(DiskAccess.settings) }

    // MARK: awake

    /// On because MacCrew turned it on and the loop is watching
    var lidOn: Bool { power.sleepDisabled && (demo || LidAwake.currentFlag() != nil) }
    /// On, but nobody will turn it off again
    var lidStray: Bool { power.sleepDisabled && !lidOn && awakeStep != .asking }
    private var options: LidAwake.Options { .init(hours: hours, batteryFloor: floor) }
    private func flagUntil() -> Date? { LidAwake.currentFlag().flatMap { try? String(contentsOf: $0, encoding: .utf8) }.flatMap(LidAwake.readFlag)?.until }

    func setLid(_ on: Bool) {
        awakeNote = nil
        if demo { power.sleepDisabled = on; until = on && hours > 0 ? Date(timeIntervalSinceNow: hours * 3600) : nil; changed(); return }
        guard awakeStep != .asking else { return }
        if !on, lidOn {
            LidAwake.turnOff()
            awakeStep = .idle
            Task { for _ in 0..<12 where power.sleepDisabled { try? await Task.sleep(for: .milliseconds(500)); tick() } }
            return
        }
        awakeStep = .asking
        let o = options
        Task {
            let failure = await Task.detached { on ? LidAwake.turnOn(o) : LidAwake.forceOff() }.value
            switch failure {
            case nil, .cancelled: awakeStep = .idle
            case .failed(let why): awakeStep = .failed(why); failed(Words("깨어 있기", "Stay awake"), why)
            case .didNotHold: awakeStep = .failed(t("macOS가 설정을 바로 되돌렸습니다. 이 맥에서는 덮개를 덮으면 잠듭니다.", "macOS put the setting back at once. This Mac will sleep when the lid closes."))
            }
            until = flagUntil()
            tick()
        }
    }

    func setScreen(_ on: Bool) { if demo { screenOn = on } else { screen.set(on); screenOn = screen.on }; changed() }

    func tick() {
        swap = Swap.now()
        let was = power.sleepDisabled
        power = PowerState.read()
        if was != power.sleepDisabled { until = flagUntil(); changed() }
        // The lid is shut and the Mac stays up: the screen behind it may rest
        if power.lidClosed, !lidWasClosed, lidOn, darkOnClose { Task.detached { _ = Shell.run("/usr/bin/pmset", ["displaysleepnow"], timeout: 5) } }
        lidWasClosed = power.lidClosed
    }

    private func tenMinutes() { Task { await clock() } }
    /// What the ten-minute clock does
    func clock() async {
        tick()
        changed()
        lookForNew()
        guard bankWatch, !banksOff.isEmpty, bankUntil.map({ $0 < Date() }) ?? true else { return }
        let off = banksOff
        let back = await Task.detached(priority: .background) { Banks.read().filter { $0.running && off.contains($0.id) } }.value
        guard !back.isEmpty else { return }
        notify(t("은행 보안 프로그램이 다시 켜졌습니다", "A bank security program is running again"), back.map(\.program.name).joined(separator: ", "))
    }

    private func askToNotify() { if !demo { UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { _, _ in } } }
    private func notify(_ title: String, _ text: String, as id: String = "banks") {
        let c = UNMutableNotificationContent(); c.title = title; c.body = text
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: id, content: c, trigger: nil))
    }

    // MARK: battery

    /// A person goes to a page. The battery page says "the last 2 seconds", so what was counted when the window opened is not good enough for it.
    func go(_ to: Page) {
        page = to; confirming = false
        if to == .battery, Date().timeIntervalSince(usesAt ?? .distantPast) > 5 { lookAtUse() }
    }
    func lookAtUse() {
        guard !lookingAtUse, !demo else { return }
        lookingAtUse = true
        Task {
            let (apps, banks) = await Task.detached { let u = Programs.use(); return (u.apps, Banks.read(u.all)) }.value
            uses = apps; self.banks = banks; usesAt = Date(); lookingAtUse = false
        }
    }
    func close(_ u: ProgramUse) {
        if demo { uses.removeAll { $0.id == u.id }; return }
        guard Known.closable(u) else { return }
        let apps = NSWorkspace.shared.runningApplications.filter { $0.bundleURL?.path == u.path }
        if apps.isEmpty { u.pids.forEach { kill($0, SIGTERM) } } else { apps.forEach { $0.terminate() } }
        Task { try? await Task.sleep(for: .seconds(2)); lookAtUse() }
    }
    func setBanks(_ which: [BankState], _ on: Bool, minutes: Int? = nil) {
        guard bankStep != .asking, !which.isEmpty else { return }
        if demo { for b in which { if let i = banks.firstIndex(where: { $0.id == b.id }) { banks[i].pids = on ? [1] : []; banks[i].atStart = on && minutes == nil } }; bankUntil = minutes.map { Date(timeIntervalSinceNow: Double($0) * 60) }; return }
        bankStep = .asking
        let programs = which.map(\.program)
        Task {
            let failure = await Task.detached { Banks.set(programs, on: on, minutes: minutes) }.value
            switch failure {
            case nil:
                bankStep = .idle
                if bankWatch { askToNotify() }
                if on && minutes == nil { banksOff.subtract(programs.map(\.id)) } else { banksOff.formUnion(programs.map(\.id)) }
                bankUntil = on ? minutes.map { Date(timeIntervalSinceNow: Double($0) * 60) } : nil
            case .cancelled, .didNotHold: bankStep = .idle
            case .failed(let why): bankStep = .failed(why); failed(Words("배터리", "Battery"), why)
            }
            try? await Task.sleep(for: .seconds(1))
            lookAtUse()
        }
    }

    // MARK: programs

    func refreshPrograms() {
        if demo { return }
        Task {
            let (jobs, tools, on, apps) = await Task.detached {
                let found = Tools.read()
                let on = Dictionary(uniqueKeysWithValues: found.tools.compactMap { tool in Tools.isOn(tool).map { (tool.id, $0) } })
                return (Jobs.withState(Jobs.read()), found, on, AppWatch.barApps())
            }.value
            self.jobs = jobs; self.tools = tools.tools; toolProblems = tools.problems; toolOn = on; barApps = apps
        }
    }

    func setBarApp(_ app: BarApp, _ on: Bool) {
        if demo { if let i = barApps.firstIndex(of: app) { barApps[i].running = on }; return }
        if on {
            let c = NSWorkspace.OpenConfiguration(); c.activates = false
            NSWorkspace.shared.openApplication(at: app.url, configuration: c)
        } else { for a in NSWorkspace.shared.runningApplications where a.bundleIdentifier == app.id { a.terminate() } }
        later()
    }
    func setJob(_ job: Job, _ on: Bool) { act { on ? Jobs.turnOn(job) : Jobs.turnOff(job) } }
    func runJob(_ job: Job) { act { Jobs.runNow(job) } }
    func setTool(_ tool: Tool, _ on: Bool) { if let c = on ? tool.start : tool.stop { act { Tools.run(c) } } }
    func open(_ text: String) {
        let s = Tool.expand(text)
        if let url = s.hasPrefix("/") ? URL(fileURLWithPath: s) : URL(string: s) { NSWorkspace.shared.open(url) }
    }
    private func act(_ work: @escaping @Sendable () -> ShellResult) {
        if demo { return }
        programNote = nil
        Task {
            let r = await Task.detached { work() }.value
            if !r.ok { let why = (r.err.isEmpty ? r.out : r.err).trimmingCharacters(in: .whitespacesAndNewlines); programNote = why; failed(Words("프로그램", "Programs"), why) }
            later()
        }
    }
    private func later() { Task { try? await Task.sleep(for: .milliseconds(900)); refreshPrograms() } }

    // MARK: settings

    func setLogin(_ on: Bool) {
        if demo { atLogin = on; return }
        do { on ? try SMAppService.mainApp.register() : try SMAppService.mainApp.unregister() } catch { programNote = error.localizedDescription; failed(Words("로그인할 때 열기", "Open at login"), error.localizedDescription) }
        atLogin = SMAppService.mainApp.status == .enabled
    }

    // MARK: problems

    /// Written down, and shown with a button to report it
    func failed(_ topic: Words, _ text: String, crash: Bool = false) {
        if demo { return }
        Problems.note(topic.en, text); trouble = Trouble(topic: topic, text: text, crash: crash); reported = nil
    }
    /// No network is nothing to report
    private func notUpdated(_ e: Error) { if e is URLError { Problems.note("New versions", e.localizedDescription) } else { failed(Words("새 버전", "New versions"), e.localizedDescription) } }
    /// Opens a mail with everything in it; the person reads it and sends it
    func report(copy: Bool = false) {
        if demo { reported = copy ? .copied : .opened; return }
        let m = Problems.mail(trouble?.topic, trouble?.text ?? "")
        if !copy, NSWorkspace.shared.open(m.url) { reported = .opened; return }
        NSPasteboard.general.clearContents(); NSPasteboard.general.setString(m.subject + "\n\n" + m.body, forType: .string)
        reported = .copied
    }

    // MARK: new versions

    var newer: String? { newest.flatMap { Updates.newer($0, than: Updates.version) ? $0 : nil } }
    /// Asked by the person; or because MacCrew was opened or its clock came round: then at most once an hour, and silent when there is no network
    func lookForNew(asked: Bool = false) {
        guard !demo, updateStep != .looking, updateStep != .fetching else { return }
        if !asked && (!tellNew || Updates.soon(since: triedForNew)) { return }
        triedForNew = Date()
        let was = updateStep
        updateStep = .looking
        Task {
            do { newest = try await Updates.latest(); updateStep = was == .updated ? was : asked && newer == nil ? .current : .idle; if !asked { sayNew() } }
            catch { updateStep = asked ? .failed(error.localizedDescription) : was; if asked { notUpdated(error) } }
        }
    }
    /// Once for each version, and only when nobody is looking at MacCrew: on its screens there is a note already
    private func sayNew() {
        guard let v = newer, store.string(forKey: "toldNew") != v else { return }
        store.set(v, forKey: "toldNew")
        guard !watched() else { return }
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { _, _ in
            DispatchQueue.main.async { self.notify(t("새 버전이 나왔습니다: \(v)", "A new version is out: \(v)"), t("눌러서 열고 ‘업데이트’를 누르세요", "Click to open it, then press Update"), as: "update") }
        }
    }
    func showChanges(_ v: String) { if !demo { NSWorkspace.shared.open(URL(string: Updates.changes(v))!) } }
    func update() {
        guard !demo, cleaning == nil, updateStep != .fetching else { return }
        updateStep = .fetching
        Task {
            do {
                // By now there may be one that is newer still
                newest = try await Updates.latest()
                guard let v = newer else { updateStep = .current; return }
                try await Install.update(to: v)
                NSApp.terminate(nil)
            } catch { updateStep = .failed(error.localizedDescription); notUpdated(error) }
        }
    }

    /// macOS changed since everything was last tried
    var systemChanged: Bool { checkedSystem != nil && checkedSystem != Problems.system }
    func check() {
        guard !checking else { return }
        checking = true
        Task {
            checks = await Task.detached { SelfCheck.run() }.value
            let bad = checks.filter { $0.result == .bad }.map { "\($0.name.text): \($0.note.text)" }
            if !bad.isEmpty { failed(Words("점검", "Check"), bad.joined(separator: "\n")) }
            checking = false
            checkedSystem = Problems.system
        }
    }
}

extension AppWatch {
    /// Programs whose only home is the menu bar. One that is not running stays on the list, so it can be brought back.
    static func barApps() -> [BarApp] {
        let fm = FileManager.default, me = Bundle.main.bundleIdentifier
        let running = NSWorkspace.shared.runningApplications
        var found: [String: BarApp] = [:]
        for folder in ["/Applications", CrewPaths.home + "/Applications", CrewPaths.home + "/Downloads"] {
            for name in (try? fm.contentsOfDirectory(atPath: folder)) ?? [] where name.hasSuffix(".app") {
                let url = URL(fileURLWithPath: folder + "/" + name)
                guard let info = Bundle(url: url)?.infoDictionary, let id = info["CFBundleIdentifier"] as? String, id != me, found[id] == nil else { continue }
                let app = running.first { $0.bundleIdentifier == id }
                let only = (info["LSUIElement"] as? Bool) ?? ((info["LSUIElement"] as? String).map { $0 == "1" || $0 == "YES" } ?? false)
                if only || app?.activationPolicy == .accessory { found[id] = BarApp(id: id, name: name.replacingOccurrences(of: ".app", with: ""), url: url, running: app != nil) }
            }
        }
        return found.values.sorted { ($0.running ? 0 : 1, $0.name.lowercased()) < ($1.running ? 0 : 1, $1.name.lowercased()) }
    }
}
