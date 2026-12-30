import Foundation
import Darwin

struct ScanProgress {
    var directories = 0
    var reused = 0
    var inspected = 0
    var changed = 0
    var hidden = 0
    var excluded = 0
}

enum LibraryScan {
    private static let keys: Set<URLResourceKey> = [
        .isRegularFileKey,.isDirectoryKey,.isSymbolicLinkKey,.contentModificationDateKey,.fileSizeKey
    ]
    private static let formats = Set(MediaSource.extensions)
    private static let excluded: Set<String> = [
        "library","fcpbundle","fcpcache","fcpbackup","app","bundle","photoslibrary","band","logicx","framework"
    ]
    private static func skip(_ name: String) -> Bool {
        name.hasPrefix(".") || ["@eadir","#recycle","$recycle.bin"].contains(name.lowercased()) ||
        excluded.contains((name as NSString).pathExtension.lowercased())
    }

    // Only resolve an explicitly added root. Never walk symlinks from inside an indexed tree.
    static func resolve(_ input: URL) throws -> LibraryRoot {
        guard input.isFileURL else { throw AudioProblem("请选择本机或已连接的共享盘文件。") }
        let url = input.standardizedFileURL.resolvingSymlinksInPath().standardizedFileURL
        guard !url.pathComponents.contains(where: { excluded.contains(($0 as NSString).pathExtension.lowercased()) })
        else { throw AudioProblem("已跳过 Eagle、FCP 或其他应用资料库，请选择普通素材文件夹。") }
        let v = try url.resourceValues(forKeys: [.isDirectoryKey,.isRegularFileKey])
        if v.isDirectory == true { return LibraryRoot(path: url.path, single: false) }
        guard v.isRegularFile == true, formats.contains(url.pathExtension.lowercased()) else {
            throw AudioProblem("不支持这个文件，请选择音频、视频或文件夹。")
        }
        return LibraryRoot(path: url.path, single: true)
    }

    static func available(_ root: LibraryRoot) -> Bool {
        guard let attrs = try? FileManager.default.attributesOfItem(atPath: root.path),
              let type = attrs[.type] as? FileAttributeType,
              type == (root.single ? .typeRegular : .typeDirectory) else { return false }
        return FileManager.default.isReadableFile(atPath: root.path)
    }

    private struct Listing {
        let path: String
        let record: DirectoryRecord
        let files: [IndexedSound]?
        let excluded: Int
    }

    private static func stamp(_ path: String) throws -> Double {
        let values = try FileManager.default.attributesOfItem(atPath: path)
        guard values[.type] as? FileAttributeType == .typeDirectory,
              let date = values[.modificationDate] as? Date else {
            throw AudioProblem("目录已变更或无法读取。已保留索引，请重新检查。")
        }
        return date.timeIntervalSince1970
    }

    // SMB bulk listings can silently omit entries. Only accept a confirmed missing path.
    // An existing, protected or unreachable entry invalidates this reconciliation.
    private static func confirmAbsent(_ path: String) throws {
        try Task.checkCancellation()
        var info = stat()
        guard lstat(path, &info) != 0, errno == ENOENT else {
            throw AudioProblem("目录清单不完整，已保留上次索引。请在连接稳定时使用“完整核对文件属性”。")
        }
    }

    private static func list(_ path: String, old: DirectoryRecord?) throws -> Listing {
        try Task.checkCancellation()
        let modified = try stamp(path)
        if let old, old.stamp == modified {
            return Listing(path: path, record: old, files: nil, excluded: 0)
        }
        let dir = URL(fileURLWithPath: path, isDirectory: true)
        let children = try FileManager.default.contentsOfDirectory(at: dir,
            includingPropertiesForKeys: Array(keys), options: [.skipsHiddenFiles])
        var subdirs: [String] = [], files: [IndexedSound] = []
        var omitted = 0
        for file in children {
            try Task.checkCancellation()
            let name = file.lastPathComponent
            if skip(name) { omitted += 1; continue }
            let v = try file.resourceValues(forKeys: keys)
            if v.isSymbolicLink == true { continue }
            if v.isDirectory == true {
                subdirs.append(name)
            } else if v.isRegularFile == true, formats.contains(file.pathExtension.lowercased()) {
                guard let size = v.fileSize, let time = v.contentModificationDate else {
                    throw AudioProblem("没有读取到完整的文件属性，已保留索引。")
                }
                let full = (path as NSString).appendingPathComponent(name)
                files.append(IndexedSound(path: full, bytes: Int64(size), modified: time.timeIntervalSince1970))
            }
        }
        return Listing(path: path, record: DirectoryRecord(stamp: modified, children: subdirs.sorted()),
                       files: files, excluded: omitted)
    }

