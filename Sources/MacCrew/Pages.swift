import MacCrewCore
import SwiftUI

struct PageHead<End: View>: View {
    let title: String, note: String
    let end: End
    init(_ title: String, _ note: String, @ViewBuilder end: () -> End) { self.title = title; self.note = note; self.end = end() }
    var body: some View {
        HStack(alignment: .bottom) {
            VStack(alignment: .leading, spacing: 4) { Text(title).font(UI.display).foregroundStyle(UI.text); Text(note).font(UI.lede).foregroundStyle(UI.muted) }
            Spacer(); end
        }
    }
}

struct WindowView: View {
    @EnvironmentObject var model: Model
    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 9) { Alpaca(name: "icon", width: 34); Text("MacCrew").font(UI.title).foregroundStyle(UI.text) }.padding(.horizontal, 8).padding(.bottom, 14)
                side(.home, "house", t("한눈에", "Overview"), nil)
                side(.disk, "internaldrive", t("디스크 정리", "Clean up"), model.items(.safe).isEmpty ? nil : sizeText(model.items(.safe).reduce(0) { $0 + $1.bytes }))
                side(.battery, "battery.75percent", t("배터리", "Battery"), model.power.batteryPercent.map { "\($0)%" })
                side(.awake, model.power.sleepDisabled ? "cup.and.saucer.fill" : "moon.zzz", t("깨어 있기", "Stay awake"), model.power.sleepDisabled || model.screenOn ? t("켜짐", "On") : nil)
                side(.programs, "square.grid.2x2", t("프로그램", "Programs"), "\(model.tools.count + model.barApps.count + model.jobs.filter(\.mine).count)")
                Spacer()
                side(.settings, "gearshape", t("설정과 점검", "Settings and check"), model.systemChanged ? "!" : nil)
            }.padding(.horizontal, 12).padding(.top, 44).padding(.bottom, 14).frame(width: 226).background(UI.surface)
            Rectangle().fill(UI.border).frame(width: 1)
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    TroubleNote()
                    switch model.page {
                    case .home: HomePage()
                    case .disk: DiskPage()
                    case .battery: BatteryPage()
                    case .awake: AwakePage()
                    case .programs: ProgramsPage()
                    case .settings: SettingsPage()
                    }
                }.padding(.horizontal, 28).padding(.top, 44).padding(.bottom, 28).frame(maxWidth: 860, alignment: .leading).frame(maxWidth: .infinity)
            }.safeAreaInset(edge: .bottom, spacing: 0) { DiskFoot() }.background(UI.bg)
        }.background(UI.bg).ignoresSafeArea().id(model.english)
    }
    private func side(_ page: Model.Page, _ icon: String, _ name: String, _ count: String?) -> some View {
        let here = model.page == page
        return Button { model.page = page; model.confirming = false } label: {
            HStack(spacing: 9) {
                Image(systemName: icon).font(.system(size: 13.5, weight: .medium)).frame(width: 20)
                Text(name).font(here ? UI.bodyBold : UI.body).lineLimit(1)
                Spacer(minLength: 4)
                if let count { Chip(count, color: here ? UI.accentText : UI.muted, ground: here ? UI.surface : UI.soft) }
            }.foregroundStyle(here ? UI.accentText : UI.text).padding(.horizontal, 10).frame(height: 36).background(here ? UI.accentSoft : .clear, in: RoundedRectangle(cornerRadius: 9)).contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityAddTraits(here ? .isSelected : [])
    }
}

/// Dots behind the alpaca only, so they never run under the words (the cover of the wiki)
struct Dots: View {
    var body: some View {
        Canvas { c, size in
            for x in stride(from: size.width * 0.58, to: size.width, by: 22) { for y in stride(from: 12.0, to: size.height, by: 22) {
                c.fill(Path(ellipseIn: CGRect(x: x, y: y, width: 2.4, height: 2.4)), with: .color(UI.dots.opacity(min(1, (x / size.width - 0.58) * 5))))
            } }
        }
    }
}

