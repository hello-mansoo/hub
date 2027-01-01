import Foundation

/// What may be done with something on the disk. The screen shows them in this order.
public enum Tier: String, Codable, CaseIterable {
    /// Comes back by itself or with a download: may be deleted for good
    case safe
    /// A person's own file or a result nobody can make again: goes to the Trash, never straight away
    case review
    /// Kept on purpose, by rule or because the owner said so
    case keep
}

public enum Action: Codable, Equatable {
    /// Deleted for good. Every path passes `DeleteRules` again just before.
    case remove([String])
    case trash([String])
    case dockerBuildCache
    case dockerDanglingImages
    case none
}

public struct DiskItem: Codable, Identifiable, Equatable {
    public var id: String
    public var tier: Tier
    public var title: Words
    /// What it is and why it may go, in one line
    public var why: Words
    /// What happens afterwards
    public var after: Words
    public var bytes: Int64
    /// Where it is, for Finder
    public var places: [String]
    public var action: Action
    /// Bundle ids of apps that must be closed first
    public var closeFirst: [String]
    /// Why it cannot go now, if something is using it
    public var busy: Words?
    public var changed: Date?
    /// Ticked when the list first appears
    public var ticked: Bool

    public init(id: String, tier: Tier, title: Words, why: Words, after: Words = Words(""), bytes: Int64, places: [String], action: Action, closeFirst: [String] = [], busy: Words? = nil, changed: Date? = nil, ticked: Bool = true) {
        self.id = id; self.tier = tier; self.title = title; self.why = why; self.after = after; self.bytes = bytes
        self.places = places; self.action = action; self.closeFirst = closeFirst; self.busy = busy; self.changed = changed; self.ticked = ticked
    }
}

public struct DiskPart: Codable, Identifiable, Equatable {
    public var id: String
    public var name: Words
    public var note: Words
    public var bytes: Int64
    public var children: [Child]
    public struct Child: Codable, Equatable, Identifiable {
        public var id: String { path }
        public var path: String
        public var bytes: Int64
        public init(path: String, bytes: Int64) { self.path = path; self.bytes = bytes }
    }
    public init(id: String, name: Words, note: Words, bytes: Int64, children: [Child] = []) {
        self.id = id; self.name = name; self.note = note; self.bytes = bytes; self.children = children
    }
}

public struct DiskReport: Codable, Equatable {
    public var at: Date
    public var seconds: Double
    public var total: Int64
    public var free: Int64
    public var items: [DiskItem]
    public var parts: [DiskPart]
    /// Folders nobody let us open
    public var denied: Int
    /// Measured without Full Disk Access
    public var partial: Bool?
    public var used: Int64 { total - free }
    public func items(_ tier: Tier) -> [DiskItem] { items.filter { $0.tier == tier }.sorted { $0.bytes > $1.bytes } }
    public init(at: Date, seconds: Double, total: Int64, free: Int64, items: [DiskItem], parts: [DiskPart], denied: Int) {
        self.at = at; self.seconds = seconds; self.total = total; self.free = free; self.items = items; self.parts = parts; self.denied = denied
    }
}

public enum Volume {
    /// Total and free bytes of the disk the home folder is on, as `df` counts them
    public static func now(_ path: String = CrewPaths.home) -> (total: Int64, free: Int64) {
        var s = statfs()
        guard statfs(path, &s) == 0 else { return (0, 0) }
        return (Int64(s.f_blocks) * Int64(s.f_bsize), Int64(s.f_bavail) * Int64(s.f_bsize))
    }

    /// What one volume takes by itself. The volumes of a Mac share one free space, so `statfs` cannot tell.
    public static func used(_ path: String = "/System/Volumes/Data") -> Int64? {
        var want = attrlist()
        want.bitmapcount = u_short(ATTR_BIT_MAP_COUNT)
        want.volattr = 0x8000_0000 | 0x0080_0000  // ATTR_VOL_INFO, ATTR_VOL_SPACEUSED
        var answer = [UInt8](repeating: 0, count: 64)
        guard getattrlist(path, &want, &answer, answer.count, 0) == 0 else { return nil }
        return answer.withUnsafeBytes { $0.loadUnaligned(fromByteOffset: 4, as: Int64.self) }
    }
}
