// Puts pictures into one GIF: swift scripts/make-gif.swift <width> <out.gif> <seconds>:<in.png>...
import AppKit
import ImageIO
import UniformTypeIdentifiers
let a = CommandLine.arguments, width = Int(a[1])!
let frames = a.dropFirst(3).map { arg -> (Double, CGImage) in
    let parts = arg.split(separator: ":", maxSplits: 1)
    let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: String(parts[1])) as CFURL, nil)!
    return (Double(parts[0])!, CGImageSourceCreateImageAtIndex(source, 0, nil)!)
}
// Every picture sits in the middle of the same ground, so the menu bar panel and the window fit one film
let height = Int(Double(width) * Double(frames.last!.1.height) / Double(frames.last!.1.width))
let out = CGImageDestinationCreateWithURL(URL(fileURLWithPath: a[2]) as CFURL, UTType.gif.identifier as CFString, frames.count, nil)!
CGImageDestinationSetProperties(out, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
for (seconds, image) in frames {
    let c = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!
    c.setFillColor(CGColor(srgbRed: 0.859, green: 0.89, blue: 0.933, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: width, height: height))
    c.interpolationQuality = .high
    let room = image.width < image.height ? 0.94 : 1, k = min(Double(width) / Double(image.width), Double(height) / Double(image.height)) * room
    let w = Double(image.width) * k, h = Double(image.height) * k
    c.draw(image, in: CGRect(x: (Double(width) - w) / 2, y: (Double(height) - h) / 2, width: w, height: h))
    CGImageDestinationAddImage(out, c.makeImage()!, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFUnclampedDelayTime: seconds]] as CFDictionary)
}
guard CGImageDestinationFinalize(out) else { fatalError("the GIF could not be written") }
