import CrewKit
import Foundation

/// Full Disk Access opens everything of this user, and MacCrew needs only sizes. So the places that hold secrets or
/// private talk are never entered, with the permission or without it. They end up in "not measured" as one number.
///
/// Three layers, each enough by itself:
/// 1. macOS keeps what belongs to the system (root) shut. MacCrew never asks for an administrator to read.
/// 2. This list. To shut one more place, add a line.
/// 3. MacCrew reads names, sizes and dates of files. No code in it opens a file it measures.
public enum Privacy {
    /// Below the home folder
    public static let never = [
        "Library/Keychains",                                // passwords
        "Library/Cookies", "Library/Safari",                // signed-in sites, history
        "Library/Messages", "Library/Mail",                 // talk
        "Library/Application Support/AddressBook",
        "Library/Application Support/CallHistoryDB",
        "Library/Calendars", "Library/Reminders",
        "Library/Health", "Library/HomeKit",
        "Library/Application Support/com.apple.TCC",        // who was given which permission
        "Library/Biome", "Library/Suggestions", "Library/PersonalizationPortrait", "Library/Application Support/Knowledge",  // what a person did when
        "Library/IdentityServices", "Library/Accounts",
        "Library/Metadata/CoreSpotlight",                   // the search index, with words from mail and messages
        ".ssh", ".gnupg", ".aws",                           // keys
    ]
    public static func paths(home: String = CrewPaths.home) -> Set<String> { Set(never.map { home + "/" + $0 }) }

    /// Places macOS asks the person about, one question for each, when an app without Full Disk Access looks inside.
    /// Without the permission MacCrew leaves them out, so the first look starts by itself and asks nothing. Caches are not among them.
    public static let asked = ["Desktop", "Documents", "Downloads", "Pictures", "Music", "Movies", "Library/Mobile Documents", "Library/CloudStorage", "Library/Containers", "Library/Group Containers"]
}

/// Whether macOS lets MacCrew see everything.
///
/// There is no way to ask, and Apple says so: "there isn't currently a general solution", try the places you need.
/// (Reading `TCC.db` was the usual trick. macOS 27 refuses it even to apps that do have the permission.)
/// https://developer.apple.com/forums/thread/841091
public enum DiskAccess {
    /// Places MacCrew measures that stay shut without the permission. None of them makes macOS ask a question.
    public static let probes = [".Trash", "Library/Application Support/MobileSync", "Library/Application Support/CloudDocs"]
    public static func full(home: String = CrewPaths.home) -> Bool {
        probes.contains { p in
            guard let d = opendir(home + "/" + p) else { return false }
            defer { closedir(d) }
            return true
        }
    }
    /// System Settings › Privacy & Security › Full Disk Access
    public static let settings = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles")!
}
