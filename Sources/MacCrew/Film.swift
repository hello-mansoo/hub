import AppKit
import MacCrewCore
import SwiftUI

/// Takes the pictures of the README from the real screens with the made-up Mac: `MacCrew --film <folder> [--dark] [--korean]`.
/// It draws into windows nobody sees, so nothing of this Mac can get into a picture.
@MainActor enum Film {
    static func run(_ folder: String, dark: Bool, english: Bool) {
        NSApp.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        Words.english = english
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let m = Model(demo: true)
        m.english = english
        var n = 0
        func shoot(_ name: String, _ view: some View, _ size: NSSize?) {
            let host = NSHostingView(rootView: AnyView(view.environmentObject(m)))
            let w = NSWindow(contentRect: NSRect(origin: NSPoint(x: -5000, y: -5000), size: size ?? host.fittingSize), styleMask: .borderless, backing: .buffered, defer: false)
            w.contentView = host; w.orderBack(nil)
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.35))
            host.layoutSubtreeIfNeeded()
            let rep = host.bitmapImageRepForCachingDisplay(in: host.bounds)!
            host.cacheDisplay(in: host.bounds, to: rep)
            try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: folder + "/" + name + ".png"))
            w.orderOut(nil)
        }
        let window = NSSize(width: 1040, height: 740)
        func step(_ name: String) { n += 1; shoot(String(format: "%02d-", n) + name, WindowView(), window) }
        shoot("popover", PopoverView {}, nil)
        m.page = .home; step("home")
        m.newest = "9.0.0"; shoot("update", WindowView(), window); shoot("update-popover", PopoverView {}, nil); m.page = .settings; shoot("update-settings", WindowView(), window); m.newest = nil
        m.page = .disk; step("disk")
        let projects = m.items(.safe).first { $0.id == "idle-modules" }!
        m.unfolded = [projects.id]; m.toggle(projects.pieces[2], of: projects); shoot("projects", WindowView(), window)
        m.unfolded = []; m.toggle(projects)
        m.confirming = true; step("confirm")
        let chosen = m.chosen
        m.confirming = false; m.cleaning = chosen.first?.title; step("cleaning")
        Demo.finish(m, chosen); step("cleaned")
        m.outcome = nil; m.page = .battery; step("battery")
        m.setBanks(m.banks, false); step("banks-off")
        m.page = .awake; step("awake-off")
        m.hours = 3; m.setLid(true); step("awake-on")
        m.page = .programs; step("programs")
        m.page = .settings; step("settings")
    }
}