struct HomePage: View {
    @EnvironmentObject var model: Model
    var body: some View {
        let safe = model.items(.safe)
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 0) {
                VStack(alignment: .leading, spacing: 10) {
                    Text(headline).font(UI.display).foregroundStyle(UI.text).fixedSize(horizontal: false, vertical: true)
                    Text(line).font(UI.lede).foregroundStyle(UI.muted).lineSpacing(3).fixedSize(horizontal: false, vertical: true)
                    HStack {
                        Chip(t("남은 공간 ", "Free ") + sizeText(model.free), color: UI.text)
                        Chip(t("지워도 됨 ", "May go ") + sizeText(safe.reduce(0) { $0 + $1.bytes }), color: UI.accentText, ground: UI.accentSoft)
                    }
                }.frame(maxWidth: .infinity, alignment: .leading)
                Alpaca(name: model.lidOn ? "awake" : "broom", width: 168)
            }.padding(.horizontal, 24).padding(.vertical, 20).background { UI.surface; Dots() }.clipShape(RoundedRectangle(cornerRadius: 20)).overlay(RoundedRectangle(cornerRadius: 20).strokeBorder(UI.border))
            UpdateNote()
            if model.systemChanged { SystemChangedNote() }
            if let r = model.report {
                Card {
                    VStack(alignment: .leading, spacing: 0) {
                        HStack { Text(t("디스크", "Disk")).font(UI.title).foregroundStyle(UI.text); Spacer(); ScanLine() }.padding(.bottom, 12)
                        DiskBar(report: r).padding(.bottom, 14)
                        Text(t("지워도 되는 캐시와 남은 파일", "Caches and leftovers that may go")).font(UI.captionBold).foregroundStyle(UI.muted).padding(.bottom, 6)
                        if safe.isEmpty { Text(t("지금 지울 것이 없습니다", "Nothing to delete right now")).font(UI.body).foregroundStyle(UI.muted).padding(.vertical, 8) }
                        ItemList(items: safe)
                        if !safe.isEmpty || model.cleaning != nil || model.outcome != nil { CleanBar(items: model.chosenSafe, wide: true).padding(.top, 8) }
                        LargeFilesLink().padding(.top, 12)
                    }
                }
            } else { EmptyDisk() }
            BankNote()
            if model.report != nil { AccessNote() }
            Card { VStack(spacing: 0) { AwakeSwitches() } }
        }
    }
    private var headline: String {
        guard let r = model.report else { return t("맥을 돌볼 준비가 됐습니다", "Ready to look after your Mac") }
        let share = Double(model.free) / Double(max(1, r.total))
        return share < 0.08 ? t("디스크가 거의 찼습니다", "The disk is almost full") : share < 0.15 ? t("디스크가 좁아지고 있습니다", "The disk is getting tight") : t("디스크에 여유가 있습니다", "There is room on the disk")
    }
    private var line: String {
        let bytes = model.items(.safe).reduce(0) { $0 + $1.bytes }
        return model.report == nil ? t("무엇이 자리를 차지하는지 재고, 지워도 되는 것부터 보여 줍니다.", "MacCrew measures what takes the space and shows first what may go.")
            : bytes == 0 ? t("지금 지울 것이 없습니다.", "Nothing to delete right now.") : t("지금 \(sizeText(bytes))는 지워도 됩니다. 필요해지면 앱이 다시 만듭니다.", "\(sizeText(bytes)) may go now. Apps make it again when they need it.")
    }
}

struct AwakeSwitches: View {
    @EnvironmentObject var model: Model
    var body: some View {
        Row(title: t("덮개를 덮어도 맥이 잠들지 않기", "Keep running with the lid closed"), note: note, icon: "laptopcomputer") {
            Switch(on: model.power.sleepDisabled, name: t("덮개를 덮어도 맥이 잠들지 않기", "Keep running with the lid closed"), busy: model.awakeStep == .asking) { model.setLid($0) }
        }
        Line()
        Row(title: t("덮개를 열어 둔 동안 화면 끄지 않기", "Keep the screen on while the lid is open"), note: t("위 설정과 따로 켭니다. 덮개를 덮으면 효과가 없습니다", "Works on its own. No effect once the lid is closed"), icon: "sun.max") {
            Switch(on: model.screenOn, name: t("덮개를 열어 둔 동안 화면 끄지 않기", "Keep the screen on while the lid is open")) { model.setScreen($0) }
        }
    }
    private var note: String {
        if case .failed(let why) = model.awakeStep { return why }
        if let n = model.awakeNote { return n }
        if model.awakeStep == .asking { return t("비밀번호 창을 확인하세요", "Look for the password window") }
        if model.lidStray { return t("MacCrew가 켠 것이 아니라서 저절로 꺼지지 않습니다. 끄려면 비밀번호가 필요합니다", "Not turned on by MacCrew, so nothing turns it off. Turning it off needs your password") }
        if model.lidOn {
            let end = model.until.map { t("\($0.formatted(date: .omitted, time: .shortened))까지", "until \($0.formatted(date: .omitted, time: .shortened))") } ?? t("끌 때까지", "until you turn it off")
            return t("켜짐 · \(end) · 배터리 \(model.floor)%가 되면 꺼집니다", "On · \(end) · stops at \(model.floor)% battery")
        }
        return t("꺼짐 · 덮으면 잠듭니다", "Off · the Mac sleeps when the lid closes")
    }
}

