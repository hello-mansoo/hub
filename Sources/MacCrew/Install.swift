import AppKit
import MacCrewCore

/// Somebody opened MacCrew straight from the download instead of dragging it into Applications. It offers to do that itself.
/// Left where it is, macOS runs it from a hidden copy, and "Open at login" and the permission would point at a file that is gone tomorrow.
enum Install {
    /// The place MacCrew belongs in: over one that is there already, otherwise where every Mac app goes
    static var target: String {
        let all = ["/Applications", CrewPaths.home + "/Applications"].map { $0 + "/MacCrew.app" }
        return all.first { FileManager.default.fileExists(atPath: $0) } ?? (FileManager.default.isWritableFile(atPath: "/Applications") ? all[0] : all[1])
    }
    /// From a download: a disk image, the Downloads folder, or the hidden copy macOS makes of an app that was never moved
    static func loose(_ path: String) -> Bool {
        path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/") || path.hasPrefix(CrewPaths.home + "/Downloads/") || path.hasPrefix(CrewPaths.home + "/Desktop/")
    }

    /// true when a copy in Applications takes over and this one should end
    @MainActor static func offer() -> Bool {
        let here = Bundle.main.bundlePath
        guard loose(here) else { return false }
        let to = target, old = Bundle(path: to)?.infoDictionary?["CFBundleShortVersionString"] as? String
        let a = NSAlert()
        a.messageText = old == nil ? t("MacCrew를 응용 프로그램 폴더에 넣을까요?", "Move MacCrew to the Applications folder?") : t("새 버전으로 바꿀까요?", "Replace the older version?")
        a.informativeText = old.map { t("\($0)이 설치되어 있습니다. \(Shared.version)으로 바꿉니다. 설정은 그대로 남습니다.", "\($0) is installed. This is \(Shared.version). Your settings stay.") }
            ?? t("넣어 두면 내려받은 파일을 지워도 되고, 로그인할 때 저절로 열 수 있습니다.", "Then you can delete the download, and MacCrew can open by itself at login.")
        a.addButton(withTitle: old == nil ? t("넣고 열기", "Move and open") : t("바꾸기", "Replace"))
        a.addButton(withTitle: t("설치하지 않고 열기", "Open without installing"))
        front(a)
        guard a.runModal() == .alertFirstButtonReturn else { return false }
        do { try put(here, to) } catch {
            let e = NSAlert(); e.alertStyle = .warning
            e.messageText = t("옮기지 못했습니다", "Could not move it"); e.informativeText = t("MacCrew 아이콘을 응용 프로그램 폴더로 직접 끌어다 놓으세요. ", "Drag the MacCrew icon into the Applications folder yourself. ") + error.localizedDescription
            e.addButton(withTitle: t("확인", "Done")); e.addButton(withTitle: t("문제 알리기", "Report"))
            Problems.note("Install", error.localizedDescription)
            front(e); if e.runModal() == .alertSecondButtonReturn { NSWorkspace.shared.open(Problems.mail(Words("설치", "Install"), error.localizedDescription).url) }
            return false
        }
        open(to, putAway: here.hasPrefix("/Volumes/") ? here.split(separator: "/").prefix(2).joined(separator: "/") : "")
        return true
    }

    /// Opens that copy as soon as this one has ended, and puts the disk image away
    static func open(_ app: String, putAway volume: String = "", with args: [String] = []) {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; app=$2; volume=$3; shift 3; /usr/bin/open \"$app\" --args \"$@\"; [ -z \"$volume\" ] || { sleep 2; /usr/sbin/diskutil eject \"/$volume\"; }", "sh", "\(getpid())", app, volume] + args
        p.standardOutput = nil; p.standardError = nil
        try? p.run()
    }

    /// Fetches version v, puts it where MacCrew is and has it opened. This one should end then.
    static func update(to v: String) async throws {
        let app = try await Updates.fetch(v); defer { try? FileManager.default.removeItem(atPath: (app as NSString).deletingLastPathComponent) }
        let here = Bundle.main.bundlePath, to = loose(here) ? target : here
        try put(app, to) { try Updates.check($0, v) }
        open(to, with: ["--updated"])
    }

    /// An app without an icon in the Dock is not brought forward when it is opened, and the question would hide behind the window of the disk image
    @MainActor static func front(_ a: NSAlert) {
        NSApp.setActivationPolicy(.regular); a.layout(); a.window.level = .modalPanel; a.window.center(); a.window.orderFrontRegardless()
        RunLoop.main.perform(inModes: [.modalPanel]) { MainActor.assumeIsolated { NSApp.activate(); a.window.makeKeyAndOrderFront(nil) } }
    }

    /// The new one is complete before the old one goes
    static func put(_ from: String, _ to: String, check: (String) throws -> Void = { _ in }) throws {
        let f = FileManager.default, folder = (to as NSString).deletingLastPathComponent
        try f.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let new = folder + "/.MacCrew-\(getpid()).app"
        defer { try? f.removeItem(atPath: new) }
        try f.copyItem(atPath: from, toPath: new)
        try check(new)
        for other in NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "") where other.processIdentifier != getpid() {
            other.terminate()
            for _ in 0..<40 where !other.isTerminated { usleep(100_000) }
        }
        // macOS has just asked about this download and the person said yes; it need not ask about the copy again
        _ = Shell.run("/usr/bin/xattr", ["-dr", "com.apple.quarantine", new])
        if f.fileExists(atPath: to) { _ = try f.replaceItemAt(URL(fileURLWithPath: to), withItemAt: URL(fileURLWithPath: new)) } else { try f.moveItem(atPath: new, toPath: to) }
    }
}
