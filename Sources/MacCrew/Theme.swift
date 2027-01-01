import AppKit
import MacCrewCore
import SwiftUI

/// Colours and sizes of Mansoo Wiki and Teddistory (`src/styles/tokens.css`), each with its dark twin. The colours are in `shared/theme.json`, for Windows too.
/// Blue means "you can act here" or "you are here". It is not decoration.
enum UI {
    private static func pair(_ both: (UInt32, UInt32)) -> Color {
        func c(_ v: UInt32) -> NSColor { NSColor(srgbRed: CGFloat(v >> 16 & 255) / 255, green: CGFloat(v >> 8 & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: 1) }
        return Color(nsColor: NSColor(name: nil) { $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? c(both.1) : c(both.0) })
    }
    static let bg = pair(Shared.Colour.bg), surface = pair(Shared.Colour.surface), soft = pair(Shared.Colour.soft)
    static let text = pair(Shared.Colour.text), muted = pair(Shared.Colour.muted)
    static let border = pair(Shared.Colour.border), borderStrong = pair(Shared.Colour.borderStrong), dots = pair(Shared.Colour.dots)
    static let accent = pair(Shared.Colour.accent), accentSoft = pair(Shared.Colour.accentSoft), accentText = pair(Shared.Colour.accentText), onAccent = pair(Shared.Colour.onAccent)
    static let red = pair(Shared.Colour.red), orange = pair(Shared.Colour.orange), green = pair(Shared.Colour.green), thumb = pair(Shared.Colour.thumb)
    static let tintOrange = pair(Shared.Colour.tintOrange), tintGreen = pair(Shared.Colour.tintGreen)

    static let caption = Font.system(size: 12), captionBold = Font.system(size: 12, weight: .semibold)
    static let body = Font.system(size: 13.5), bodyBold = Font.system(size: 13.5, weight: .semibold)
    static let lede = Font.system(size: 14.5), title = Font.system(size: 17, weight: .bold), display = Font.system(size: 24, weight: .bold)

    static func image(_ name: String) -> NSImage {
        let places = [Bundle.main.resourceURL, URL(fileURLWithPath: FileManager.default.currentDirectoryPath + "/Resources")]
        return places.compactMap { $0.flatMap { NSImage(contentsOf: $0.appendingPathComponent(name + ".svg")) } }.first ?? NSImage()
    }
}

struct Alpaca: View {
    let name: String
    var width: CGFloat = 150
    var body: some View { Image(nsImage: UI.image(name)).resizable().scaledToFit().frame(width: width).accessibilityHidden(true) }
}

/// A white sheet on the pale ground
struct Card<Content: View>: View {
    var padding: CGFloat = 18
    @ViewBuilder var content: Content
    var body: some View {
        content.padding(padding).frame(maxWidth: .infinity, alignment: .leading)
            .background(UI.surface, in: RoundedRectangle(cornerRadius: 14)).overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(UI.border))
    }
}

struct Chip: View {
    let text: String
    var color = UI.muted, ground = UI.soft
    init(_ text: String, color: Color = UI.muted, ground: Color = UI.soft) { self.text = text; self.color = color; self.ground = ground }
    var body: some View { Text(text).font(UI.captionBold).monospacedDigit().foregroundStyle(color).padding(.horizontal, 9).padding(.vertical, 3).background(ground, in: Capsule()) }
}

struct PrimaryButton: ButtonStyle {
    var wide = false
    @Environment(\.isEnabled) private var on
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(UI.bodyBold).monospacedDigit().foregroundStyle(on ? UI.onAccent : UI.muted).padding(.horizontal, 16).frame(maxWidth: wide ? .infinity : nil, minHeight: 36)
            .background(on ? UI.accent : UI.soft, in: RoundedRectangle(cornerRadius: 10)).opacity(c.isPressed ? 0.8 : 1).contentShape(Rectangle())
    }
}

