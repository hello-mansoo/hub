// Draws the picture behind the icons of the disk image: swift scripts/dmg-back.swift <out.tiff>
// After a change of sizes here, run scripts/dmg-layout.py too: it holds the places of the icons.
import AppKit
let size = NSSize(width: 640, height: 440)
func colour(_ hex: UInt32) -> NSColor { NSColor(srgbRed: CGFloat(hex >> 16 & 255) / 255, green: CGFloat(hex >> 8 & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: 1) }
func draw(_ scale: CGFloat) -> NSBitmapImageRep {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size.width * scale), pixelsHigh: Int(size.height * scale), bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    rep.size = size
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    colour(0xf6f8fb).setFill(); NSRect(origin: .zero, size: size).fill()
    colour(0xd5dfec).setFill()
    for x in stride(from: 11.0, to: size.width, by: 22) { for y in stride(from: 11.0, to: size.height, by: 22) where y > 340 || y < 96 { NSBezierPath(ovalIn: NSRect(x: x - 1, y: y - 1, width: 2, height: 2)).fill() } }
    func text(_ s: String, _ y: CGFloat, _ font: NSFont, _ c: UInt32) {
        let a = NSAttributedString(string: s, attributes: [.font: font, .foregroundColor: colour(c)]), w = a.size()
        let box = NSRect(x: (size.width - w.width) / 2 - 10, y: y - 2, width: w.width + 20, height: w.height + 4)
        colour(0xf6f8fb).setFill(); NSBezierPath(roundedRect: box, xRadius: 6, yRadius: 6).fill()
        a.draw(at: NSPoint(x: box.minX + 10, y: y))
    }
    text("MacCrew를 응용 프로그램 폴더로 끌어다 놓으세요", 386, .systemFont(ofSize: 19, weight: .bold), 0x111827)
    text("Drag MacCrew into the Applications folder", 364, .systemFont(ofSize: 13), 0x5f6b7a)
    // Under the names of the icons: Finder writes them in white on a Mac in dark mode and in black otherwise, and both can be read on this
    for x in [170.0, 470.0] { colour(0x6b86ad).setFill(); NSBezierPath(roundedRect: NSRect(x: x - 62, y: 136, width: 124, height: 24), xRadius: 12, yRadius: 12).fill() }
    let arrow = NSBezierPath(); arrow.lineWidth = 7; arrow.lineCapStyle = .round; arrow.lineJoinStyle = .round
    arrow.move(to: NSPoint(x: 272, y: 222)); arrow.line(to: NSPoint(x: 366, y: 222)); arrow.move(to: NSPoint(x: 342, y: 246)); arrow.line(to: NSPoint(x: 367, y: 222)); arrow.line(to: NSPoint(x: 342, y: 198))
    colour(0x3182f6).setStroke(); arrow.stroke()
    text("처음 열 때 막히면: 시스템 설정 › 개인정보 보호 및 보안 › 아래쪽의 ‘그래도 열기’", 62, .systemFont(ofSize: 12.5, weight: .semibold), 0x111827)
    text("If macOS stops it the first time: System Settings › Privacy & Security › Open Anyway", 40, .systemFont(ofSize: 12), 0x5f6b7a)
    NSGraphicsContext.current = nil
    return rep
}
try! NSBitmapImageRep.representationOfImageReps(in: [draw(1), draw(2)], using: .tiff, properties: [.compressionMethod: NSBitmapImageRep.TIFFCompression.lzw.rawValue])!.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
