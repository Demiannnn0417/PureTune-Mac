import AppKit
import Foundation

func renderIcon(pixelSize: Int) -> Data {
    let size = CGFloat(pixelSize)
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixelSize, pixelsHigh: pixelSize,
                               bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                               colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    NSGraphicsContext.current?.imageInterpolation = .high

    let full = NSRect(x: 0, y: 0, width: size, height: size)
    NSColor.clear.setFill()
    full.fill()
    let inset = full.insetBy(dx: size * 0.075, dy: size * 0.075)
    let radius = size * 0.225
    let shape = NSBezierPath(roundedRect: inset, xRadius: radius, yRadius: radius)
    let gradient = NSGradient(colors: [
        NSColor(srgbRed: 1.0, green: 0.24, blue: 0.36, alpha: 1.0),
        NSColor(srgbRed: 0.96, green: 0.17, blue: 0.28, alpha: 1.0),
        NSColor(srgbRed: 0.98, green: 0.42, blue: 0.34, alpha: 1.0)
    ])!
    gradient.draw(in: shape, angle: -52)

    shape.addClip()
    // Soft glass highlight in upper-left
    NSColor.white.withAlphaComponent(0.18).setFill()
    NSBezierPath(ovalIn: NSRect(x: inset.minX - size * 0.12, y: inset.midY + size * 0.08, width: size * 0.82, height: size * 0.72)).fill()
    // Deep warm glow bottom-right
    NSColor(srgbRed: 1.0, green: 0.72, blue: 0.42, alpha: 0.28).setFill()
    NSBezierPath(ovalIn: NSRect(x: inset.midX - size * 0.06, y: inset.minY - size * 0.18, width: size * 0.66, height: size * 0.62)).fill()

    // Music note glyph (SF Symbol if available, with vector fallback)
    if let symbol = NSImage(systemSymbolName: "music.note", accessibilityDescription: nil) {
        let cfg = NSImage.SymbolConfiguration(pointSize: size * 0.44, weight: .semibold)
        let configured = symbol.withSymbolConfiguration(cfg) ?? symbol
        let tinted = NSImage(size: configured.size)
        tinted.lockFocus()
        configured.draw(at: .zero, from: .zero, operation: .sourceOver, fraction: 1.0)
        NSColor.white.set()
        NSRect(origin: .zero, size: configured.size).fill(using: .sourceAtop)
        tinted.unlockFocus()
        let w = configured.size.width, h = configured.size.height
        tinted.draw(in: NSRect(x: (size - w) / 2, y: (size - h) / 2 - size * 0.01, width: w, height: h),
                    from: .zero, operation: .sourceOver, fraction: 1.0)
    }

    // Subtle top edge highlight
    shape.lineWidth = max(1.0, size * 0.012)
    NSColor.white.withAlphaComponent(0.28).setStroke()
    let inner = NSBezierPath(roundedRect: inset.insetBy(dx: shape.lineWidth / 2, dy: shape.lineWidth / 2), xRadius: radius, yRadius: radius)
    inner.stroke()
    NSGraphicsContext.restoreGraphicsState()
    return rep.representation(using: .png, properties: [:])!
}

let args = CommandLine.arguments
let outDir = args.count > 1 ? args[1] : "PureTuneForMac/Assets"
let fm = FileManager.default
try fm.createDirectory(atPath: outDir, withIntermediateDirectories: true)
try renderIcon(pixelSize: 1024).write(to: URL(fileURLWithPath: "\(outDir)/app-icon.png"))
try renderIcon(pixelSize: 88).write(to: URL(fileURLWithPath: "\(outDir)/tray.png"))

let iconset = "\(outDir)/AppIcon.iconset"
try? fm.removeItem(atPath: iconset)
try fm.createDirectory(atPath: iconset, withIntermediateDirectories: true)
for (name, px) in [("icon_16x16.png", 16), ("icon_16x16@2x.png", 32), ("icon_32x32.png", 32), ("icon_32x32@2x.png", 64),
                   ("icon_128x128.png", 128), ("icon_128x128@2x.png", 256), ("icon_256x256.png", 256),
                   ("icon_256x256@2x.png", 512), ("icon_512x512.png", 512), ("icon_512x512@2x.png", 1024)] {
    try renderIcon(pixelSize: px).write(to: URL(fileURLWithPath: "\(iconset)/\(name)"))
}
print("Icons written to \(outDir)")
