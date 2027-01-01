import AppKit
import CrewKit
import CrewUI
import MacCrewCore
import SwiftUI

/// Colours, sizes and building blocks are crewkit's (`UI`, `Card`, `Row` …), the same in every app of the family. Here is what only MacCrew has.
extension UI {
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
