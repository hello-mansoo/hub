import MacCrewCore
import SwiftUI

/// One thing on the disk. `compact` is the menu bar; the window adds where it is and what may be done.
struct ItemRow: View {
    @EnvironmentObject var model: Model
    let item: DiskItem
    var compact = false
    var body: some View {
        let open = !model.running.isDisjoint(with: item.closeFirst), on = model.ticked.contains(item.id)
        let out = item.pieces.filter { model.leftOut.contains($0.id) }.count
        VStack(alignment: .leading, spacing: 0) {
        HStack(alignment: .top, spacing: 11) {
            if item.tier != .keep { Tick(on: on && !model.blocked(item), name: item.title.text, enabled: !model.blocked(item) && item.action != .none, some: out > 0) { model.toggle(item) }.padding(.top, 1) }
            VStack(alignment: .leading, spacing: 2) {
                Text(item.title.text).font(UI.bodyBold).foregroundStyle(UI.text).lineLimit(1).truncationMode(.middle)
                if let busy = item.busy { Text(busy.text).font(UI.caption).foregroundStyle(UI.orange) }
                else if open {
                    HStack(spacing: 4) {
                        Text(t("앱을 닫으면 지울 수 있습니다", "Close the app first")).foregroundStyle(UI.orange)
                        Button(t("닫기", "Close it")) { model.quit(item) }.buttonStyle(.plain).foregroundStyle(UI.accentText).fontWeight(.semibold)
                    }.font(UI.caption)
                } else if !compact { Text(item.why.text).font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true) }
                if !compact {
                    HStack(spacing: 6) {
                        if !item.after.text.isEmpty { Text("→ " + item.after.text) }
                        if let d = item.changed { Text("· " + t("마지막 변경 ", "changed ") + agoText(d)) }
                    }.font(UI.caption).foregroundStyle(UI.muted)
                    if !item.pieces.isEmpty { foldButton(on ? out : 0) }
                }
            }.frame(maxWidth: .infinity, alignment: .leading)
            Text(sizeText(item.bytes)).font(.system(size: compact ? 13.5 : 15, weight: .bold)).monospacedDigit().foregroundStyle(UI.text)
            if !compact {
                HStack(spacing: 2) {
                    if !item.places.isEmpty { icon("folder", t("Finder에서 보기", "Show in Finder")) { model.reveal(item.places) } }
                    if item.tier == .safe || (item.tier == .keep && item.action != .none) { icon(item.tier == .keep ? "pin.fill" : "pin", item.tier == .keep ? t("남겨 두기 풀기", "Stop keeping") : t("늘 남겨 두기", "Always keep")) { model.pin(item) } }
                }.frame(width: 58, alignment: .trailing)
            }
        }.padding(.vertical, compact ? 6 : 10)
        if !compact && model.unfolded.contains(item.id) {
            VStack(spacing: 0) { ForEach(item.pieces) { PieceRow(item: item, piece: $0) } }
                .padding(.vertical, 5).background(UI.soft.opacity(0.55), in: RoundedRectangle(cornerRadius: 10)).padding(.leading, 30).padding(.bottom, 12)
        }
        }
    }
    private func foldButton(_ out: Int) -> some View {
        let n = item.pieces.count, unfolded = model.unfolded.contains(item.id)
        return Button { if unfolded { model.unfolded.remove(item.id) } else { model.unfolded.insert(item.id) } } label: {
            HStack(spacing: 5) {
                Text(out > 0 ? t("\(n)개 중 \(n - out)개 고름 · \(sizeText(item.without(model.leftOut)?.bytes ?? 0))", "\(n - out) of \(n) chosen · \(sizeText(item.without(model.leftOut)?.bytes ?? 0))")
                     : unfolded ? t("접기", "Hide the list") : t("\(n)개 펼쳐 보기", "Show all \(n)"))
                Image(systemName: "chevron.down").font(.system(size: 9, weight: .bold)).rotationEffect(.degrees(unfolded ? 180 : 0))
            }.font(UI.captionBold).foregroundStyle(UI.accentText).padding(.top, 3).contentShape(Rectangle())
        }.buttonStyle(.plain)
    }
    private func icon(_ name: String, _ help: String, _ act: @escaping () -> Void) -> some View {
        Button(action: act) { Image(systemName: name).font(.system(size: 13)).foregroundStyle(UI.muted).frame(width: 27, height: 24).contentShape(Rectangle()) }.buttonStyle(.plain).help(help).accessibilityLabel(help)
    }
}