struct AwakePage: View {
    @EnvironmentObject var model: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            PageHead(t("깨어 있기", "Stay awake"), t("오래 걸리는 작업을 두고 자리를 비울 때 켭니다", "For leaving long work running while you are away")) { Alpaca(name: model.power.sleepDisabled ? "awake" : "asleep", width: 120) }
            Card { VStack(spacing: 0) { AwakeSwitches() } }
            Text(t("덮개를 덮었을 때", "With the lid closed")).font(UI.title).foregroundStyle(UI.text).padding(.top, 6)
            Card {
                VStack(spacing: 0) {
                    Row(title: t("얼마나", "For how long"), note: t("켜 둔 채로 바꿔도 비밀번호를 다시 묻지 않습니다", "Change it while on, without the password"), icon: "clock") {
                        Segments(options: [(0, t("끌 때까지", "Until off")), (1, t("1시간", "1 h")), (3, t("3시간", "3 h")), (8, t("8시간", "8 h"))], value: $model.hours)
                    }
                    Line()
                    Row(title: t("배터리가 이만큼 남으면 끄기", "Stop at this battery level"), note: t("충전 중에는 끄지 않습니다", "Not while charging") + (model.power.batteryPercent.map { t(" · 지금 \($0)%", " · now \($0)%") } ?? ""), icon: "battery.25percent") {
                        Segments(options: [(10, "10%"), (20, "20%"), (40, "40%")], value: $model.floor)
                    }
                    Line()
                    Row(title: t("덮으면 화면은 끄기", "Turn the screen off when closed"), note: t("맥은 계속 일하고 화면만 쉽니다", "The Mac works on, only the screen rests"), icon: "moon") { Switch(on: model.darkOnClose, name: t("덮으면 화면은 끄기", "Turn the screen off when closed")) { model.darkOnClose = $0 } }
                }
            }
            Text(t("켤 때 비밀번호를 한 번 묻습니다. 끌 때, 시간이 다 됐을 때, 배터리가 부족할 때, MacCrew가 꺼졌을 때는 묻지 않고 몇 초 안에 원래대로 돌아갑니다. 켜 둔 맥을 가방에 넣지 마세요. 열이 빠지지 않습니다.",
                   "Turning it on asks for your password once. When you turn it off, the time is up, the battery is low or MacCrew is gone, it goes back within seconds without asking. Do not put a Mac that is kept awake into a bag: the heat cannot leave."))
                .font(UI.caption).foregroundStyle(UI.muted).lineSpacing(3).fixedSize(horizontal: false, vertical: true)
        }
    }
}

