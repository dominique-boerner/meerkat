// Renders the icons of Meerkat on macOS from the logo. Run it from the root of the repository when the
// logo changes:
//   swift tools/MacIcons/generate.swift
// It writes two files that are kept in the repository: build/macos/Meerkat.icns, the icon of Meerkat.app
// for build/Publish-MacOS.sh, and src/Meerkat.Platform.MacOS/Assets/MenuBarIcon.png, the icon in the menu
// bar, which macOS colours to suit the menu bar as it does with every template image.
import AppKit

let root = FileManager.default.currentDirectoryPath
let logo = URL(fileURLWithPath: "\(root)/assets/logo/meerkat-tile.svg")
guard let image = NSImage(contentsOf: logo) else {
    FileHandle.standardError.write("Cannot read \(logo.path)\n".data(using: .utf8)!)
    exit(1)
}

let iconset = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("Meerkat.iconset")
try? FileManager.default.removeItem(at: iconset)
try FileManager.default.createDirectory(at: iconset, withIntermediateDirectories: true)

// The tile of the logo fills its square; an app icon of macOS leaves a margin of about a tenth around it.
func write(_ pixels: Int, _ name: String) throws {
    let bitmap = NSBitmapImageRep(
        bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4,
        hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
    let margin = Double(pixels) * 0.1
    image.draw(in: NSRect(x: margin, y: margin, width: Double(pixels) - 2 * margin, height: Double(pixels) - 2 * margin))
    NSGraphicsContext.restoreGraphicsState()
    try bitmap.representation(using: .png, properties: [:])!.write(to: iconset.appendingPathComponent(name))
}

for size in [16, 32, 128, 256, 512] {
    try write(size, "icon_\(size)x\(size).png")
    try write(size * 2, "icon_\(size)x\(size)@2x.png")
}

let iconutil = Process()
iconutil.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
iconutil.arguments = ["--convert", "icns", "--output", "\(root)/build/macos/Meerkat.icns", iconset.path]
try iconutil.run()
iconutil.waitUntilExit()
if iconutil.terminationStatus != 0 {
    exit(iconutil.terminationStatus)
}

// The menu bar icon: the outline of the logo alone, with lines strong enough for 18 points. Only its
// shape counts; macOS fills it with the colour of the menu bar.
let outline = try String(contentsOfFile: "\(root)/assets/logo/meerkat-mono-dark.svg", encoding: .utf8)
    .replacingOccurrences(of: "stroke-width=\"4.5\"", with: "stroke-width=\"8\"")
    .replacingOccurrences(of: "r=\"2.2\"", with: "r=\"4.5\"")
let outlineFile = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("meerkat-menubar.svg")
try outline.write(to: outlineFile, atomically: true, encoding: .utf8)
guard let glyph = NSImage(contentsOf: outlineFile) else {
    FileHandle.standardError.write("Cannot read the outline of the logo\n".data(using: .utf8)!)
    exit(1)
}

// 18 points at twice the density, which is what a Retina display shows; macOS scales it down elsewhere.
let pixels = 36
let bitmap = NSBitmapImageRep(
    bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4,
    hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
NSGraphicsContext.saveGraphicsState()
NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
glyph.draw(in: NSRect(x: 0, y: 0, width: pixels, height: pixels))
NSGraphicsContext.restoreGraphicsState()
try bitmap.representation(using: .png, properties: [:])!
    .write(to: URL(fileURLWithPath: "\(root)/src/Meerkat.Platform.MacOS/Assets/MenuBarIcon.png"))
