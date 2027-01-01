// Draws the pictures of the Windows app from Resources/*.svg, with AppKit as on the Mac: swift scripts/windows-art.swift (run on a Mac, results are committed)
import AppKit
let from = "Resources/", to = "windows/Art/"
func draw(_ name: String, _ w: Int, white: Bool = false) -> Data {
    let image = NSImage(contentsOfFile: from + name + ".svg")!, h = Int((Double(w) * image.size.height / image.size.width).rounded())
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: w, pixelsHigh: h, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let all = NSRect(x: 0, y: 0, width: w, height: h)
    image.draw(in: all)
    if white { NSColor.white.set(); all.fill(using: .sourceIn) }
    return rep.representation(using: .png, properties: [:])!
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
for state in ["on", "off"] { for (ground, white) in [("dark", true), ("light", false)] { try icon("tray-\(state)-\(ground).ico", [16, 20, 24, 32, 40, 48]) { draw("menu-" + state, $0, white: white) } } }