struct ProgramsPage: View {
    @EnvironmentObject var model: Model
    @State private var stopping: Job?
    @State private var others = false
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            PageHead(t("프로그램", "Programs"), t("메뉴 막대에서 사라져도 여기서 켜고 끕니다", "Turn them on and off here, even when they are gone from the menu bar")) { Button { model.refreshPrograms() } label: { Label(t("새로 고침", "Refresh"), systemImage: "arrow.clockwise") }.buttonStyle(QuietButton()) }
            if let n = model.programNote { Text(n).font(UI.caption).foregroundStyle(UI.orange).padding(12).frame(maxWidth: .infinity, alignment: .leading).background(UI.tintOrange, in: RoundedRectangle(cornerRadius: 12)) }
            section(t("내 도구", "My tools"), t("JSON 파일 하나를 넣으면 여기에 나타납니다", "Put in one JSON file and it appears here"))
            Card(padding: 14) {
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(model.tools) { tool in
                        Row(title: tool.name, note: tool.summary, icon: tool.icon ?? "wrench.and.screwdriver") {
                            if let log = tool.log { Button(t("기록", "Log")) { model.open(log) }.buttonStyle(QuietButton()) }
                            if let o = tool.open { Button(t("열기", "Open")) { model.open(o) }.buttonStyle(QuietButton()) }
                            if tool.start != nil { Switch(on: model.toolOn[tool.id] ?? false, name: tool.name) { model.setTool(tool, $0) } }
                        }
                        Line()
                    }
                    ForEach(model.toolProblems, id: \.self) { Text($0).font(UI.caption).foregroundStyle(UI.red).padding(.vertical, 5) }
                    Button { model.open(Tools.folder.path) } label: { Label(t("도구 폴더 열기", "Open the tools folder"), systemImage: "plus") }.buttonStyle(QuietButton()).padding(.top, model.tools.isEmpty ? 0 : 10)
                }
            }
            section(t("메뉴 막대 앱", "Menu bar apps"), t("메뉴 막대에만 사는 앱", "Apps whose only home is the menu bar"))
            Card(padding: 14) {
                VStack(spacing: 0) {
                    ForEach(model.barApps) { app in
                        if app != model.barApps.first { Line() }
                        HStack(spacing: 11) {
                            Group { if model.demo { Image(nsImage: UI.image("icon")).resizable() } else { AppIcon(path: app.url.path) } }.frame(width: 24, height: 24)
                            Text(app.name).font(UI.bodyBold).foregroundStyle(UI.text); Spacer()
                            Switch(on: app.running, name: app.name) { model.setBarApp(app, $0) }
                        }.padding(.vertical, 8)
                    }
                }
            }
            section(t("자동 작업", "Login jobs"), t("로그인하거나 정한 시각에 저절로 실행되는 것", "Run by themselves at login or at a set time"))
            Card(padding: 14) {
                VStack(alignment: .leading, spacing: 0) {
                    let shown = model.jobs.filter { $0.mine || others }
                    ForEach(shown) { job in
                        if job != shown.first { Line() }
                        Row(title: job.label, note: job.when + " · " + job.state + (job.quarantined ? t(" · macOS 27에서 막힘 (격리 표시)", " · blocked on macOS 27 (quarantine)") : ""), icon: "clock.arrow.circlepath") {
                            if let log = job.log { Button(t("기록", "Log")) { model.open(log) }.buttonStyle(QuietButton()) }
                            Button(t("지금 실행", "Run now")) { model.runJob(job) }.buttonStyle(QuietButton()).disabled(!job.on || job.pid != nil)
                            Switch(on: job.on, name: job.label) { on in if on { model.setJob(job, true) } else { stopping = job } }
                        }
                    }
                    if model.jobs.contains(where: { !$0.mine }) { Button(others ? t("앱이 설치한 작업 숨기기", "Hide jobs brought by apps") : t("앱이 설치한 작업 \(model.jobs.filter { !$0.mine }.count)개 보기", "Show \(model.jobs.filter { !$0.mine }.count) brought by apps")) { others.toggle() }.buttonStyle(QuietButton()).padding(.top, 10) }
                }
            }
        }
        .confirmationDialog(t("이 작업을 끌까요?", "Turn this job off?"), isPresented: Binding(get: { stopping != nil }, set: { if !$0 { stopping = nil } }), presenting: stopping) { job in
            Button(t("끄기", "Turn off"), role: .destructive) { model.setJob(job, false) }
        } message: { job in Text(t("\(job.label)\n\(job.when)에 더는 실행되지 않습니다. 파일은 그대로 두며 다시 켤 수 있습니다.", "\(job.label)\nIt will no longer run (\(job.when)). The file stays and you can turn it on again.")) }
    }
    private func section(_ title: String, _ note: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) { Text(title).font(UI.title).foregroundStyle(UI.text); Text(note).font(UI.caption).foregroundStyle(UI.muted) }.padding(.top, 6)
    }
}

