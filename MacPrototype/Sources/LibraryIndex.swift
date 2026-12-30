import Foundation
import SQLite3

struct LibraryRoot: Equatable {
    let path: String
    let single: Bool
    var pending = true
    var lastOK: Double = 0
    var label: String { (path as NSString).lastPathComponent }
    func contains(_ file: String) -> Bool {
        file == path || (!single && file.hasPrefix(path == "/" ? "/" : path + "/"))
    }
}

struct IndexedSound {
    let path: String
    let bytes: Int64
    let modified: Double
}

struct DirectoryRecord {
    let stamp: Double
    let children: [String]
}

struct SoundPage {
    static let size = 200
    let urls: [URL]
    let count: Int
    let offset: Int
    let keepsSelection: Bool
    var labels: [String:String] = [:]
    var versions: [String:WaveVersion] = [:]
}

struct LibraryScope: Hashable {
    let path: String
    let title: String
}

struct TagSection: Equatable {
    let kind: String
    let title: String
    var tags: [String]

    static func toggling(_ tag:String, kind:String, in search:String, sections:[TagSection]) -> String {
        let words = search.split(whereSeparator:\.isWhitespace).map(String.init)
        let active = words.contains { $0.uppercased() == "#" + kind }
        let other = Set(sections.filter { $0.kind != kind }.flatMap(\.tags))
        var next = ["#" + kind]
        let candidate = "#" + tag
        var remove = false
        for word in words {
            if ["#SFX","#BGM"].contains(word.uppercased()) { continue }
            if word.caseInsensitiveCompare(candidate) == .orderedSame { remove = true; continue }
            if !active && word.hasPrefix("#") && other.contains(String(word.dropFirst())) { continue }
            if !active && word.hasPrefix("#") &&
                words.contains(where:{ ["#SFX","#BGM"].contains($0.uppercased()) }) &&
                word.lowercased() != "#eagle" && word != "#待复核" { continue }
            next.append(word)
        }
        if !remove { next.append(candidate) }
        return next.joined(separator:" ")
    }
}

