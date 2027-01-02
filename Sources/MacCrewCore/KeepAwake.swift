import CrewKit
import Foundation
import IOKit
import IOKit.ps
import IOKit.pwr_mgt

/// What the system says now, not what MacCrew asked for.
public struct PowerState: Equatable {
    /// `pmset disablesleep 1` is in force: closing the lid does not put the Mac to sleep
    public var sleepDisabled = false
    public var lidClosed = false
    public var onBattery = false
    public var batteryPercent: Int?
    public init() {}

    public static func read() -> PowerState {
        var s = PowerState()
        let root = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPMrootDomain"))
        if root != 0 {
            func flag(_ key: String) -> Bool? { IORegistryEntryCreateCFProperty(root, key as CFString, nil, 0)?.takeRetainedValue() as? Bool }
            // The registry key is not documented, so `pmset -g` answers if it ever goes away
            s.sleepDisabled = flag("SleepDisabled") ?? pmsetSaysDisabled(Shell.run("/usr/bin/pmset", ["-g"], timeout: 5).out)
            s.lidClosed = flag("AppleClamshellState") ?? false
            IOObjectRelease(root)
        }
        if let blob = IOPSCopyPowerSourcesInfo()?.takeRetainedValue() {
            s.onBattery = (IOPSGetProvidingPowerSourceType(blob)?.takeUnretainedValue() as String?) == kIOPSBatteryPowerValue
            for source in (IOPSCopyPowerSourcesList(blob)?.takeRetainedValue() as? [CFTypeRef]) ?? [] {
                guard let d = IOPSGetPowerSourceDescription(blob, source)?.takeUnretainedValue() as? [String: Any] else { continue }
                if let now = d[kIOPSCurrentCapacityKey] as? Int, let full = d[kIOPSMaxCapacityKey] as? Int, full > 0 { s.batteryPercent = now * 100 / full }
            }
        }
        return s
    }

    public static func pmsetSaysDisabled(_ out: String) -> Bool {
        out.split(separator: "\n").contains { line in
            let c = line.split(whereSeparator: \.isWhitespace)
            return c.count >= 2 && c[0].lowercased() == "sleepdisabled" && c[1] == "1"
        }
    }
}

/// Keeps the Mac running with the lid closed.
///
/// `pmset disablesleep` needs an administrator, and nobody can type a password on a closed Mac. So the one password that turns
/// it on also starts a small root loop that turns it off again by itself: when MacCrew says so (the flag file is gone), when the time is up,
/// when the battery is low, or when MacCrew is gone for any reason. Nothing is installed and no rule is left behind.
public struct LidAwake {
    public struct Options: Equatable {
        /// 0 means until turned off
        public var hours: Double
        /// On battery, stop at this percentage
        public var batteryFloor: Int
        public init(hours: Double = 0, batteryFloor: Int = 20) { self.hours = hours; self.batteryFloor = batteryFloor }
    }

    /// The contents of the flag file: when to stop (0 = never) and the battery floor. Changing it needs no password.
    public static func flagText(_ o: Options, now: Date = Date()) -> String {
        "\(o.hours > 0 ? Int(now.timeIntervalSince1970 + o.hours * 3600) : 0) \(min(95, max(5, o.batteryFloor)))\n"
    }

    public static func readFlag(_ text: String) -> (until: Date?, floor: Int)? {
        let n = text.split(whereSeparator: \.isWhitespace).compactMap { Int($0) }
        guard n.count == 2 else { return nil }
        return (n[0] > 0 ? Date(timeIntervalSince1970: TimeInterval(n[0])) : nil, n[1])
    }

    /// The script root runs. Every 5 seconds it only looks whether the flag is there; the rest, which starts other programs, waits for
    /// each 12th time, so that keeping the Mac awake does not cost the battery it watches. It takes nothing from the flag file but two numbers, and writes nothing where a user could point it elsewhere.
    public static func script(flag: String, pid: Int32, program: String = "MacCrew", pmset: String = "/usr/bin/pmset", every: Double = 5, full: Int = 12) -> String {
        """
        F=\(quote(flag)); P=\(pid); N=\(quote(program)); PM=\(quote(pmset))
        "$PM" -a disablesleep 1 || exit 1
        (
          trap '"$PM" -a disablesleep 0' EXIT
          trap 'exit 0' TERM INT
          trap '' HUP
          AGAIN=0; I=0
          while /bin/sleep \(every); do
            [ -f "$F" ] && [ ! -L "$F" ] || break
            I=$((I + 1)); [ "$I" -ge \(full) ] || continue; I=0
            C=$(/bin/ps -p "$P" -o comm= 2>/dev/null) || break
            [ "${C##*/}" = "$N" ] || break
            L=$(/usr/bin/head -c 40 "$F" | /usr/bin/sed -n 's/^\\([0-9]\\{1,12\\}\\) \\([0-9]\\{1,2\\}\\)$/\\1 \\2/p')
            [ -n "$L" ] || break
            D=${L% *}; B=${L#* }
            [ "$D" -eq 0 ] || [ "$(/bin/date +%s)" -lt "$D" ] || break
            S=$("$PM" -g batt)
            case "$S" in *"'Battery Power'"*)
              H=$(printf '%s' "$S" | /usr/bin/sed -n 's/.*[^0-9]\\([0-9]\\{1,3\\}\\)%.*/\\1/p' | /usr/bin/head -n 1)
              [ -z "$H" ] || [ "$H" -gt "$B" ] || break ;;
            esac
            if "$PM" -g | /usr/bin/grep -qi 'SleepDisabled[[:space:]]*0'; then
              AGAIN=$((AGAIN + 1)); [ "$AGAIN" -le 20 ] || break
              "$PM" -a disablesleep 1
            fi
          done
        ) </dev/null >/dev/null 2>&1 &
        """
    }

