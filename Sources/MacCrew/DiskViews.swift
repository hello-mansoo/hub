import CrewKit
import CrewUI
import MacCrewCore
import SwiftUI

/// One thing on the disk. Pressing the row opens it where it stands: what it is, what happens afterwards, what is in it, and what may be done with it.
struct ItemRow: View {
    @EnvironmentObject var model: Model
    let item: DiskItem
    /// The menu bar and the first page: the name alone until somebody asks
    var compact = false
    var body: some View {
        let on = model.ticked.contains(item.id) && !model.blocked(item), unfolded = model.unfolded.contains(item.id)
        let out = on ? item.pieces.filter { model.leftOut.contains($0.id) }.count : 0, n = item.pieces.count
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top, spacing: 11) {
                if item.tier != .keep { Tick(on: on, name: item.title.text, enabled: !model.blocked(item) && item.action != .none, some: out > 0) { model.toggle(item) }.padding(.top, 1) }
                VStack(alignment: .leading, spacing: 2) {
                    FoldButton(id: item.id, name: item.title.text, count: n == 0 ? "" : out > 0 ? t("\(n)개 중 \(n - out)개", "\(n - out) of \(n)") : t("\(n)개", "\(n)"), bytes: item.bytes, note: compact ? "" : about)
                    if let busy = item.busy { Text(busy.text).font(UI.caption).foregroundStyle(UI.orange) }
                    else if !model.running.isDisjoint(with: item.closeFirst) {
                        HStack(spacing: 4) {
                            Text(t("앱을 닫으면 지울 수 있습니다", "Close the app first")).foregroundStyle(UI.orange)
                            Button(t("닫기", "Close it")) { model.quit(item) }.buttonStyle(.plain).foregroundStyle(UI.accentText).fontWeight(.semibold)
                        }.font(UI.caption)
                    }
                }
            }.padding(.vertical, compact ? 7 : 10)
            if unfolded { detail.padding(.leading, item.tier == .keep ? 0 : 30).padding(.bottom, 10) }
        }
    }
    private var about: String { item.why.text + (item.changed.map { " · " + t("마지막 변경 ", "changed ") + agoText($0) } ?? "") }
    private var detail: some View {
        VStack(alignment: .leading, spacing: 9) {
            if compact || !item.after.text.isEmpty {
                VStack(alignment: .leading, spacing: 2) {
                    if compact { Text(about) }
                    if !item.after.text.isEmpty { Text("→ " + item.after.text) }
                }.font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true)
            }
            if !item.pieces.isEmpty { VStack(spacing: 0) { ForEach(item.pieces) { PieceRow(item: item, piece: $0) } } }
            if !item.places.isEmpty || canPin {
                HStack(spacing: 6) {
                    if !item.places.isEmpty { Button { model.reveal(item.places) } label: { Label(t("Finder에서 보기", "Show in Finder"), systemImage: "folder") }.buttonStyle(QuietButton()) }
                    if canPin { Button { model.pin(item) } label: { Label(item.tier == .keep ? t("남겨 두기 풀기", "Stop keeping") : t("늘 남겨 두기", "Always keep"), systemImage: item.tier == .keep ? "pin.slash" : "pin") }.buttonStyle(QuietButton()) }
                }
            }
        }.padding(11).frame(maxWidth: .infinity, alignment: .leading).background(UI.soft.opacity(0.55), in: RoundedRectangle(cornerRadius: 10))
    }
    private var canPin: Bool { item.tier == .safe || (item.tier == .keep && item.action != .none) }
}

