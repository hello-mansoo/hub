// Draws the pictures of the Windows app from Resources/*.svg, with AppKit as on the Mac: swift scripts/windows-art.swift (run on a Mac, results are committed)
import AppKit
let from = "Resources/", to = "windows/Art/"
/// dot: the small blue mark that says something is kept awake, with a gap around it so that it stays apart from the lines
func draw(_ name: String, _ w: Int, white: Bool = false, dot: NSColor? = nil) -> Data {
    let image = NSImage(contentsOfFile: from + name + ".svg")!, h = Int((Double(w) * image.size.height / image.size.width).rounded())
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: w, pixelsHigh: h, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let all = NSRect(x: 0, y: 0, width: w, height: h)
    image.draw(in: all)
    if white { NSColor.white.set(); all.fill(using: .sourceIn) }
    if let dot {
        let d = (Double(w) * 0.33).rounded(), gap = max(1, Double(w) / 20), at = NSRect(x: Double(w) - d, y: 0, width: d, height: d)
        NSGraphicsContext.current!.compositingOperation = .clear; NSBezierPath(ovalIn: at.insetBy(dx: -gap, dy: -gap)).fill()
        NSGraphicsContext.current!.compositingOperation = .sourceOver; dot.setFill(); NSBezierPath(ovalIn: at).fill()
    }
    return rep.representation(using: .png, properties: [:])!
}
/// The blue of shared/theme.json
func accent(dark: Bool) -> NSColor {
    let theme = try! JSONSerialization.jsonObject(with: Data(contentsOf: URL(fileURLWithPath: "shared/theme.json"))) as! [String: Any], v = UInt32((theme["accent"] as! [String])[dark ? 1 : 0], radix: 16)!
    return NSColor(srgbRed: CGFloat(v >> 16 & 255) / 255, green: CGFloat(v >> 8 & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: 1)
}
/// An .ico is a list of pictures; since Windows Vista they may be PNG
func icon(_ file: String, _ sizes: [Int], _ make: (Int) -> Data) throws {
    let pictures = sizes.map { ($0, make($0)) }
    var out = Data()
    func put(_ v: Int, _ bytes: Int) { for i in 0..<bytes { out.append(UInt8(v >> (8 * i) & 255)) } }
    put(0, 2); put(1, 2); put(pictures.count, 2)
    var at = 6 + 16 * pictures.count
    for (n, p) in pictures { put(n & 255, 1); put(n & 255, 1); put(0, 2); put(1, 2); put(32, 2); put(p.count, 4); put(at, 4); at += p.count }
    for (_, p) in pictures { out.append(p) }
    try out.write(to: URL(fileURLWithPath: to + file))
}
for (name, width) in [("broom", 336), ("awake", 336), ("asleep", 240), ("icon", 128)] { try draw(name, width).write(to: URL(fileURLWithPath: to + name + ".png")) }
try icon("app.ico", [16, 20, 24, 32, 40, 48, 64, 128, 256]) { draw("icon", $0) }
for state in ["on", "off"] { for (ground, white) in [("dark", true), ("light", false)] { try icon("tray-\(state)-\(ground).ico", [16, 20, 24, 32, 40, 48]) { draw("menu-" + state, $0, white: white, dot: state == "on" ? accent(dark: white) : nil) } } }