    // Every completed folder records its own child list. Even on a cache hit we still check
    // descendant stamps: a nested addition need not change the top directory's timestamp.
    static func run(_ root: LibraryRoot, index: LibraryIndex, deep: Bool = false,
                    progress: @escaping @Sendable (ScanProgress) async -> Void = { _ in }) async throws -> ScanProgress {
        try Task.checkCancellation()
        guard available(root) else { throw AudioProblem("资料库离线或没有权限，已保留上次索引。") }
        let known = try await index.begin(root)
        var result = ScanProgress()
        if root.single {
            let url = URL(fileURLWithPath: root.path, isDirectory: false)
            let stamp = try FileStamp(url)
            result.inspected = 1
            result.changed = try await index.put([IndexedSound(path: root.path, bytes: Int64(stamp.size),
                modified: stamp.modified.timeIntervalSince1970)], in: (root.path as NSString).deletingLastPathComponent)
            _ = try await index.finish(root, missing: [], gone: [], delayed: [:])
            await progress(result)
            return result
        }

        var todo = [root.path], next = 0
        var missing: Set<String> = []
        var delayed: [String:DirectoryRecord] = [:]
        var unseen = Set(known.keys)
        var last = ProcessInfo.processInfo.systemUptime
        var announced = false
        let initial = try stamp(root.path)
        try await withThrowingTaskGroup(of: Listing.self) { group in
            var active = 0
            while next < todo.count || active > 0 {
                try Task.checkCancellation()
                while next < todo.count && active < 3 {
                    let path = todo[next]
                    next += 1
                    active += 1
                    let old = deep ? nil : known[path]
                    group.addTask(priority: .utility) { try autoreleasepool { try list(path, old: old) } }
                }
                guard let dir = try await group.next() else { break }
                active -= 1
                try Task.checkCancellation()
                result.directories += 1
                result.excluded += dir.excluded
                unseen.remove(dir.path)
                for folder in dir.record.children {
                    guard folder != ".", folder != "..", !folder.isEmpty, !folder.contains("/"), !skip(folder) else {
                        throw AudioProblem("目录记录异常，已停止扫描。请使用完整核对。")
                    }
                    todo.append((dir.path as NSString).appendingPathComponent(folder))
                }
                if let files = dir.files {
                    if let old = known[dir.path] {
                        for child in Set(old.children).subtracting(dir.record.children) {
                            guard !child.isEmpty, child != ".", child != "..", !child.contains("/") else {
                                throw AudioProblem("子目录记录异常，已保留索引。")
                            }
                            try confirmAbsent((dir.path as NSString).appendingPathComponent(child))
                        }
                    }
                    var oldPaths = try await index.members(dir.path)
                    for offset in stride(from: 0, to: files.count, by: SoundPage.size) {
                        try Task.checkCancellation()
                        let batch = Array(files[offset..<min(offset+SoundPage.size,files.count)])
                        result.changed += try await index.put(batch, in: dir.path)
                        result.inspected += batch.count
                        for file in batch { oldPaths.remove(file.path) }
                        let now = ProcessInfo.processInfo.systemUptime
                        if !announced || now-last >= 0.35 {
                            last = now
                            announced = true
                            await progress(result)
                        }
                    }
                    if oldPaths.isEmpty {
                        try await index.checkpoint(dir.path,dir.record)
                    } else {
                        for file in oldPaths { try confirmAbsent(file) }
                        missing.formUnion(oldPaths)
                        delayed[dir.path] = dir.record
                    }
                } else { result.reused += 1 }
                let now = ProcessInfo.processInfo.systemUptime
                if now-last >= 0.35 { last = now; await progress(result) }
            }
        }
        try Task.checkCancellation()
        for folder in unseen { try confirmAbsent(folder) }
        guard available(root), try stamp(root.path) == initial else {
            throw AudioProblem("扫描期间目录发生变化或已离线。已保留索引，请重新检查。")
        }
        result.hidden = try await index.finish(root, missing: missing, gone: unseen, delayed: delayed)
        await progress(result)
        return result
    }
}
