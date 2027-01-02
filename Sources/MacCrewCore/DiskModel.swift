import CrewKit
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

/// One of several things inside an item, such as one project. A person can leave it out of the delete.
public struct Piece: Codable, Identifiable, Equatable {
    /// Where it is, not what is in it now: a person's choice to keep it must survive when a part of it is gone
    public var id: String { place + "/" + name }
    public var name: String
    /// The folder it is in
    public var place: String
    public var paths: [String]
    public var bytes: Int64
    public var changed: Date?
    public init(name: String, place: String, paths: [String], bytes: Int64, changed: Date? = nil) {
        self.name = name; self.place = place; self.paths = paths; self.bytes = bytes; self.changed = changed
    }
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
    /// Ticked when the list first appears. Only for things MacCrew knows by name.
    public var ticked: Bool
    /// What it consists of. Empty when there is nothing to choose from; otherwise together exactly the paths of `action`.
    public var pieces: [Piece] = []

    public init(id: String, tier: Tier, title: Words, why: Words, after: Words = Words(""), bytes: Int64, places: [String], action: Action, closeFirst: [String] = [], busy: Words? = nil, changed: Date? = nil, ticked: Bool = true) {
        self.id = id; self.tier = tier; self.title = title; self.why = why; self.after = after; self.bytes = bytes
        self.places = places; self.action = action; self.closeFirst = closeFirst; self.busy = busy; self.changed = changed; self.ticked = ticked
    }
}

extension DiskItem {
    /// A person's own file in iCloud Drive (Desktop and Documents may be part of it): what goes from there goes from every device
    public var inCloud: Bool { if case .trash(let paths) = action { paths.contains { FileManager.default.isUbiquitousItem(at: URL(fileURLWithPath: $0)) } } else { false } }

    /// The same without the pieces a person wants to keep. It only ever gets smaller: no path is added.
    public func without(_ kept: Set<String>) -> DiskItem? {
        let out = pieces.filter { kept.contains($0.id) }
        if out.isEmpty { return self }
        let gone = Set(out.flatMap(\.paths))
        var i = self
        switch action {
        case .remove(let p): i.action = .remove(p.filter { !gone.contains($0) })
        case .trash(let p): i.action = .trash(p.filter { !gone.contains($0) })
        default: return self
        }
        i.pieces.removeAll { kept.contains($0.id) }
        i.places.removeAll { gone.contains($0) }
        i.bytes -= out.reduce(0) { $0 + $1.bytes }
        return i.pieces.isEmpty ? nil : i
    }
}

public struct DiskPart: Codable, Identifiable, Equatable {
    public var id: String
    public var name: Words
    public var note: Words
    public var bytes: Int64
    public var children: [Child]
    /// The folders it counts. nil in a result of an older version.
    public var roots: [String]?
    public struct Child: Codable, Equatable, Identifiable {
        public var id: String { path }
        public var path: String
        public var bytes: Int64
        public init(path: String, bytes: Int64) { self.path = path; self.bytes = bytes }
    }
    public init(id: String, name: Words, note: Words, bytes: Int64, children: [Child] = [], roots: [String]? = nil) {
        self.id = id; self.name = name; self.note = note; self.bytes = bytes; self.children = children; self.roots = roots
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

/// What a person chose outlives the result of measuring: the next look at the disk, and a restart
extension DiskReport {
    /// The pins of now, on a result that may be older than they are
    public mutating func pin(_ kept: Set<String>) {
        for i in items.indices where items[i].tier != .review && items[i].action != .none { items[i].tier = kept.contains(items[i].id) ? .keep : .safe }
    }
    /// What is ticked in a new result. What was there before stays as it was; something new follows its rule, unless the person once unticked it.
    public func ticks(before: DiskReport?, _ ticked: Set<String>, unticked: Set<String>) -> Set<String> {
        let known = Set(before?.items.map(\.id) ?? [])
        return Set(items.filter { $0.tier != .keep && (known.contains($0.id) ? ticked.contains($0.id) : $0.ticked && !unticked.contains($0.id)) }.map(\.id))
    }
    /// What is still ticked after a delete: nothing that is gone, and no Trash that has just got something new. Nobody has said yes to that.
    public func ticks(after ticked: Set<String>, filled: Bool) -> Set<String> {
        Set(items.map(\.id).filter { ticked.contains($0) && !(filled && $0 == "trash") })
    }
}

/// Disk that macOS uses in place of memory when memory runs short
public struct Swap: Equatable {
    /// Size of the swap files on the disk
    public var bytes: Int64
    /// How much of them holds something now
    public var used: Int64
    public init(bytes: Int64, used: Int64) { self.bytes = bytes; self.used = used }
    public static func now() -> Swap {
        var u = xsw_usage(), size = MemoryLayout<xsw_usage>.size
        guard sysctlbyname("vm.swapusage", &u, &size, nil, 0) == 0 else { return Swap(bytes: 0, used: 0) }
        return Swap(bytes: Int64(u.xsu_total), used: Int64(u.xsu_used))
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