/// Name, size and the small arrow: the whole line opens and closes what is under it
struct FoldButton: View {
    @EnvironmentObject var model: Model
    let id: String, name: String, count: String, bytes: Int64
    var note = ""
    var body: some View {
        let unfolded = model.unfolded.contains(id)
        Button { if unfolded { model.unfolded.remove(id) } else { model.unfolded.insert(id) } } label: {
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 7) {
                    Text(name).font(UI.bodyBold).foregroundStyle(UI.text).lineLimit(1).truncationMode(.tail)
                    if !count.isEmpty { Text(count).font(UI.caption).foregroundStyle(UI.muted).fixedSize() }
                    Spacer(minLength: 4)
                    Text(sizeText(bytes)).font(.system(size: 13.5, weight: .bold)).monospacedDigit().foregroundStyle(UI.text)
                    Image(systemName: "chevron.down").font(.system(size: 9.5, weight: .bold)).foregroundStyle(UI.muted).rotationEffect(.degrees(unfolded ? 180 : 0)).frame(width: 14)
                }.frame(minHeight: 20)
                if !note.isEmpty { Text(note).font(UI.caption).foregroundStyle(UI.muted).lineLimit(unfolded ? nil : 1).multilineTextAlignment(.leading) }
            }.contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityLabel("\(name) \(count) \(sizeText(bytes))").accessibilityValue(unfolded ? t("펼침", "open") : t("접힘", "closed"))
    }
}

/// The largest few, and the rest as one more row with its sum, so that nothing turns up that was not there before
struct ItemList: View {
    @EnvironmentObject var model: Model
    let items: [DiskItem]
    var limit = 5
    var body: some View {
        let first = items.count > limit + 1 ? Array(items.prefix(limit)) : items, rest = Array(items.dropFirst(first.count))
        VStack(alignment: .leading, spacing: 0) {
            ForEach(first) { i in Line(); ItemRow(item: i, compact: true) }
            if !rest.isEmpty {
                Line()
                HStack(spacing: 11) {
                    Image(systemName: "ellipsis").font(.system(size: 12, weight: .bold)).foregroundStyle(UI.muted).frame(width: 19)
                    FoldButton(id: "rest", name: t("그 밖의 \(rest.count)가지", "\(rest.count) more"), count: "", bytes: rest.reduce(0) { $0 + $1.bytes })
                }.padding(.vertical, 7)
                if model.unfolded.contains("rest") { VStack(spacing: 0) { ForEach(rest) { i in Line(); ItemRow(item: i, compact: true) } }.padding(.leading, 30) }
            }
        }
    }
}

/// Where to go on once the caches are gone
struct LargeFilesLink: View {
    @EnvironmentObject var model: Model
    var open: () -> Void = {}
    var body: some View {
        let items = model.items(.review)
        if !items.isEmpty {
            Button { model.tier = .review; model.showParts = false; model.page = .disk; open() } label: {
                HStack(spacing: 5) { Text(t("큰 파일·폴더 \(sizeText(items.reduce(0) { $0 + $1.bytes })) 보기", "See large files, \(sizeText(items.reduce(0) { $0 + $1.bytes }))")); Image(systemName: "chevron.right").font(.system(size: 9, weight: .bold)) }
                    .font(UI.captionBold).foregroundStyle(UI.accentText).contentShape(Rectangle())
            }.buttonStyle(.plain)
        }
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
                Text(piece.place + (piece.changed.map { " · " + t("마지막 작업 ", "used ") + agoText($0) } ?? "")).font(UI.caption).foregroundStyle(UI.muted)
            }.lineLimit(1).truncationMode(.middle).frame(maxWidth: .infinity, alignment: .leading)
            Text(sizeText(piece.bytes)).font(UI.captionBold).monospacedDigit().foregroundStyle(UI.text)
            Button { model.reveal(piece.paths) } label: { Image(systemName: "folder").font(.system(size: 12)).foregroundStyle(UI.muted).frame(width: 27, height: 24).contentShape(Rectangle()) }
                .buttonStyle(.plain).help(t("Finder에서 보기", "Show in Finder")).accessibilityLabel(t("Finder에서 보기", "Show in Finder"))
        }.padding(.horizontal, 11).padding(.vertical, 4)
    }
}