struct SystemChangedNote: View {
    @EnvironmentObject var model: Model
    var body: some View {
        HStack {
            Text(t("macOS가 \(model.checkedSystem ?? "")에서 \(SelfCheck.system)(으)로 바뀌었습니다. 모두 잘 되는지 점검해 보세요.", "macOS went from \(model.checkedSystem ?? "") to \(SelfCheck.system). Check that everything still works.")).font(UI.body).foregroundStyle(UI.text)
            Spacer(); Button(t("점검하기", "Check")) { model.page = .settings; model.check() }.buttonStyle(QuietButton(tone: UI.accentText))
        }.padding(13).background(UI.accentSoft, in: RoundedRectangle(cornerRadius: 12))
    }
}

/// Something went wrong: what, and a button that puts it into a mail
struct TroubleNote: View {
    @EnvironmentObject var model: Model
    var body: some View {
        if let r = model.reported {
            HStack(spacing: 9) {
                Image(systemName: "envelope").foregroundStyle(UI.accentText)
                Text(r == .copied ? t("복사했습니다. 이 주소로 보내 주세요: \(Shared.contact)", "Copied. Send it to \(Shared.contact)") : t("메일 창을 열었습니다. 안 열리면 복사해서 이 주소로 보내 주세요: \(Shared.contact)", "A mail is open. If not, copy the text and send it to \(Shared.contact)"))
                    .font(UI.body).foregroundStyle(UI.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading)
                if r == .opened { Button(t("내용 복사하기", "Copy the text")) { model.report(copy: true) }.buttonStyle(QuietButton()) }
                close { model.reported = nil; model.trouble = nil }
            }.padding(12).background(UI.accentSoft, in: RoundedRectangle(cornerRadius: 12))
        } else if let p = model.trouble {
            HStack(spacing: 9) {
                Image(systemName: "exclamationmark.circle.fill").foregroundStyle(UI.orange)
                VStack(alignment: .leading, spacing: 2) {
                    Text(p.crash ? t("지난번에 MacCrew가 갑자기 꺼졌습니다", "MacCrew ended by itself last time") : t("문제가 생겼습니다: \(p.topic.text)", "Something went wrong: \(p.topic.text)")).font(UI.bodyBold).foregroundStyle(UI.text)
                    Text(p.crash ? t("어디서 꺼졌는지 적어 두었습니다. 알려 주시면 고칠 수 있습니다", "Where it happened is written down. Report it and it can be fixed") : p.text).font(UI.caption).foregroundStyle(UI.muted).lineLimit(3)
                }.fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading)
                Button(t("문제 알리기", "Report")) { model.report() }.buttonStyle(QuietButton(tone: UI.accentText))
                close { model.trouble = nil }
            }.padding(12).background(UI.tintOrange, in: RoundedRectangle(cornerRadius: 12))
        }
    }
    private func close(_ act: @escaping () -> Void) -> some View { Button(action: act) { Image(systemName: "xmark").font(.system(size: 11, weight: .semibold)).foregroundStyle(UI.muted) }.buttonStyle(.plain).accessibilityLabel(t("닫기", "Close")) }
}

/// A newer MacCrew is out, or has just taken the place of the older one
struct UpdateNote: View {
    @EnvironmentObject var model: Model
    /// In the panel of the menu bar there is room for one button only
    var narrow = false
    var body: some View {
        if model.updateStep == .updated {
            HStack(spacing: 9) {
                Image(systemName: "checkmark.circle.fill").foregroundStyle(UI.green)
                Text(t("업데이트했습니다. 지금 버전은 \(Updates.version)입니다", "Updated. This is \(Updates.version)")).font(UI.bodyBold).foregroundStyle(UI.text).frame(maxWidth: .infinity, alignment: .leading)
                if !narrow { Button(t("바뀐 점", "What is new")) { model.showChanges(Updates.version) }.buttonStyle(QuietButton()) }
                Button { model.updateStep = .idle } label: { Image(systemName: "xmark").font(.system(size: 11, weight: .semibold)).foregroundStyle(UI.muted) }.buttonStyle(.plain).accessibilityLabel(t("닫기", "Close"))
            }.padding(12).background(UI.tintGreen, in: RoundedRectangle(cornerRadius: 12))
        } else if let v = model.newer {
            HStack(spacing: 8) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(t("새 버전이 나왔습니다: \(v)", "A new version is out: \(v)")).font(UI.bodyBold).foregroundStyle(UI.text).fixedSize(horizontal: false, vertical: true)
                    Text(line).font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true)
                }.frame(maxWidth: .infinity, alignment: .leading)
                if !narrow { Button(t("바뀐 점", "What is new")) { model.showChanges(v) }.buttonStyle(QuietButton()) }
                UpdateButton()
            }.padding(12).background(UI.accentSoft, in: RoundedRectangle(cornerRadius: 12))
        }
    }
    private var line: String {
        if case .failed(let why) = model.updateStep { return why }
        if model.updateStep == .fetching { return t("받고 있습니다. 곧 새 버전으로 다시 열립니다", "On its way. The new version opens in a moment") }
        return model.lidOn || model.screenOn ? t("받아서 바꾸고 다시 엽니다. 깨어 있기는 꺼지니 다시 켜세요", "Fetches it, replaces this one and opens again. Stay awake goes off: turn it on again")
            : t("받아서 바꾸고 다시 엽니다. 설정은 그대로 남습니다", "Fetches it, replaces this one and opens again. Your settings stay")
    }
}
struct UpdateButton: View {
    @EnvironmentObject var model: Model
    var body: some View {
        Button(model.updateStep == .fetching ? t("받는 중", "Fetching") : t("업데이트", "Update")) { model.update() }.buttonStyle(PrimaryButton()).disabled(model.updateStep == .fetching || model.cleaning != nil)
    }
}

