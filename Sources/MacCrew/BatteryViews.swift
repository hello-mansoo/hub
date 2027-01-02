import AppKit
import CrewKit
import CrewUI
import MacCrewCore
import SwiftUI

struct BatteryPage: View {
    enum Order { case now, perDay }
    @EnvironmentObject var model: Model
    @State private var order = Order.now
    @State private var all = false
    @State private var closing: ProgramUse?
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            PageHead(t("배터리", "Battery"), line) {
                Button { model.lookAtUse() } label: { Label(model.lookingAtUse ? t("보는 중", "Looking") : t("다시 보기", "Look again"), systemImage: "arrow.clockwise") }.buttonStyle(QuietButton()).disabled(model.lookingAtUse)
            }
            Card {
                VStack(alignment: .leading, spacing: 0) {
                    HStack {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(t("배터리를 많이 쓰는 것", "What uses the battery")).font(UI.title).foregroundStyle(UI.text)
                            Text(order == .now ? t("방금 2초 동안 CPU를 쓴 비율. 100%는 코어 하나를 다 쓴 것입니다", "Share of CPU over the last 2 seconds. 100% is one whole core") : t("켜진 뒤로 쓴 CPU 시간을 하루 평균으로 나눈 것입니다", "CPU time since it started, for each day")).font(UI.caption).foregroundStyle(UI.muted)
                        }
                        Spacer()
                        Segments(options: [(.now, t("지금", "Now")), (.perDay, t("하루 평균", "A day"))], value: $order)
                    }.padding(.bottom, 10)
                    let sorted = model.uses.sorted { order == .now ? ($0.now ?? 0) > ($1.now ?? 0) : $0.perDay > $1.perDay }
                    let shown = Array(sorted.prefix(all ? 30 : 8)), most = shown.first.map(value) ?? 1
                    if shown.isEmpty { HStack { ProgressView().controlSize(.small); Text(t("보는 중입니다", "Looking")).font(UI.body).foregroundStyle(UI.muted) }.padding(.vertical, 14) }
                    ForEach(shown) { u in Line(); row(u, most) }
                    if sorted.count > 8 { Line(); Button(all ? t("줄이기", "Show fewer") : t("더 보기", "Show more")) { all.toggle() }.buttonStyle(QuietButton()).padding(.top, 10) }
                }
            }
            if !model.banks.isEmpty { BankCard() }
            Text(t("CPU를 오래 쓸수록 배터리가 빨리 닳습니다. MacCrew는 이 목록을 계속 지켜보지 않습니다. 화면을 열 때만 한 번 세고, 평소에는 10분에 한 번 수 밀리초만 깨어납니다.", "The longer a program uses the CPU, the faster the battery drains. MacCrew does not watch all the time: it counts when you open it, and otherwise wakes for a few milliseconds every ten minutes."))
                .font(UI.caption).foregroundStyle(UI.muted).lineSpacing(3).fixedSize(horizontal: false, vertical: true)
        }
        .confirmationDialog(t("\(closing?.name ?? "")을(를) 닫을까요?", "Close \(closing?.name ?? "")?"), isPresented: Binding(get: { closing != nil }, set: { if !$0 { closing = nil } }), presenting: closing) { u in
            Button(t("닫기", "Close")) { model.close(u) }
        } message: { _ in Text(t("창이 열린 앱은 저장하지 않은 것이 있으면 먼저 물어봅니다. 창이 없는 프로그램은 바로 꺼집니다.", "An app with a window asks first if something is not saved. A program without one ends at once.")) }
    }
    private func value(_ u: ProgramUse) -> Double { order == .now ? (u.now ?? 0) : u.perDay }
    private var line: String {
        let p = model.power.batteryPercent.map { "\($0)% · " } ?? ""
        return p + (model.power.onBattery ? t("배터리로 쓰는 중", "On battery") : t("충전기에 연결됨", "Plugged in"))
    }
    private func row(_ u: ProgramUse, _ most: Double) -> some View {
        HStack(spacing: 11) {
            Group {
                if model.demo || !u.path.contains(".app") { Image(systemName: u.path.contains(".app") ? "app.fill" : "gearshape.fill").font(.system(size: 17)).foregroundStyle(UI.borderStrong) }
                else { AppIcon(path: u.path) }
            }.frame(width: 24, height: 24)
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 6) {
                    Text(u.name).font(UI.bodyBold).foregroundStyle(UI.text).lineLimit(1)
                    if let about = Known.about(u) { Text(about.text).font(UI.caption).foregroundStyle(UI.muted).lineLimit(1) }
                }
                GeometryReader { g in Capsule().fill(UI.soft).overlay(alignment: .leading) { Capsule().fill(UI.accent).frame(width: max(3, g.size.width * value(u) / max(0.001, most))) } }.frame(height: 5)
            }
            VStack(alignment: .trailing, spacing: 1) {
                Text(order == .now ? "\(Int(((u.now ?? 0) * 100).rounded()))%" : spanText(u.perDay)).font(UI.bodyBold).monospacedDigit().foregroundStyle(UI.text)
                Text(t("켜진 지 ", "up ") + spanText(u.age)).font(.system(size: 11)).foregroundStyle(UI.muted)
            }.frame(width: 104, alignment: .trailing)
            Group { if Known.closable(u) && u.pids.first != getpid() { Button(t("닫기", "Close")) { closing = u }.buttonStyle(QuietButton()) } else { Color.clear } }.frame(width: 66, height: 28, alignment: .trailing)
        }.padding(.vertical, 8)
    }
}