    static func quote(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }

    static func appleScript(_ shell: String, prompt: String) -> String {
        func q(_ s: String) -> String { "\"" + s.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"") + "\"" }
        return "do shell script \(q(shell)) with prompt \(q(prompt)) with administrator privileges"
    }

    public enum Failure: Error, Equatable { case cancelled, failed(String), didNotHold }

    public static var flagFolder: URL { CrewPaths.support.appendingPathComponent("awake") }

    /// The flag of the loop that runs for this MacCrew, if there is one
    public static func currentFlag() -> URL? {
        (try? FileManager.default.contentsOfDirectory(at: flagFolder, includingPropertiesForKeys: nil))?.first { $0.lastPathComponent == "on-\(getpid())" }
    }

    /// Asks for the password and turns it on. Blocks, so never call it on the main thread.
    public static func turnOn(_ o: Options) -> Failure? {
        let fm = FileManager.default
        try? fm.removeItem(at: flagFolder)
        try? fm.createDirectory(at: flagFolder, withIntermediateDirectories: true)
        // A loop turned off a moment ago may still have to put the setting back
        for _ in 0..<24 where PowerState.read().sleepDisabled { usleep(300_000) }
        let flag = flagFolder.appendingPathComponent("on-\(getpid())")
        guard (try? flagText(o).write(to: flag, atomically: true, encoding: .utf8)) != nil else { return .failed(t("설정 파일을 만들지 못했습니다", "The settings file could not be written")) }
        let r = Shell.run("/usr/bin/osascript", ["-e", appleScript(script(flag: flag.path, pid: getpid()), prompt: t("MacCrew가 덮개를 덮어도 맥이 잠들지 않게 하려고 합니다.", "MacCrew wants to keep this Mac running with the lid closed."))], timeout: 300)
        guard r.ok else {
            try? fm.removeItem(at: flag)
            return r.err.contains("-128") ? .cancelled : .failed(r.err.trimmingCharacters(in: .whitespacesAndNewlines))
        }
        // Some systems have been seen to put the value back after two seconds, so look again after that
        usleep(3_500_000)
        for _ in 0..<4 { if PowerState.read().sleepDisabled { return nil }; usleep(1_000_000) }
        try? fm.removeItem(at: flag)
        return .didNotHold
    }

    public static func change(_ o: Options) {
        if let f = currentFlag() { try? flagText(o).write(to: f, atomically: true, encoding: .utf8) }
    }

    /// Takes the flag away. The root loop puts the setting back within a few seconds, without a password.
    public static func turnOff() { try? FileManager.default.removeItem(at: flagFolder) }

    /// For a setting no loop of ours looks after (another program, or a restart in between): asks for the password.
    public static func forceOff() -> Failure? {
        turnOff()
        let r = Shell.run("/usr/bin/osascript", ["-e", appleScript("/usr/bin/pmset -a disablesleep 0", prompt: t("MacCrew가 덮개를 덮으면 맥이 다시 잠들게 하려고 합니다.", "MacCrew wants this Mac to sleep again when the lid closes."))], timeout: 300)
        return r.ok ? nil : r.err.contains("-128") ? .cancelled : .failed(r.err.trimmingCharacters(in: .whitespacesAndNewlines))
    }
}

/// Keeps the screen on while the lid is open. No password; ends with MacCrew.
public final class ScreenAwake {
    private var id: IOPMAssertionID = 0
    public private(set) var on = false
    public init() {}
    public func set(_ want: Bool) {
        if want == on { return }
        if want {
            on = IOPMAssertionCreateWithName(kIOPMAssertPreventUserIdleDisplaySleep as CFString, IOPMAssertionLevel(kIOPMAssertionLevelOn), "MacCrew: 화면 켜 두기" as CFString, &id) == kIOReturnSuccess
        } else {
            IOPMAssertionRelease(id); on = false
        }
    }
}