struct SettingsPage: View {
    @EnvironmentObject var model: Model
    private var about: String {
        if let v = model.newer { return t("새 버전이 나왔습니다: \(v)", "A new version is out: \(v)") }
        if case .failed(let why) = model.updateStep { return why }
        return model.updateStep == .current ? t("지금 버전은 \(Updates.version)이고, 가장 새 버전입니다", "This is \(Updates.version), the newest one") : t("지금 버전은 \(Updates.version)입니다", "This is \(Updates.version)")
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            PageHead(t("설정과 점검", "Settings and check"), "MacCrew \(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "") · macOS \(SelfCheck.system)") { EmptyView() }
            Card {
                VStack(spacing: 0) {
                    Row(title: t("메뉴 막대에 아이콘 두기", "Icon in the menu bar"), note: t("꺼도 앱을 열면 이 창에서 모두 쓸 수 있습니다", "Without it, open the app: this window does everything"), icon: "menubar.rectangle") { Switch(on: model.showIcon, name: t("메뉴 막대 아이콘", "Menu bar icon")) { model.showIcon = $0 } }
                    Line()
                    Row(title: t("아이콘 옆에 남은 공간 쓰기", "Free space beside the icon"), icon: "textformat.123") { Switch(on: model.showFree, name: t("남은 공간", "Free space")) { model.showFree = $0 } }
                    Line()
                    Row(title: t("로그인할 때 열기", "Open at login"), note: t("창 없이 메뉴 막대에서 시작합니다", "Starts in the menu bar, without a window"), icon: "power") { Switch(on: model.atLogin, name: t("로그인할 때 열기", "Open at login")) { model.setLogin($0) } }
                    Line()
                    Row(title: t("언어", "Language"), icon: "globe") { Segments(options: [(false, "한국어"), (true, "English")], value: $model.english) }
                    Line()
                    Row(title: t("새 버전", "New versions"), note: about, icon: "arrow.down.circle") {
                        if case .failed = model.updateStep { Button(t("받는 곳 열기", "Open the page")) { NSWorkspace.shared.open(URL(string: Shared.page + "#install")!) }.buttonStyle(QuietButton()) }
                        if model.newer != nil { UpdateButton() }
                        else { Button(model.updateStep == .looking ? t("확인 중", "Looking") : t("확인하기", "Look now")) { model.lookForNew(asked: true) }.buttonStyle(QuietButton()).disabled(model.updateStep == .looking) }
                    }
                    Line()
                    Row(title: t("새 버전이 나오면 알려 주기", "Tell me about new versions"), note: t("한 시간에 한 번 GitHub에서 버전 번호만 읽습니다", "Reads nothing but the version number on GitHub, once an hour"), icon: "bell") { Switch(on: model.tellNew, name: t("새 버전이 나오면 알려 주기", "Tell me about new versions")) { model.tellNew = $0 } }
                    Line()
                    Row(title: t("문제 알리기", "Report a problem"), note: t("메일 창에 버전과 최근 오류를 채워 둡니다. 보내기 전에 보고 고칠 수 있습니다", "Fills a mail with the version and the latest errors. You see all of it before you send it"), icon: "envelope") {
                        Button(t("내용 복사하기", "Copy the text")) { model.report(copy: true) }.buttonStyle(QuietButton())
                        Button(t("메일 쓰기", "Write a mail")) { model.report() }.buttonStyle(QuietButton())
                    }
                }
            }
            HStack { Text(t("macOS 업데이트 뒤 점검", "After a macOS update")).font(UI.title).foregroundStyle(UI.text); Spacer()
                Button(model.checking ? t("점검 중", "Checking") : t("점검하기", "Check")) { model.check() }.buttonStyle(QuietButton(tone: UI.accentText)).disabled(model.checking) }.padding(.top, 6)
            Card {
                VStack(alignment: .leading, spacing: 0) {
                    Text(t("MacCrew가 쓰는 시스템 기능을 하나씩 실제로 해 봅니다. 덮개 기능만은 비밀번호가 필요해 직접 켜서 확인합니다.", "Tries each part of macOS that MacCrew uses. Only the lid needs your password, so turn that on yourself to see.")).font(UI.caption).foregroundStyle(UI.muted).padding(.bottom, model.checks.isEmpty ? 0 : 8)
                    ForEach(model.checks) { c in
                        Line()
                        HStack(spacing: 10) {
                            Image(systemName: c.result == .good ? "checkmark.circle.fill" : c.result == .look ? "exclamationmark.circle.fill" : "xmark.circle.fill").foregroundStyle(c.result == .good ? UI.green : c.result == .look ? UI.orange : UI.red)
                            Text(c.name.text).font(UI.bodyBold).foregroundStyle(UI.text).frame(width: 190, alignment: .leading)
                            Text(c.note.text).font(UI.caption).foregroundStyle(UI.muted).frame(maxWidth: .infinity, alignment: .leading)
                        }.padding(.vertical, 8)
                    }
                }
            }
        }
    }
}