struct BankCard: View {
    @EnvironmentObject var model: Model
    var body: some View {
        let on = model.banks.filter(\.running), asking = model.bankStep == .asking
        Card {
            VStack(alignment: .leading, spacing: 0) {
                HStack(alignment: .top) {
                    VStack(alignment: .leading, spacing: 3) {
                        Text(t("은행 보안 프로그램", "Bank security programs")).font(UI.title).foregroundStyle(UI.text)
                        Text(summary(on)).font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer()
                    Button(t("1시간만 켜기", "On for 1 hour")) { model.setBanks(model.banks, true, minutes: 60) }.buttonStyle(QuietButton()).disabled(asking)
                    Button(t("모두 끄기", "Turn all off")) { model.setBanks(model.banks, false) }.buttonStyle(QuietButton(tone: UI.accentText)).disabled(asking || !model.banks.contains { $0.running || $0.atStart })
                }.padding(.bottom, 8)
                if asking { Text(t("비밀번호 창을 확인하세요", "Look for the password window")).font(UI.captionBold).foregroundStyle(UI.accentText).padding(.bottom, 6) }
                if case .failed(let why) = model.bankStep { Text(why).font(UI.caption).foregroundStyle(UI.red).padding(.bottom, 6) }
                ForEach(model.banks) { b in
                    Line()
                    Row(title: b.program.name, note: b.program.maker.text + " · " + state(b)) { Switch(on: b.running || b.atStart, name: b.program.name, busy: asking) { model.setBanks([b], $0) } }
                }
                Line()
                Row(title: t("다시 켜지면 알려 주기", "Tell me when one comes back"), note: t("꺼 둔 것이 저절로 켜졌는지 10분에 한 번 봅니다", "Looks every ten minutes whether something started one you turned off"), icon: "bell") { Switch(on: model.bankWatch, name: t("다시 켜지면 알려 주기", "Tell me when one comes back")) { model.bankWatch = $0 } }
                Text(t("끄면 다시 시동해도 켜지지 않습니다. 지우는 것은 아니어서 언제든 켤 수 있습니다. 은행 사이트가 설치하라고 하면 ‘1시간만 켜기’를 누르고 페이지를 새로 고치세요.", "Turned off, they stay off after a restart. Nothing is deleted. When a bank asks you to install them, press “On for 1 hour” and reload the page."))
                    .font(UI.caption).foregroundStyle(UI.muted).lineSpacing(3).fixedSize(horizontal: false, vertical: true).padding(.top, 8)
            }
        }
    }
    private func summary(_ on: [BankState]) -> String {
        if let u = model.bankUntil, u > Date() { return t("\(u.formatted(date: .omitted, time: .shortened))에 저절로 꺼집니다", "Off again at \(u.formatted(date: .omitted, time: .shortened))") }
        if on.isEmpty { return t("모두 꺼져 있습니다", "All off") }
        return t("\(on.count)개가 켜져 있고, 지금까지 CPU를 \(spanText(on.reduce(0) { $0 + $1.cpu })) 썼습니다", "\(on.count) running, \(spanText(on.reduce(0) { $0 + $1.cpu })) of CPU so far")
    }
    private func state(_ b: BankState) -> String {
        if !b.running { return b.atStart ? t("지금은 꺼짐 · 다시 시동하면 켜집니다", "Off now · starts at the next restart") : t("꺼짐", "Off") }
        return t("켜진 지 \(spanText(b.age)) · CPU \(spanText(b.cpu))", "up \(spanText(b.age)) · CPU \(spanText(b.cpu))") + (b.atStart ? t(" · 저절로 켜짐", " · starts by itself") : "")
    }
}

/// A line in the menu bar and on the first page while bank programs run
struct BankNote: View {
    @EnvironmentObject var model: Model
    var open: () -> Void = {}
    var body: some View {
        let on = model.banks.filter(\.running)
        if !on.isEmpty {
            HStack(spacing: 10) {
                Image(systemName: "battery.25percent").foregroundStyle(UI.orange)
                VStack(alignment: .leading, spacing: 1) {
                    Text(t("은행 보안 프로그램 \(on.count)개가 켜져 있습니다", "\(on.count) bank security programs are running")).font(UI.bodyBold).foregroundStyle(UI.text)
                    Text(t("켜진 뒤로 CPU \(spanText(on.reduce(0) { $0 + $1.cpu }))", "\(spanText(on.reduce(0) { $0 + $1.cpu })) of CPU since they started")).font(UI.caption).foregroundStyle(UI.muted)
                }
                Spacer()
                Button(t("보기", "See")) { model.go(.battery); open() }.buttonStyle(QuietButton())
            }.padding(12).background(UI.tintOrange, in: RoundedRectangle(cornerRadius: 12))
        }
    }
}