struct QuietButton: ButtonStyle {
    var tone = UI.text
    /// As high as the blue one it stands beside
    var tall = false
    @Environment(\.isEnabled) private var on
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(tall ? UI.bodyBold : UI.captionBold).lineLimit(1).fixedSize().foregroundStyle(on ? tone : UI.borderStrong).padding(.horizontal, tall ? 16 : 11).frame(minHeight: tall ? 36 : 28)
            .background(c.isPressed ? UI.soft : UI.surface, in: RoundedRectangle(cornerRadius: tall ? 10 : 8)).overlay(RoundedRectangle(cornerRadius: tall ? 10 : 8).strokeBorder(UI.border)).contentShape(Rectangle())
    }
}

/// A switch in the site's blue, whatever accent the Mac has
struct Switch: View {
    let on: Bool, name: String
    var busy = false
    let change: (Bool) -> Void
    var body: some View {
        Button { change(!on) } label: {
            Capsule().fill(on ? UI.accent : UI.borderStrong).frame(width: 42, height: 25)
                .overlay(alignment: on ? .trailing : .leading) {
                    Circle().fill(UI.thumb).padding(3).overlay { if busy { ProgressView().controlSize(.mini) } }
                }
        }.buttonStyle(.plain).disabled(busy).animation(.easeOut(duration: 0.18), value: on).accessibilityLabel(name).accessibilityValue(on ? t("켜짐", "On") : t("꺼짐", "Off")).accessibilityAddTraits(.isToggle)
    }
}

struct Tick: View {
    let on: Bool, name: String
    var enabled = true
    /// Only a part of it is on
    var some = false
    let change: () -> Void
    var body: some View {
        Button(action: change) {
            RoundedRectangle(cornerRadius: 6).fill(on ? UI.accent : UI.surface).overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(on ? UI.accent : UI.borderStrong, lineWidth: 1.5))
                .overlay { if on { Image(systemName: some ? "minus" : "checkmark").font(.system(size: 10, weight: .bold)).foregroundStyle(UI.onAccent) } }.frame(width: 19, height: 19).contentShape(Rectangle().inset(by: -6))
        }.buttonStyle(.plain).disabled(!enabled).opacity(enabled ? 1 : 0.35).accessibilityLabel(name).accessibilityAddTraits(.isToggle).accessibilityValue(on ? (some ? "2" : "1") : "0")
    }
}

/// One row of settings: a name, a line under it, and something at the end
struct Row<End: View>: View {
    let title: String
    var note: String?
    var icon: String?
    @ViewBuilder var end: End
    var body: some View {
        HStack(spacing: 12) {
            if let icon { Image(systemName: icon).font(.system(size: 15, weight: .medium)).foregroundStyle(UI.muted).frame(width: 22) }
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(UI.bodyBold).foregroundStyle(UI.text)
                if let note, !note.isEmpty { Text(note).font(UI.caption).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true) }
            }.frame(maxWidth: .infinity, alignment: .leading)
            end
        }.padding(.vertical, 9)
    }
}

struct Line: View { var body: some View { Rectangle().fill(UI.border).frame(height: 1) } }

/// Choices side by side; the chosen one is a raised white piece, as on the blog
struct Segments<Value: Hashable>: View {
    let options: [(Value, String)]
    @Binding var value: Value
    var body: some View {
        HStack(spacing: 2) {
            ForEach(options, id: \.0) { v, name in
                Button { value = v } label: {
                    Text(name).font(UI.captionBold).monospacedDigit().foregroundStyle(v == value ? UI.text : UI.muted).padding(.horizontal, 12).frame(minHeight: 28)
                        .background { if v == value { RoundedRectangle(cornerRadius: 8).fill(UI.surface).shadow(color: .black.opacity(0.1), radius: 2, y: 1) } }.contentShape(Rectangle())
                }.buttonStyle(.plain).accessibilityAddTraits(v == value ? .isSelected : [])
            }
        }.padding(3).background(UI.soft, in: RoundedRectangle(cornerRadius: 11)).overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(UI.border))
    }
}

