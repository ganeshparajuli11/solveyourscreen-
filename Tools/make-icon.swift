// Draws the app icon (a red record dot on a dark rounded square) into an .iconset folder.
// Usage: swift Tools/make-icon.swift <output.iconset>   then: iconutil -c icns <output.iconset>
import AppKit

let out = URL(fileURLWithPath: CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "AppIcon.iconset")
try? FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)

func draw(size: Int) -> Data {
    let s = CGFloat(size)
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size,
                               bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                               colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let ctx = NSGraphicsContext.current!.cgContext

    // macOS icon grid: the rounded square fills ~80% of the canvas.
    let inset = s * 0.1
    let body = CGRect(x: inset, y: inset, width: s - inset * 2, height: s - inset * 2)
    let radius = body.width * 0.225

    // Soft drop shadow.
    ctx.saveGState()
    ctx.setShadow(offset: CGSize(width: 0, height: -s * 0.01), blur: s * 0.03,
                  color: NSColor.black.withAlphaComponent(0.35).cgColor)
    let path = CGPath(roundedRect: body, cornerWidth: radius, cornerHeight: radius, transform: nil)
    ctx.addPath(path)
    ctx.setFillColor(NSColor(white: 0.1, alpha: 1).cgColor)
    ctx.fillPath()
    ctx.restoreGState()

    // Subtle vertical gradient on the square.
    ctx.saveGState()
    ctx.addPath(path)
    ctx.clip()
    let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
        NSColor(white: 0.22, alpha: 1).cgColor, NSColor(white: 0.07, alpha: 1).cgColor
    ] as CFArray, locations: [0, 1])!
    ctx.drawLinearGradient(gradient, start: CGPoint(x: 0, y: body.maxY), end: CGPoint(x: 0, y: body.minY), options: [])
    ctx.restoreGState()

    // Script lines (teleprompter hint) at the top.
    ctx.setFillColor(NSColor.white.withAlphaComponent(0.28).cgColor)
    let lineH = body.height * 0.045
    for (i, w) in [0.5, 0.36].enumerated() {
        let lw = body.width * w
        let y = body.maxY - body.height * (0.2 + Double(i) * 0.1)
        let r = CGRect(x: body.midX - lw / 2, y: y, width: lw, height: lineH)
        ctx.addPath(CGPath(roundedRect: r, cornerWidth: lineH / 2, cornerHeight: lineH / 2, transform: nil))
        ctx.fillPath()
    }

    // Record dot with a white ring.
    let d = body.width * 0.42
    let center = CGPoint(x: body.midX, y: body.minY + body.height * 0.4)
    let ring = CGRect(x: center.x - d / 2, y: center.y - d / 2, width: d, height: d)
    ctx.setFillColor(NSColor.white.withAlphaComponent(0.92).cgColor)
    ctx.fillEllipse(in: ring)
    let dot = ring.insetBy(dx: d * 0.1, dy: d * 0.1)
    ctx.saveGState()
    ctx.addEllipse(in: dot)
    ctx.clip()
    let red = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
        NSColor(red: 1, green: 0.33, blue: 0.3, alpha: 1).cgColor,
        NSColor(red: 0.86, green: 0.1, blue: 0.12, alpha: 1).cgColor
    ] as CFArray, locations: [0, 1])!
    ctx.drawLinearGradient(red, start: CGPoint(x: 0, y: dot.maxY), end: CGPoint(x: 0, y: dot.minY), options: [])
    ctx.restoreGState()

    NSGraphicsContext.restoreGraphicsState()
    return rep.representation(using: .png, properties: [:])!
}

for base in [16, 32, 128, 256, 512] {
    try! draw(size: base).write(to: out.appendingPathComponent("icon_\(base)x\(base).png"))
    try! draw(size: base * 2).write(to: out.appendingPathComponent("icon_\(base)x\(base)@2x.png"))
}
print("Wrote \(out.path)")