/// One project, or one folder, inside a row
struct PieceRow: View {
    @EnvironmentObject var model: Model
    let item: DiskItem
    let piece: Piece
    var body: some View {
        let on = model.isOn(piece, of: item) && !model.blocked(item)
        HStack(spacing: 10) {
            if item.tier != .keep { Tick(on: on, name: piece.name, enabled: !model.blocked(item)) { model.toggle(piece, of: item) } }
            VStack(alignment: .leading, spacing: 1) {
                Text(piece.name).font(UI.captionBold).foregroundStyle(UI.text)
                Text(piece.place + (piece.changed.map { " · " + t("마지막 작업 ", "last worked on ") + agoText($0) } ?? "")).font(UI.caption).foregroundStyle(UI.muted)
            }.lineLimit(1).truncationMode(.middle).frame(maxWidth: .infinity, alignment: .leading)
            Text(sizeText(piece.bytes)).font(UI.captionBold).monospacedDigit().foregroundStyle(UI.text)
            Button { model.reveal(piece.paths) } label: { Image(systemName: "folder").font(.system(size: 12)).foregroundStyle(UI.muted).frame(width: 27, height: 24).contentShape(Rectangle()) }
                .buttonStyle(.plain).help(t("Finder에서 보기", "Show in Finder")).accessibilityLabel(t("Finder에서 보기", "Show in Finder"))
        }.padding(.horizontal, 11).padding(.vertical, 4)
    }
}

/// The button that deletes, its question, and what came of it
struct CleanBar: View {
    @EnvironmentObject var model: Model
    let items: [DiskItem]
    var body: some View {
        let bytes = items.reduce(0) { $0 + $1.bytes }, forGood = items.allSatisfy { $0.tier == .safe }
        VStack(alignment: .leading, spacing: 10) {
            if let c = model.cleaning {
                HStack(spacing: 9) { ProgressView().controlSize(.small); Text(t("지우는 중: ", "Deleting: ") + c.text).font(UI.body).foregroundStyle(UI.text).lineLimit(1) }.frame(maxWidth: .infinity, minHeight: 36, alignment: .leading)
            } else if model.confirming && !items.isEmpty {
                Text(forGood ? t("\(items.count)가지, \(sizeText(bytes))를 완전히 지웁니다. 다시 만들어지거나 내려받는 것들입니다.", "\(items.count) things, \(sizeText(bytes)), will be deleted for good. They are made or downloaded again.")
                     : t("\(items.count)가지, \(sizeText(bytes))를 휴지통으로 옮깁니다. 휴지통을 비워야 공간이 늘어납니다.", "\(items.count) things, \(sizeText(bytes)), go to the Trash. Space comes back when you empty it."))
                    .font(UI.body).foregroundStyle(UI.text).fixedSize(horizontal: false, vertical: true)
                if items.contains(where: { $0.id == "trash" }) { Text(t("휴지통을 비우면 되돌릴 수 없습니다.", "Emptying the Trash cannot be undone.")).font(UI.captionBold).foregroundStyle(UI.red) }
                HStack {
                    Button(t("취소", "Cancel")) { model.confirming = false }.buttonStyle(QuietButton()).keyboardShortcut(.cancelAction)
                    Button(forGood ? t("지우기", "Delete") : t("휴지통으로", "Move to Trash")) { model.clean(items) }.buttonStyle(PrimaryButton(wide: true))
                }
            } else {
                Button(items.isEmpty ? t("지울 것을 고르세요", "Choose what may go") : forGood ? t("고른 \(sizeText(bytes)) 지우기", "Delete \(sizeText(bytes))") : t("고른 \(sizeText(bytes)) 휴지통으로", "Move \(sizeText(bytes)) to Trash")) { model.confirming = true }
                    .buttonStyle(PrimaryButton(wide: true)).disabled(items.isEmpty)
            }
        }
    }
}

struct OutcomeNote: View {
    @EnvironmentObject var model: Model
    var body: some View {
        if let o = model.outcome {
            let bad = o.results.filter { !$0.ok }, trashed = o.results.contains { $0.ok && $0.message.en.hasPrefix("Moved") }
            HStack(alignment: .top, spacing: 9) {
                Image(systemName: bad.isEmpty ? "checkmark.circle.fill" : "exclamationmark.circle.fill").foregroundStyle(bad.isEmpty ? UI.green : UI.orange)
                VStack(alignment: .leading, spacing: 2) {
                    Text(trashed ? t("휴지통으로 옮겼습니다. 비우면 공간이 늘어납니다", "Moved to the Trash. Empty it to get the space") : t("빈 공간이 \(sizeText(o.gained)) 늘었습니다", "\(sizeText(o.gained)) more free space")).font(UI.bodyBold).foregroundStyle(UI.text)
                    ForEach(bad, id: \.id) { Text("\($0.title.text): \($0.message.text)").font(UI.caption).foregroundStyle(UI.muted) }
                }.frame(maxWidth: .infinity, alignment: .leading)
                Button { model.outcome = nil } label: { Image(systemName: "xmark").font(.system(size: 11, weight: .semibold)).foregroundStyle(UI.muted) }.buttonStyle(.plain).accessibilityLabel(t("닫기", "Close"))
            }.padding(12).background(bad.isEmpty ? UI.tintGreen : UI.tintOrange, in: RoundedRectangle(cornerRadius: 12))
        }
    }
}