/// The disk as one bar: what may go (blue), large files to look at (pale blue), the rest in use (grey), free (empty)
struct DiskBar: View {
    @EnvironmentObject var model: Model
    let report: DiskReport
    var body: some View {
        let safe = report.items(.safe).reduce(0) { $0 + $1.bytes }, review = report.items(.review).reduce(0) { $0 + $1.bytes }
        let all = Double(max(1, report.total)), rest = max(0, report.used - safe - review)
        VStack(alignment: .leading, spacing: 9) {
            GeometryReader { g in
                HStack(spacing: 2) {
                    UI.accent.frame(width: max(3, g.size.width * Double(safe) / all))
                    UI.accent.opacity(0.35).frame(width: max(0, g.size.width * Double(review) / all))
                    UI.borderStrong.frame(width: max(0, g.size.width * Double(rest) / all - 6))
                    UI.soft
                }.clipShape(RoundedRectangle(cornerRadius: 6))
            }.frame(height: 14)
            let keys = [(UI.accent, t("지워도 됨", "May go"), safe), (UI.accent.opacity(0.35), t("큰 파일·폴더", "Large files"), review), (UI.borderStrong, t("쓰는 중", "In use"), rest), (UI.soft, t("빈 공간", "Free"), report.free)]
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 14) { ForEach(0..<4, id: \.self) { key(keys[$0]) } }
                Grid(alignment: .leading, horizontalSpacing: 22, verticalSpacing: 5) {
                    GridRow { key(keys[0]); key(keys[1]) }
                    GridRow { key(keys[2]); key(keys[3]) }
                }
            }
            if model.swap.bytes >= 500_000_000 {
                (Text(t("‘쓰는 중’에 스왑 ", "“In use” includes ")) + Text(sizeText(model.swap.bytes)).fontWeight(.semibold).foregroundColor(UI.text)
                    + Text(t("가 들어 있습니다. 메모리가 모자라 디스크를 대신 쓰는 양이고, 재시동하면 줄어듭니다.", " of swap: disk used in place of memory. It shrinks after a restart.")))
                    .font(.system(size: 11.5)).foregroundStyle(UI.muted).fixedSize(horizontal: false, vertical: true)
            }
        }.accessibilityElement(children: .combine)
    }
    private func key(_ k: (Color, String, Int64)) -> some View {
        let (c, name, bytes) = k
        return HStack(spacing: 5) {
            RoundedRectangle(cornerRadius: 3).fill(c).overlay(RoundedRectangle(cornerRadius: 3).strokeBorder(UI.border)).frame(width: 10, height: 10)
            Text(name).foregroundStyle(UI.muted); Text(sizeText(bytes)).fontWeight(.semibold).foregroundStyle(UI.text).monospacedDigit()
        }.font(.system(size: 11.5)).lineLimit(1).fixedSize()
    }
}

/// The icon of an app. macOS takes up to half a second to find one and a tenth to paint it the first time, so the page does not wait for it:
/// a quiet square stands there until it has come.
struct AppIcon: View {
    let path: String
    @State private var image: NSImage?
    var body: some View {
        Group {
            if let i = image ?? Self.known.object(forKey: path as NSString) { Image(nsImage: i).resizable().scaledToFit() }
            else { RoundedRectangle(cornerRadius: 6).fill(UI.soft) }
        }.task(id: path) { image = await Self.fetch(path) }
    }

    nonisolated(unsafe) private static let known = { let c = NSCache<NSString, NSImage>(); c.countLimit = 200; return c }()
    private nonisolated static let line = DispatchQueue(label: "icons", qos: .userInitiated)
    private nonisolated static func fetch(_ path: String) async -> NSImage {
        if let i = known.object(forKey: path as NSString) { return i }
        return await withCheckedContinuation { done in
            line.async {
                let icon = NSWorkspace.shared.icon(forFile: path), small = NSImage(size: NSSize(width: 24, height: 24))
                if let r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 48, pixelsHigh: 48, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) {
                    r.size = small.size
                    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: r)
                    icon.draw(in: NSRect(origin: .zero, size: small.size)); NSGraphicsContext.restoreGraphicsState()
                    small.addRepresentation(r)
                }
                known.setObject(small, forKey: path as NSString); done.resume(returning: small)
            }
        }
    }
}