/// The button that deletes, its question, how far it is, and what came of it: always in the same place, because that is where the eyes are
struct CleanBar: View {
    @EnvironmentObject var model: Model
    let items: [DiskItem]
    /// The window: words on the left, buttons on the right. The menu bar: one above the other.
    var wide = false
    var open: () -> Void = {}
    var body: some View {
        let bytes = sizeText(items.reduce(0) { $0 + $1.bytes }), forGood = items.allSatisfy { $0.tier == .safe }
        if let now = model.cleaning {
            bar(nil, t("지우는 중 \(model.cleanStep)/\(model.cleanTotal)", "Deleting \(model.cleanStep) of \(model.cleanTotal)"), now.text, ground: UI.accentSoft) {
                ProgressView(value: Double(max(0, model.cleanStep - 1)), total: Double(max(1, model.cleanTotal))).tint(UI.accent).frame(maxWidth: wide ? 180 : .infinity)
            }
        } else if let o = model.outcome {
            let bad = o.results.filter { !$0.ok }, trashed = o.results.contains { $0.ok && $0.message.en.hasPrefix("Moved") }
            bar(bad.isEmpty ? "checkmark.circle.fill" : "exclamationmark.circle.fill",
                bad.count == o.results.count ? t("지우지 않았습니다", "Nothing was deleted") : trashed ? t("휴지통으로 옮겼습니다", "Moved to the Trash") : o.gained < 1_000_000 ? t("지웠습니다", "Deleted") : t("빈 공간이 \(sizeText(o.gained)) 늘었습니다", "\(sizeText(o.gained)) more free space"),
                bad.isEmpty ? (trashed ? t("휴지통을 비우면 공간이 늘어납니다", "Empty the Trash to get the space") : t("지금 \(sizeText(model.free)) 비어 있습니다", "\(sizeText(model.free)) is free now")) : bad.map { "\($0.title.text): \($0.message.text)" }.joined(separator: "\n"),
                tone: bad.isEmpty ? UI.green : UI.orange, ground: bad.isEmpty ? UI.tintGreen : UI.tintOrange) {
                if trashed { Button(t("휴지통 열기", "Open the Trash")) { model.openTrash() }.buttonStyle(QuietButton(tall: true)) } else { LargeFilesButton(open: open) }
                Button(t("확인", "Done")) { model.outcome = nil }.buttonStyle(QuietButton(tall: true))
            }
        } else if model.confirming && !items.isEmpty {
            bar(nil, forGood ? t("\(bytes)를 지울까요?", "Delete \(bytes)?") : t("\(bytes)를 휴지통으로 옮길까요?", "Move \(bytes) to the Trash?"),
                names + ". " + (forGood ? t("필요해지면 앱이 다시 만들거나 내려받습니다", "Apps make or download them again when needed") : t("휴지통에서 되돌릴 수 있습니다", "You can put them back from the Trash")),
                warning: items.contains { $0.id == "trash" } ? t("휴지통을 비우면 되돌릴 수 없습니다", "Emptying the Trash cannot be undone") : items.contains(where: \.inCloud) ? t("iCloud Drive에 있는 것은 다른 기기에서도 사라집니다", "What is in iCloud Drive leaves your other devices too") : nil, ground: UI.accentSoft) {
                Button(t("취소", "Cancel")) { model.confirming = false }.buttonStyle(QuietButton(tall: true)).keyboardShortcut(.cancelAction)
                Button(forGood ? t("지우기", "Delete") : t("휴지통으로", "Move to Trash")) { model.clean(items) }.buttonStyle(PrimaryButton(wide: !wide))
            }
        } else {
            bar(nil, items.isEmpty ? t("고른 것이 없습니다", "Nothing chosen") : t("\(items.count)가지 골랐습니다", "\(items.count) chosen"),
                items.isEmpty ? t("지울 것 앞의 칸을 누르세요", "Tick what may go") : forGood ? t("눌러도 한 번 더 묻습니다", "You are asked once more") : t("지우지 않고 휴지통으로 옮깁니다", "Goes to the Trash, not away")) {
                Button(items.isEmpty ? t("지우기", "Delete") : forGood ? t("\(bytes) 지우기", "Delete \(bytes)") : t("\(bytes) 휴지통으로", "Move \(bytes) to Trash")) { model.confirming = true }
                    .buttonStyle(PrimaryButton(wide: !wide)).disabled(items.isEmpty)
            }
        }
    }
    private var names: String {
        let first = items.prefix(2).map(\.title.text).joined(separator: ", ")
        return items.count > 2 ? t("\(first) 외 \(items.count - 2)가지", "\(first) and \(items.count - 2) more") : first
    }
    private func bar(_ icon: String?, _ title: String, _ note: String, warning: String? = nil, tone: Color = UI.text, ground: Color = UI.soft, @ViewBuilder _ buttons: () -> some View) -> some View {
        let way = wide ? AnyLayout(HStackLayout(alignment: .center, spacing: 14)) : AnyLayout(VStackLayout(alignment: .leading, spacing: 10))
        return way {
            HStack(alignment: .top, spacing: 9) {
                if let icon { Image(systemName: icon).foregroundStyle(tone).padding(.top, 1) }
                VStack(alignment: .leading, spacing: 2) {
                    Text(title).font(UI.bodyBold).monospacedDigit().foregroundStyle(UI.text)
                    Text(note).font(UI.caption).foregroundStyle(UI.muted).lineLimit(wide ? 2 : 4)
                    if let warning { Text(warning).font(UI.captionBold).foregroundStyle(UI.red) }
                }.fixedSize(horizontal: false, vertical: true)
            }.frame(maxWidth: .infinity, minHeight: 36, alignment: .leading).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: 8) { buttons() }
        }.padding(12).background(ground, in: RoundedRectangle(cornerRadius: 12))
    }
}

