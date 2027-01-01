// Draws SVG files with AppKit, the way the app does: swift scripts/render.swift <size> <out.png> <in.svg>...
import AppKit
let a = CommandLine.arguments, size = CGFloat(Double(a[1])!), files = a.dropFirst(3)
let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size) * files.count, pixelsHigh: Int(size), bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
for (i, f) in files.enumerated() {
    let image = NSImage(contentsOfFile: f)!, k = min(size / image.size.width, size / image.size.height)
    image.draw(in: NSRect(x: CGFloat(i) * size + (size - image.size.width * k) / 2, y: 0, width: image.size.width * k, height: image.size.height * k))
}
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: a[2]))