/// Nothing measured yet, or the permission is missing
struct AccessNote: View {
    @EnvironmentObject var model: Model
    var body: some View {
        if !model.access {
            VStack(alignment: .leading, spacing: 9) {
                Text(t("권한을 켜면 바탕화면·다운로드의 큰 파일도 나옵니다", "Turn on Full Disk Access to see large files on the Desktop and in Downloads too")).font(UI.bodyBold).foregroundStyle(UI.text)
                Text(t("지금은 캐시처럼 권한 없이 볼 수 있는 곳만 쟀습니다. 휴지통·동영상·아이폰 백업은 빠져 있습니다. MacCrew는 이름과 크기만 읽고, 비밀번호·메시지·메일 폴더는 권한이 있어도 열지 않습니다.", "Only places that need no permission were measured, such as caches. The Trash, movies and iPhone backups are missing. MacCrew reads names and sizes only, and never opens passwords, messages or mail, even with the permission."))
                    .font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true)
                Button(t("설정 열기", "Open Settings")) { model.askForAccess() }.buttonStyle(QuietButton(tone: UI.accentText))
            }.padding(13).frame(maxWidth: .infinity, alignment: .leading).background(UI.accentSoft, in: RoundedRectangle(cornerRadius: 12))
        }
    }
}

struct ScanLine: View {
    @EnvironmentObject var model: Model
    var body: some View {
        HStack(spacing: 8) {
            if let p = model.progress {
                ProgressView(value: p).tint(UI.accent).frame(width: 90); Text(t("재는 중 \(Int(p * 100))%", "Measuring \(Int(p * 100))%"))
            } else {
                if let r = model.report { Text(t("\(agoText(r.at))에 쟀습니다", "Measured \(agoText(r.at))")) }
                Button { model.scan() } label: { Label(t("다시 재기", "Measure again"), systemImage: "arrow.clockwise") }.buttonStyle(QuietButton())
            }
        }.font(UI.caption).foregroundStyle(UI.muted).monospacedDigit()
    }
}

/// Stays at the foot of the window, so a long list never hides the button
struct DiskFoot: View {
    @EnvironmentObject var model: Model
    var body: some View {
        if model.page == .disk, !model.showParts, model.tier != .keep, !model.items(model.tier).isEmpty || model.cleaning != nil {
            CleanBar(items: model.chosen).padding(14).background(UI.surface, in: RoundedRectangle(cornerRadius: 18)).overlay(RoundedRectangle(cornerRadius: 18).strokeBorder(UI.border))
                .shadow(color: .black.opacity(0.08), radius: 14, y: 4).frame(maxWidth: 560).padding(.horizontal, 28).padding(.bottom, 16)
        }
    }
}

struct DiskPage: View {
    @EnvironmentObject var model: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            PageHead(t("디스크 정리", "Clean up"), t("캐시처럼 지워도 되는 것부터, 큰 순서로 보여 줍니다", "Caches and other things that may go come first, largest at the top")) { ScanLine() }
            if let r = model.report {
                Card { DiskBar(report: r) }
                OutcomeNote()
                Segments(options: [("safe", t("지워도 됨 ", "May go ") + sum(.safe)), ("review", t("큰 파일·폴더 ", "Large files ") + sum(.review)), ("keep", t("남겨 둠 ", "Kept ") + sum(.keep)), ("parts", t("전체 구성", "Everything"))],
                         value: Binding(get: { model.showParts ? "parts" : model.tier.rawValue }, set: { model.showParts = $0 == "parts"; if let tier = Tier(rawValue: $0) { model.tier = tier }; model.confirming = false }))
                if model.showParts { PartsList(report: r) } else {
                    let items = model.items(model.tier)
                    Card {
                        VStack(alignment: .leading, spacing: 0) {
                            Text(hint).font(UI.caption).foregroundStyle(UI.muted).padding(.bottom, 6)
                            if items.isEmpty { Text(t("여기에는 아무것도 없습니다", "Nothing here")).font(UI.body).foregroundStyle(UI.muted).padding(.vertical, 18) }
                            ForEach(items) { i in Line(); ItemRow(item: i) }
                        }
                    }
                    if model.tier == .review { AccessNote() }
                }
            } else { EmptyDisk() }
        }
    }
    private func sum(_ tier: Tier) -> String { sizeText(model.items(tier).reduce(0) { $0 + $1.bytes }) }
    private var hint: String {
        switch model.tier {
        case .safe: t("앱이나 도구가 다시 만들거나 내려받는 것입니다. 바로 지웁니다. 무엇인지 확실히 아는 것만 미리 골라 두었습니다.", "Apps and tools make or download these again. They are deleted at once. Only what is known for certain is ticked for you.")
        case .review: t("용량이 큰 파일과 폴더입니다. 직접 만든 것일 수 있어 지우지 않고 휴지통으로 옮깁니다.", "The largest files and folders. They may be your own work, so they go to the Trash, not away.")
        case .keep: t("지우지 않도록 정한 것입니다. 핀을 풀면 ‘지워도 됨’으로 돌아갑니다.", "Kept on purpose. Take the pin off to move one back.")
        }
    }
}