// One actor owns the local database. Directory listing, network checks and all audio I/O run elsewhere.
actor LibraryIndex {
    static var defaultURL: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("SFXhome-Mac", isDirectory: true).appendingPathComponent("Library-v1.sqlite3")
    }
    let location: URL
    private var connection: LibraryDatabase?
    private var catalog: LibraryDatabase?
    private var scopedTags = false
    init(location: URL = LibraryIndex.defaultURL) { self.location = location }

    private func database() throws -> LibraryDatabase {
        if let connection { return connection }
        let db = try LibraryDatabase(at: location)
        connection = db
        return db
    }

    private static func folded(_ s: String) -> String { s.precomposedStringWithCanonicalMapping.lowercased() }

    private func styleDB() throws -> LibraryDatabase? {
        if let catalog { return catalog }
        for version in [2,1] {
            let file = location.deletingLastPathComponent().appendingPathComponent("Catalog-v\(version).sqlite3")
            guard FileManager.default.fileExists(atPath:file.path) else { continue }
            let db = try LibraryDatabase(at:file,catalog:true)
            scopedTags = try db.scalar("PRAGMA user_version") == 2
            catalog = db
            return db
        }
        return nil
    }
    func hasStyles() -> Bool { (try? styleDB()) != nil }

    func tagSections() throws -> [TagSection] {
        guard let db = try styleDB(), scopedTags else { return [] }
        let rows = try db.statement("SELECT kind,section,tag FROM vocabulary ORDER BY position")
        var list = [TagSection]()
        while try rows.next() {
            let kind = rows.text(0), title = rows.text(1)
            if list.last?.kind != kind || list.last?.title != title {
                list.append(TagSection(kind:kind,title:title,tags:[]))
            }
            list[list.count-1].tags.append(rows.text(2))
        }
        return list
    }

    func roots() throws -> [LibraryRoot] {
        let query = try database().statement("SELECT path, single, pending, lastOK FROM sources ORDER BY length(path),path")
        var all: [LibraryRoot] = []
        var parents: [LibraryRoot] = []
        while try query.next() {
            let path = query.text(0)
            if parents.contains(where: { $0.contains(path) }) { continue }
            let root = LibraryRoot(path: path, single: query.int(1) != 0, pending: query.int(2) != 0, lastOK: query.double(3))
            if !root.single { parents.append(root) }
            all.append(root)
        }
        return all
    }

    func scopes() throws -> [LibraryScope] {
        let db = try database()
        var result: [LibraryScope] = []
        let dirs = try roots().filter { !$0.single }
        for dir in dirs {
            result.append(LibraryScope(path: dir.path, title: dir.label))
            let query = try db.statement("SELECT children FROM folders WHERE path=?")
            try query.bind([.text(dir.path)])
            if try query.next() {
                let children = try JSONDecoder().decode([String].self, from: Data(query.text(0).utf8))
                if children.count <= 80 {
                    for child in children.sorted() {
                        let p = (dir.path as NSString).appendingPathComponent(child)
                        let scope = Self.range(p)
                        if try db.scalar("SELECT EXISTS(SELECT 1 FROM media WHERE live=1 AND path>=? AND path<?)",scope) != 0 {
                            result.append(LibraryScope(path: p, title: "    " + child))
                        }
                    }
                }
            }
        }
        return result
    }

    // Binary prefix range includes FX/... but never FX2/..., including literal '%' and '_'.
    private static func range(_ folder: String) -> [SQLField] {
        let bare = folder == "/" ? "" : folder
        return [.text(bare + "/"), .text(bare + "0")]
    }

    func page(_ search: String = "", scope: String? = nil, offset: Int = 0, selected: String? = nil) throws -> SoundPage {
        try Task.checkCancellation()
        let words = Self.folded(search).split(whereSeparator: { $0.isWhitespace })
        if words.contains(where: { $0.hasPrefix("#") && $0.count > 1 }), let styles = try styleDB() {
            return try stylePage(styles,words:words,scope:scope,offset:offset,selected:selected)
        }
        let db = try database()
        sqlite3_progress_handler(db.handle, 2000, { _ in Task.isCancelled ? 1 : 0 }, nil)
        defer { sqlite3_progress_handler(db.handle, 0, nil, nil) }
        var predicate = "live=1"
        var args: [SQLField] = []
        if let scope {
            predicate += " AND path>=? AND path<?"
            args += Self.range(scope)
        }
        for word in words {
            predicate += " AND instr(phrase,?)>0"
            args.append(.text(String(word)))
        }
        let count = try db.scalar("SELECT count(*) FROM media WHERE " + predicate, args)
        let start = min(max(0,offset), max(0,(count-1)/SoundPage.size) * SoundPage.size)
        let read = try db.statement("SELECT path FROM media WHERE " + predicate + " ORDER BY name,path LIMIT ? OFFSET ?")
        try read.bind(args + [.number(Int64(SoundPage.size)),.number(Int64(start))])
        var urls: [URL] = []
        while try read.next() {
            // Specifying isDirectory avoids a synchronous stat against an offline NAS.
            urls.append(URL(fileURLWithPath: read.text(0), isDirectory: false))
        }
        var keep = true
        if let selected {
            keep = try db.scalar("SELECT EXISTS(SELECT 1 FROM media WHERE path=? AND " + predicate + ")",
                                 [.text(selected)] + args) == 1
        }
        var page = SoundPage(urls: urls, count: count, offset: start, keepsSelection: keep)
        if !urls.isEmpty {
            // Resolve only this page's versions, without a per-row stat on the network.
            let placeholders = Array(repeating:"?",count:urls.count).joined(separator:",")
            let paths = urls.map { SQLField.text($0.path) }
            let info = try db.statement("SELECT path,bytes,modified FROM media WHERE path IN (\(placeholders))")
            try info.bind(paths)
            while try info.next() {
                page.versions[info.text(0)] = WaveVersion(bytes:Int64(info.int(1)),modified:info.double(2))
            }
            if let styles = try? styleDB(),
               let rows = try? styles.statement("SELECT path,caption FROM cards WHERE path IN (\(placeholders))") {
                try rows.bind(paths)
                while (try? rows.next()) == true { page.labels[rows.text(0)] = rows.text(1) }
            }
        }
        return page
    }

    // Explicit # searches include tagged Eagle copies, never temporary files or unsupported formats.
    private func stylePage(_ db: LibraryDatabase, words: [Substring], scope: String?, offset: Int,
                           selected: String?) throws -> SoundPage {
        sqlite3_progress_handler(db.handle, 2000, { _ in Task.isCancelled ? 1 : 0 }, nil)
        defer { sqlite3_progress_handler(db.handle, 0, nil, nil) }
        var filters = ["playable=1"]
        var values: [SQLField] = []
        if let scope {
            filters.append("path>=? AND path<?")
            values += Self.range(scope)
        }
        let kind = words.first(where: { $0=="#bgm" || $0=="#sfx" })?.dropFirst().uppercased()
        let lookup = try db.statement("SELECT tag FROM aliases WHERE alias=?")
        let scoped = scopedTags && kind != nil ?
            try db.statement("SELECT tag FROM scoped_aliases WHERE kind=? AND alias=?") : nil
        for word in words {
            if word.hasPrefix("#") && word.count > 1 {
                let key = String(word.dropFirst())
                var tag: String?
                if let kind, let scoped {
                    try scoped.bind([.text(kind),.text(key)])
                    if try scoped.next() { tag = scoped.text(0) }
                }
                if tag == nil {
                    try lookup.bind([.text(key)])
                    if try lookup.next() { tag = lookup.text(0) }
                }
                filters.append("id IN (SELECT asset FROM tags WHERE tag=?)")
                values.append(.text(tag ?? key))
            } else {
                filters.append("instr(phrase,?)>0")
                values.append(.text(String(word)))
            }
        }
        let quick = scope == nil && words.count == 1
        let sql = quick ? "SELECT asset FROM display WHERE tag=?" :
            "SELECT min(id) FROM cards WHERE " + filters.joined(separator:" AND ") + " GROUP BY cluster"
        let count = try db.scalar("SELECT count(*) FROM (\(sql))",values)
        let start = min(max(0,offset),max(0,(count-1)/SoundPage.size)*SoundPage.size)
        let read = try db.statement("""
            SELECT path,caption,source,bytes,modified FROM cards JOIN details USING(id)
            WHERE id IN (\(sql) ORDER BY 1 LIMIT ? OFFSET ?) ORDER BY id
            """)
        try read.bind(values + [.number(Int64(SoundPage.size)),.number(Int64(start))])
        var urls: [URL] = []
        var labels: [String:String] = [:]
        var versions: [String:WaveVersion] = [:]
        while try read.next() {
            let path = read.text(0)
            urls.append(URL(fileURLWithPath:path,isDirectory:false))
            labels[path] = (read.text(2).hasSuffix(".library") ? "Eagle · " : "") + read.text(1)
            versions[path] = WaveVersion(bytes:Int64(read.int(3)),modified:read.double(4))
        }
        var keep = true
        if let selected {
            if quick {
                keep = try db.scalar("""
                    SELECT EXISTS(SELECT 1 FROM display WHERE tag=?
                    AND asset=(SELECT id FROM cards WHERE path=?))
                    """,values + [.text(selected)]) == 1
            } else {
                keep = try db.scalar("SELECT EXISTS(SELECT 1 FROM cards WHERE path=? AND id IN (\(sql)))",
                                     [.text(selected)] + values) == 1
            }
        }
        return SoundPage(urls:urls,count:count,offset:start,keepsSelection:keep,labels:labels,versions:versions)
    }

    func begin(_ root: LibraryRoot) throws -> [String: DirectoryRecord] {
        let db = try database()
        try db.statement("""
            INSERT INTO sources(path,single,pending,lastOK) VALUES(?,?,1,0)
            ON CONFLICT(path) DO UPDATE SET pending=1, single=excluded.single
            """).execute([.text(root.path), .number(root.single ? 1 : 0)])
        var records: [String: DirectoryRecord] = [:]
        if !root.single {
            let read = try db.statement("SELECT path,stamp,children FROM folders WHERE path=? OR (path>=? AND path<?)")
            try read.bind([.text(root.path)] + Self.range(root.path))
            while try read.next() {
                let children = try JSONDecoder().decode([String].self, from: Data(read.text(2).utf8))
                records[read.text(0)] = DirectoryRecord(stamp: read.double(1), children: children)
            }
        }
        return records
    }

    func members(_ parent: String) throws -> Set<String> {
        let q = try database().statement("SELECT path FROM media WHERE parent=? AND live=1")
        try q.bind([.text(parent)])
        var paths: Set<String> = []
        while try q.next() { paths.insert(q.text(0)) }
        return paths
    }

    // Only changed rows cause a write. Checkpoints are written only after all chunks of a directory.
    func put(_ batch: [IndexedSound], in parent: String) throws -> Int {
        guard !batch.isEmpty else { return 0 }
        let db = try database()
        let write = try db.statement("""
            INSERT INTO media(path,parent,name,phrase,bytes,modified,live) VALUES(?,?,?,?,?,?,1)
            ON CONFLICT(path) DO UPDATE SET bytes=excluded.bytes,modified=excluded.modified,live=1
            WHERE media.bytes!=excluded.bytes OR media.modified!=excluded.modified OR media.live=0
            """)
        return try db.transaction {
            var changed = 0
            for file in batch {
                let name = (file.path as NSString).lastPathComponent
                changed += try write.execute([.text(file.path),.text(parent),.text(Self.folded(name)),
                                              .text(Self.folded(file.path)),.number(file.bytes),.real(file.modified)])
            }
            return changed
        }
    }

    private func writeFolder(_ path: String, _ record: DirectoryRecord, db: LibraryDatabase) throws {
        let list = String(decoding: try JSONEncoder().encode(record.children), as: UTF8.self)
        try db.statement("""
            INSERT INTO folders(path,stamp,children) VALUES(?,?,?)
            ON CONFLICT(path) DO UPDATE SET stamp=excluded.stamp,children=excluded.children
            WHERE folders.stamp!=excluded.stamp OR folders.children!=excluded.children
            """).execute([.text(path),.real(record.stamp),.text(list)])
    }

    func checkpoint(_ path: String, _ record: DirectoryRecord) throws {
        try Task.checkCancellation()
        try writeFolder(path,record,db:database())
    }

    // A failed or cancelled traversal never reaches the reconciliation transaction.
    // Even a successful traversal only hides missing records, never removes source files.
    func finish(_ root: LibraryRoot, missing: Set<String>, gone: Set<String>,
                delayed: [String:DirectoryRecord]) throws -> Int {
        let db = try database()
        try Task.checkCancellation()
        return try db.transaction {
            var hidden = 0
            if !missing.isEmpty || !gone.isEmpty {
                let hide = try db.statement("UPDATE media SET live=0 WHERE live=1 AND path=?")
                for path in missing { hidden += try hide.execute([.text(path)]) }
                let hideChildren = try db.statement("UPDATE media SET live=0 WHERE live=1 AND parent=?")
                let discardStamp = try db.statement("DELETE FROM folders WHERE path=?")
                for path in gone {
                    hidden += try hideChildren.execute([.text(path)])
                    try discardStamp.execute([.text(path)])
                }
                if hidden > 0 && !root.single {
                    let remaining = try db.scalar("SELECT EXISTS(SELECT 1 FROM media WHERE live=1 AND path>=? AND path<?)",Self.range(root.path))
                    guard remaining != 0 else { throw AudioProblem("本次目录意外为空，已保留上次索引。请检查磁盘连接或权限。") }
                }
            }
            for (path,record) in delayed { try writeFolder(path,record,db:db) }
            try db.statement("UPDATE sources SET pending=0,lastOK=? WHERE path=?")
                .execute([.real(Date().timeIntervalSince1970),.text(root.path)])
            return hidden
        }
    }
}
