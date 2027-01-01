import AppKit
import Combine
import MacCrewCore
import SwiftUI

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSPopoverDelegate, NSWindowDelegate {
    let model: Model
    private var item: NSStatusItem?
    private let popover = NSPopover()
    private var window: NSWindow?
    private var closedAt = Date.distantPast

    init(model: Model) { self.model = model }

    func applicationDidFinishLaunching(_ n: Notification) {
        if !model.demo && Install.offer() { exit(0) }
        // One MacCrew is enough: two icons confuse, and two would both look after the lid. The one already running shows its window.
        if !model.demo, let other = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "").first(where: { $0.processIdentifier != getpid() && $0.activationPolicy != .prohibited }), let url = other.bundleURL {
            NSWorkspace.shared.openApplication(at: url, configuration: .init()) { _, _ in DispatchQueue.main.async { exit(0) } }
            return
        }
        makeMenu()
        popover.behavior = .transient
        popover.delegate = self
        let host = NSHostingController(rootView: PopoverView { [weak self] in self?.showWindow() }.environmentObject(model))
        host.sizingOptions = .preferredContentSize
        popover.contentViewController = host
        model.changed = { [weak self] in self?.drawIcon() }
        drawIcon()
        // Opened by macOS at login: stay in the menu bar. Opened by a person: show the window, icon or no icon.
        let event = NSAppleEventManager.shared().currentAppleEvent
        let atLogin = event?.eventID == kAEOpenApplication && event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if !atLogin && !CommandLine.arguments.contains("--quiet") { showWindow() }
        if CommandLine.arguments.contains("--try") { Task { await tryOut() } }
    }

    /// `MacCrew --try`: the real icon, panel and window with the made-up Mac. `--mouse` moves the real mouse to click, so not on a Mac in use.
    private func tryOut() async {
        var bad = false
        func say(_ name: String, _ ok: Bool) { print(ok ? "✔" : "✘", name); if !ok { bad = true } }
        func rest(_ s: Double = 1) async { try? await Task.sleep(for: .seconds(s)) }
        let mouse = CommandLine.arguments.contains("--mouse") && CGPreflightPostEventAccess()
        func click(_ right: Bool = false) {
            guard let b = item?.button, let w = b.window else { return }
            if !mouse { if !right { b.performClick(nil) } else { showMenu() }; return }
            let f = w.convertToScreen(b.convert(b.bounds, to: nil)), at = CGPoint(x: f.midX, y: (NSScreen.screens.first?.frame.maxY ?? 0) - f.midY)
            for type in right ? [CGEventType.rightMouseDown, .rightMouseUp] : [.leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: at, mouseButton: right ? .right : .left)?.post(tap: .cghidEventTap); usleep(60_000) }
        }
        await rest(2)
        print("macOS \(SelfCheck.system), clicks by \(mouse ? "mouse events" : "the button itself")")
        say("the window is open", window?.isVisible == true)
        let f = item?.button?.window?.frame ?? .zero
        say("the icon is in the menu bar (\(Int(f.minX)), \(Int(f.minY)), \(Int(f.width)) wide)", f.width > 10 && NSScreen.screens.contains { $0.frame.intersects(f) })
        click(); await rest(); say("a left click opens the panel", popover.isShown)
        click(); await rest(); say("the next click closes it", !popover.isShown)
        click(); await rest(); say("and opens it again", popover.isShown); popover.performClose(nil); await rest()
        nonisolated(unsafe) var menu: NSMenu?
        let seen = NotificationCenter.default.addObserver(forName: NSMenu.didBeginTrackingNotification, object: nil, queue: nil) { n in MainActor.assumeIsolated { menu = n.object as? NSMenu; menu?.perform(#selector(NSMenu.cancelTracking), with: nil, afterDelay: 0.3, inModes: [.eventTracking]) } }
        click(true); await rest(1.5); say("a right click opens the menu", menu?.items.count == 3); NotificationCenter.default.removeObserver(seen)
        window?.close(); await rest(0.5); say("closing the window leaves MacCrew running", window?.isVisible == false && NSApp.activationPolicy() == .accessory)
        model.showIcon = false; await rest(0.5); say("the icon can be hidden", item == nil)
        _ = applicationShouldHandleReopen(NSApp, hasVisibleWindows: false); await rest(0.5); say("opening the app again brings the window", window?.isVisible == true)
        model.showIcon = true; await rest(0.5); say("the icon comes back", item?.button?.window != nil)
        exit(bad ? 1 : 0)
    }

    /// Opening the app again is the way back when the icon is hidden, by the setting, by the notch or by macOS
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool { showWindow(); return true }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func applicationWillTerminate(_ n: Notification) { if !model.demo { LidAwake.turnOff() } }

    // MARK: menu bar

    private func drawIcon() {
        guard model.showIcon else { if let i = item { NSStatusBar.system.removeStatusItem(i); item = nil }; return }
        if item == nil {
            let i = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
            i.autosaveName = "maccrew"
            // The button itself takes both clicks and no menu is attached: on macOS 27 an attached menu swallows the left click
            i.button?.target = self
            i.button?.action = #selector(clicked)
            i.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
            i.button?.imagePosition = .imageLeading
            i.button?.font = .monospacedDigitSystemFont(ofSize: 12, weight: .medium)
            item = i
        }
        let awake = model.power.sleepDisabled || model.screenOn
        let image = UI.image(awake ? "menu-on" : "menu-off")
        image.size = NSSize(width: 18, height: 18); image.isTemplate = true
        item?.button?.image = image
        item?.button?.title = model.demo ? " Demo" : model.showFree ? " " + sizeText(model.free).replacingOccurrences(of: "\\.\\dGB", with: "GB", options: .regularExpression) : ""
        item?.button?.setAccessibilityLabel(t("MacCrew, \(sizeText(model.free)) 남음", "MacCrew, \(sizeText(model.free)) free"))
    }

    @objc private func clicked() {
        if NSApp.currentEvent?.type == .rightMouseUp || NSApp.currentEvent?.modifierFlags.contains(.control) == true { return showMenu() }
        // A click on the icon closes an open popover first; the same click must not open it again
        if popover.isShown { popover.performClose(nil); return }
        if Date().timeIntervalSince(closedAt) < 0.25 { return }
        guard let button = item?.button else { return }
        model.appeared()
        popover.show(relativeTo: button.bounds, of: button, preferredEdge: .minY)
        popover.contentViewController?.view.window?.makeKey()
    }
    func popoverDidClose(_ n: Notification) { closedAt = Date(); model.confirming = false }

    private func showMenu() {
        let menu = NSMenu()
        menu.addItem(withTitle: t("MacCrew 열기", "Open MacCrew"), action: #selector(showWindow), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: t("MacCrew 종료", "Quit MacCrew"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        if let b = item?.button { menu.popUp(positioning: nil, at: NSPoint(x: 0, y: b.bounds.height + 5), in: b) }
    }

    // MARK: window

    @objc func showWindow() {
        popover.performClose(nil)
        if window == nil {
            let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1040, height: 740), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
            w.title = "MacCrew"; w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden
            w.minSize = NSSize(width: 860, height: 560)
            w.isReleasedWhenClosed = false
            w.contentView = NSHostingView(rootView: WindowView().environmentObject(model))
            w.delegate = self
            w.center(); w.setFrameAutosaveName("maccrew")
            window = w
        }
        // A Dock icon only while there is a window
        NSApp.setActivationPolicy(.regular)
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate()
        model.appeared()
    }
    func windowWillClose(_ n: Notification) { NSApp.setActivationPolicy(.accessory) }

    private func makeMenu() {
        let bar = NSMenu()
        func add(_ title: String, _ items: [(String, Selector, String)]) {
            let m = NSMenu(title: title)
            for (name, action, key) in items { m.addItem(withTitle: name, action: action, keyEquivalent: key) }
            let i = NSMenuItem(); i.submenu = m; bar.addItem(i)
        }
        add("MacCrew", [(t("MacCrew 가리기", "Hide MacCrew"), #selector(NSApplication.hide(_:)), "h"), (t("MacCrew 종료", "Quit MacCrew"), #selector(NSApplication.terminate(_:)), "q")])
        add(t("편집", "Edit"), [(t("복사", "Copy"), #selector(NSText.copy(_:)), "c")])
        add(t("윈도우", "Window"), [(t("닫기", "Close"), #selector(NSWindow.performClose(_:)), "w"), (t("최소화", "Minimize"), #selector(NSWindow.performMiniaturize(_:)), "m")])
        NSApp.mainMenu = bar
    }
}