/// After the caches: the next thing that makes room
private struct LargeFilesButton: View {
    @EnvironmentObject var model: Model
    let open: () -> Void
    var body: some View {
        if !model.items(.review).isEmpty && !(model.page == .disk && model.tier == .review && !model.showParts) {
            Button(t("큰 파일·폴더 보기", "See large files")) { model.outcome = nil; model.tier = .review; model.showParts = false; model.page = .disk; open() }.buttonStyle(QuietButton(tall: true))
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
    /// In the panel only the time fits beside the button
    var short = false
    var body: some View {
        HStack(spacing: 8) {
            if let p = model.progress {
                ProgressView(value: p).tint(UI.accent).frame(width: 90); Text(t("재는 중 \(Int(p * 100))%", "Measuring \(Int(p * 100))%"))
            } else {
                if let r = model.report { let ago = agoText(r.at); Text(t("\(ago) 쟀습니다", short ? ago.prefix(1).uppercased() + ago.dropFirst() : "Measured \(ago)")).lineLimit(1).fixedSize() }
                Button { model.scan() } label: { Label(t("다시 재기", "Measure again"), systemImage: "arrow.clockwise") }.buttonStyle(QuietButton())
            }
        }.font(UI.caption).foregroundStyle(UI.muted).monospacedDigit()
    }
}

/// A strip under the list, as wide as the page, so that it covers no row and a long list never hides the button
struct DiskFoot: View {
    @EnvironmentObject var model: Model
    var body: some View {
        let listed = !model.showParts && model.tier != .keep && !model.items(model.tier).isEmpty
        if model.page == .disk, listed || model.cleaning != nil || model.outcome != nil {
            VStack(spacing: 0) {
                Line()
                CleanBar(items: model.chosen, wide: true).padding(.horizontal, 28).padding(.vertical, 12).frame(maxWidth: 860).frame(maxWidth: .infinity)
            }.background(UI.surface)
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
