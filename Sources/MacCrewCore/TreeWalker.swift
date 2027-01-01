import Foundation

/// Walks folders once and keeps the size of every folder somebody will ask about.
///
/// `getattrlistbulk` answers name, kind and size for many files in one call, so nothing is opened or read.
/// Hard links count once. Mounted disks are not entered, symbolic links are not followed,
/// and files that live only in the cloud are not downloaded.
public final class TreeWalker {
    public struct Totals: Codable, Equatable {
        public var bytes: Int64 = 0
        public var files = 0
        /// Folders that could not be opened
        public var denied = 0
        /// Newest change inside, in seconds since 1970
        public var newest = 0
        public init() {}
        mutating func add(_ o: Totals) {
            bytes += o.bytes; files += o.files; denied += o.denied; newest = max(newest, o.newest)
        }
    }
    public struct BigFile: Codable, Equatable {
        public let path: String
        public let bytes: Int64
        public let modified: Int
    }
    public struct Output {
        public var sizes: [String: Totals] = [:]
        /// Folders a build or an install makes again (`node_modules`, `.next` …), outermost only
        public var generated: [String: Totals] = [:]
        public var bigFiles: [BigFile] = []
        /// Folders macOS did not let us open
        public var shut: [String] = []
    }

    public static let generatedNames: Set<String> = ["node_modules", ".next", ".next-e2e", ".turbo", ".venv", "venv"]

    private final class Node {
        let path: String, parent: Node?, depth: Int, insideGenerated: Bool
        var totals = Totals()
        var pending = 1
        init(_ path: String, _ parent: Node?, _ depth: Int, _ insideGenerated: Bool) {
            self.path = path; self.parent = parent; self.depth = depth; self.insideGenerated = insideGenerated
        }
    }
    /// A folder on the way down inside one thread. It becomes a `Node` only when other threads take over a part of it.
    private final class Step {
        let path: String, up: Step?, top: Node, depth: Int, insideGenerated: Bool
        var node: Node?
        init(_ path: String, _ up: Step?, _ top: Node, _ depth: Int, _ insideGenerated: Bool) {
            self.path = path; self.up = up; self.top = top; self.depth = depth; self.insideGenerated = insideGenerated
        }
    }
    private struct Local {
        var sizes: [String: Totals] = [:]
        var generated: [String: Totals] = [:]
        var big: [BigFile] = []
        var shut: [String] = []
    }

    private let roots: [String], interest: Set<String>, skip: Set<String>, splitDepth: Int, bigFileBytes: Int64, threads: Int
    private let lock = NSCondition()
    private var queue: [Node] = []
    private var open = 0
    private var waiting = 0
    private var out = Output()
    private var linked = Set<UInt64>()
    private var walked: Int64 = 0
    private var stopped = false

    /// `splitDepth`: every folder down to this depth below a root is recorded.
    public init(roots: [String], interest: Set<String> = [], skip: Set<String> = [], splitDepth: Int = 3, bigFileBytes: Int64 = 300_000_000, threads: Int = 6) {
        self.roots = roots; self.interest = interest; self.skip = skip
        self.splitDepth = splitDepth; self.bigFileBytes = bigFileBytes; self.threads = threads
    }

    public var bytesSoFar: Int64 { lock.withLock { walked } }
    public func cancel() { lock.withLock { stopped = true; queue.removeAll(); lock.broadcast() } }

    public func run() -> Output {
        lock.withLock {
            queue = roots.map { Node($0, nil, 0, false) }
            open = queue.count
        }
        let group = DispatchGroup()
        for _ in 0..<threads {
            group.enter()
            let t = Thread { [self] in work(); group.leave() }
            t.stackSize = 8 << 20
            t.qualityOfService = .utility
            t.start()
        }
        group.wait()
        out.bigFiles.sort { $0.bytes > $1.bytes }
        return out
    }

    private func work() {
        // IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, this thread, off: looking never downloads a cloud file
        _ = setiopolicy_np(3, 1, 1)
        let size = 256 * 1024
        let buffer = UnsafeMutableRawPointer.allocate(byteCount: size, alignment: 8)
        defer { buffer.deallocate() }
        while true {
            lock.lock()
            while queue.isEmpty && open > 0 && !stopped { waiting += 1; lock.wait(); waiting -= 1 }
            guard !stopped, let node = queue.popLast() else { lock.broadcast(); lock.unlock(); return }
            lock.unlock()

            var local = Local()
            var (totals, folders) = list(node.path, buffer, size, &local)
            // A piece of work is one folder near the top. Further in, a thread takes everything below by itself.
            let split = node.depth < splitDepth + 3
            var children: [Node] = []
            for name in folders {
                let path = node.path == "/" ? "/" + name : node.path + "/" + name
                if skip.contains(path) { continue }
                let made = Self.generatedNames.contains(name)
                if split {
                    children.append(Node(path, node, node.depth + 1, node.insideGenerated || made))
                } else {
                    totals.add(descend(Step(path, nil, node, node.depth + 1, node.insideGenerated || made), buffer, size, &local, made && !node.insideGenerated))
                }
            }
            finish(node, totals, children, local)
        }
    }