/// The menu bar
struct PopoverView: View {
    @EnvironmentObject var model: Model
    let openWindow: () -> Void
    @State private var tall: CGFloat = 0
    var body: some View {
        let safe = model.items(.safe)
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 10) {
                Alpaca(name: "icon", width: 36)
                VStack(alignment: .leading, spacing: 1) {
                    Text(t("\(sizeText(model.free)) 남음", "\(sizeText(model.free)) free")).font(UI.title).monospacedDigit().foregroundStyle(UI.text)
                    Text(t("지워도 되는 것 \(sizeText(safe.reduce(0) { $0 + $1.bytes }))", "\(sizeText(safe.reduce(0) { $0 + $1.bytes })) may go")).font(UI.caption).monospacedDigit().foregroundStyle(UI.muted)
                }
                Spacer()
                Button(action: openWindow) { Label(t("창으로 열기", "Open window"), systemImage: "macwindow") }.buttonStyle(QuietButton())
            }
            TroubleNote()
            UpdateNote(narrow: true)
            if let r = model.report {
                DiskBar(report: r)
                // Opened rows may make the list long: it moves by itself, and the button under it stays where it is
                let most = max(200, (NSScreen.main?.visibleFrame.height ?? 800) - 560), height = tall > 0 ? tall : CGFloat(min(safe.count, 6)) * 35
                ScrollView { ItemList(items: safe).onGeometryChange(for: CGFloat.self) { $0.size.height } action: { tall = $0 } }
                    .scrollBounceBehavior(.basedOnSize).frame(height: min(height, most))
                if !safe.isEmpty || model.cleaning != nil || model.outcome != nil { CleanBar(items: model.chosenSafe, open: openWindow) }
                HStack { LargeFilesLink(open: openWindow); Spacer(); ScanLine(short: true) }
            } else if model.progress != nil { HStack { Spacer(); ScanLine(); Spacer() }.padding(.vertical, 20) }
            BankNote(open: openWindow)
            VStack(spacing: 0) { AwakeSwitches() }.padding(.horizontal, 12).background(UI.surface, in: RoundedRectangle(cornerRadius: 12)).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(UI.border))
        }.padding(16).frame(width: 404).background(UI.bg).id(model.english)
    }
}