struct EmptyDisk: View {
    @EnvironmentObject var model: Model
    var body: some View {
        Card {
            VStack(spacing: 12) {
                Alpaca(name: "broom", width: 130)
                Text(model.progress == nil ? t("아직 재지 않았습니다", "Nothing measured yet") : t("디스크를 둘러보는 중입니다. 1분쯤 걸립니다", "Looking around the disk. About a minute")).font(UI.lede).foregroundStyle(UI.muted)
                if model.progress == nil { Button(t("지금 재기", "Measure now")) { model.scan() }.buttonStyle(PrimaryButton()) }
            }.frame(maxWidth: .infinity).padding(.vertical, 16)
        }
    }
}

/// Every byte in use, by kind. A row opens to its largest folders.
struct PartsList: View {
    @EnvironmentObject var model: Model
    let report: DiskReport
    @State private var open: Set<String> = []
    var body: some View {
        let most = Double(report.parts.map(\.bytes).max() ?? 1)
        Card {
            VStack(alignment: .leading, spacing: 0) {
                if report.parts.isEmpty { HStack(spacing: 8) { ProgressView().controlSize(.small); Text(t("전체를 재는 중입니다", "Measuring everything")).font(UI.body).foregroundStyle(UI.muted) }.padding(.vertical, 14) }
                else { Text(t("쓰고 있는 \(sizeText(report.used))가 모두 들어 있습니다. 눌러서 큰 폴더를 봅니다.", "All \(sizeText(report.used)) in use. Press a row for its largest folders.")).font(UI.caption).foregroundStyle(UI.muted).padding(.bottom, 8) }
                ForEach(report.parts) { p in
                    Line()
                    Button { if open.contains(p.id) { open.remove(p.id) } else { open.insert(p.id) } } label: {
                        VStack(alignment: .leading, spacing: 6) {
                            HStack {
                                Text(p.name.text).font(UI.bodyBold).foregroundStyle(UI.text)
                                Text(p.note.text).font(UI.caption).foregroundStyle(UI.muted).lineLimit(1)
                                Spacer()
                                Text(sizeText(p.bytes)).font(UI.bodyBold).monospacedDigit().foregroundStyle(UI.text)
                                Image(systemName: "chevron.down").font(.system(size: 10, weight: .semibold)).rotationEffect(.degrees(open.contains(p.id) ? 180 : 0)).foregroundStyle(UI.muted).opacity(p.children.isEmpty ? 0 : 1)
                            }
                            GeometryReader { g in Capsule().fill(UI.soft).overlay(alignment: .leading) { Capsule().fill(p.id == Catalog.unseen ? UI.borderStrong : UI.accent).frame(width: max(4, g.size.width * Double(p.bytes) / most)) } }.frame(height: 6)
                        }.padding(.vertical, 10).contentShape(Rectangle())
                    }.buttonStyle(.plain).disabled(p.children.isEmpty)
                    if open.contains(p.id) {
                        VStack(spacing: 5) {
                            ForEach(p.children) { c in
                                Button { model.reveal([c.path]) } label: {
                                    HStack { Text(CrewPaths.short(c.path)).lineLimit(1).truncationMode(.middle); Spacer(); Text(sizeText(c.bytes)).monospacedDigit() }.font(UI.caption).foregroundStyle(UI.muted).contentShape(Rectangle())
                                }.buttonStyle(.plain).help(t("Finder에서 보기", "Show in Finder"))
                            }
                        }.padding(.leading, 14).padding(.bottom, 12)
                    }
                }
            }
        }
    }
}