    /// Everything below one folder. Returns what the caller has to add: nothing once the folder was shared, `finish` adds it then.
    private func descend(_ step: Step, _ buffer: UnsafeMutableRawPointer, _ size: Int, _ local: inout Local, _ isGeneratedTop: Bool) -> Totals {
        if stopped { return Totals() }
        var (totals, folders) = list(step.path, buffer, size, &local)
        folders.removeAll { skip.contains(step.path + "/" + $0) }
        while let name = folders.popLast() {
            // Other threads have nothing to do: they get the folders that are left here.
            // Otherwise the last deep folder keeps one thread busy for minutes while five wait.
            if share(step, folders + [name]) { break }
            let made = Self.generatedNames.contains(name)
            totals.add(descend(Step(step.path + "/" + name, step, step.top, step.depth + 1, step.insideGenerated || made), buffer, size, &local, made && !step.insideGenerated))
        }
        if let node = step.node { finish(node, totals, [], Local()); return Totals() }
        if isGeneratedTop { local.generated[step.path] = totals }
        if interest.contains(step.path) { local.sizes[step.path] = totals }
        return totals
    }

    private func share(_ step: Step, _ names: [String]) -> Bool {
        lock.lock(); defer { lock.unlock() }
        guard waiting > 0, queue.isEmpty, !stopped else { return false }
        /// The folder and the ones above it wait for the shared part before their sums are complete
        func node(_ s: Step) -> Node {
            if let n = s.node { return n }
            let up = s.up.map(node) ?? s.top, n = Node(s.path, up, s.depth, s.insideGenerated)
            up.pending += 1; open += 1; s.node = n
            return n
        }
        let parent = node(step)
        parent.pending += names.count; open += names.count
        queue += names.map { Node(step.path + "/" + $0, parent, step.depth + 1, step.insideGenerated || Self.generatedNames.contains($0)) }
        lock.broadcast()
        return true
    }

    private func finish(_ node: Node, _ totals: Totals, _ children: [Node], _ local: Local) {
        lock.lock(); defer { lock.unlock() }
        out.sizes.merge(local.sizes) { a, _ in a }
        out.generated.merge(local.generated) { a, _ in a }
        out.bigFiles += local.big
        out.shut += local.shut
        walked += totals.bytes
        node.totals.add(totals)
        node.pending += children.count - 1
        open += children.count
        queue += children
        var n = node
        while n.pending == 0 {
            open -= 1
            if n.depth <= splitDepth || interest.contains(n.path) { out.sizes[n.path] = n.totals }
            if Self.generatedNames.contains((n.path as NSString).lastPathComponent), n.parent?.insideGenerated == false { out.generated[n.path] = n.totals }
            guard let p = n.parent else { break }
            p.totals.add(n.totals)
            p.pending -= 1
            n = p
        }
        lock.broadcast()
    }

    /// One folder: the sum of its files, and the names of the folders inside.
    private func list(_ path: String, _ buffer: UnsafeMutableRawPointer, _ size: Int, _ local: inout Local) -> (Totals, [String]) {
        var totals = Totals()
        var folders: [String] = []
        let fd = Darwin.open(path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
        guard fd >= 0 else {
            if errno != ENOENT && errno != ENOTDIR && errno != ELOOP { totals.denied = 1; local.shut.append(path) }
            return (totals, folders)
        }
        defer { close(fd) }
        var want = attrlist()
        want.bitmapcount = u_short(ATTR_BIT_MAP_COUNT)
        want.commonattr = attrgroup_t(bitPattern: Int32(bitPattern: 0x8000_0000)) | 0x2000_0000 | 0x1 | 0x8 | 0x400 | 0x200_0000  // returned, error, name, kind, changed, file id
        want.dirattr = 0x4      // is a disk mounted here
        want.fileattr = 0x1 | 0x4  // links, allocated size
        while !stopped {
            let count = getattrlistbulk(fd, &want, buffer, size, 0)
            if count <= 0 { if count < 0 { totals.denied += 1 }; break }
            var entry = UnsafeRawPointer(buffer)
            for _ in 0..<count {
                let length = Int(entry.loadUnaligned(as: UInt32.self))
                var p = entry + 4
                let common = p.loadUnaligned(as: UInt32.self)
                let dir = p.loadUnaligned(fromByteOffset: 8, as: UInt32.self)
                let file = p.loadUnaligned(fromByteOffset: 12, as: UInt32.self)
                p += 20
                let next = entry + length
                defer { entry = next }
                if common & 0x2000_0000 != 0 {
                    let error = p.loadUnaligned(as: UInt32.self)
                    p += 4
                    if error != 0 { totals.denied += 1; continue }
                }
                guard common & 0x1 != 0 else { continue }
                let nameAt = p + Int(p.loadUnaligned(as: Int32.self))
                p += 8
                let kind = common & 0x8 != 0 ? p.loadUnaligned(as: UInt32.self) : 0
                if common & 0x8 != 0 { p += 4 }
                var changed = 0
                if common & 0x400 != 0 { changed = Int(p.loadUnaligned(as: Int64.self)); p += 16 }
                var id: UInt64 = 0
                if common & 0x200_0000 != 0 { id = p.loadUnaligned(as: UInt64.self); p += 8 }
                if kind == 2 {  // VDIR
                    var mounted: UInt32 = 0
                    if dir & 0x4 != 0 { mounted = p.loadUnaligned(as: UInt32.self) }
                    if mounted & 0x1 == 0 { folders.append(String(cString: nameAt.assumingMemoryBound(to: CChar.self))) }
                    continue
                }
                var links: UInt32 = 1
                if file & 0x1 != 0 { links = p.loadUnaligned(as: UInt32.self); p += 4 }
                let bytes = file & 0x4 != 0 ? p.loadUnaligned(as: Int64.self) : 0
                if links > 1 && !lock.withLock({ linked.insert(id).inserted }) { continue }
                totals.files += 1
                totals.bytes += bytes
                totals.newest = max(totals.newest, changed)
                if bytes >= bigFileBytes {
                    local.big.append(BigFile(path: path + "/" + String(cString: nameAt.assumingMemoryBound(to: CChar.self)), bytes: bytes, modified: changed))
                }
            }
        }
        return (totals, folders)
    }
}
