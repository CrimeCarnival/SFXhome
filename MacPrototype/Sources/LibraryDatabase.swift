import Foundation
import SQLite3

// These handles stay inside LibraryIndex. No file-system calls to the source volume are
// made while holding a SQLite transaction.
private func databaseError(_ handle: OpaquePointer?) -> AudioProblem {
    let detail = handle.map { String(cString: sqlite3_errmsg($0)) } ?? "无法打开数据库"
    return AudioProblem("本机索引不可用，原文件未改动。\(detail)")
}

enum SQLField {
    case text(String), number(Int64), real(Double), blob(Data)
}

final class SQLStatement {
    private let db: OpaquePointer
    private let statement: OpaquePointer

    init(_ db: OpaquePointer, _ sql: String) throws {
        self.db = db
        var st: OpaquePointer?
        guard sqlite3_prepare_v2(db, sql, -1, &st, nil) == SQLITE_OK, let st else { throw databaseError(db) }
        statement = st
    }
    deinit { sqlite3_finalize(statement) }

    func bind(_ fields: [SQLField]) throws {
        sqlite3_reset(statement)
        guard Int(sqlite3_bind_parameter_count(statement)) == fields.count else { throw AudioProblem("索引参数异常。") }
        let copy = unsafeBitCast(-1, to: sqlite3_destructor_type.self)
        for (i, field) in fields.enumerated() {
            let n = Int32(i + 1)
            let result: Int32
            switch field {
            case .text(let s): result = sqlite3_bind_text(statement, n, s, -1, copy)
            case .number(let v): result = sqlite3_bind_int64(statement, n, v)
            case .real(let v): result = sqlite3_bind_double(statement, n, v)
            case .blob(let data):
                result = data.withUnsafeBytes {
                    sqlite3_bind_blob(statement,n,$0.baseAddress,Int32(data.count),copy)
                }
            }
            if result != SQLITE_OK { throw databaseError(db) }
        }
    }

    func next() throws -> Bool {
        switch sqlite3_step(statement) {
        case SQLITE_ROW: return true
        case SQLITE_DONE: return false
        case SQLITE_INTERRUPT: throw CancellationError()
        default: throw databaseError(db)
        }
    }

    @discardableResult func execute(_ fields: [SQLField] = []) throws -> Int {
        try bind(fields)
        while try next() {}
        return Int(sqlite3_changes(db))
    }

    func text(_ col: Int32) -> String { sqlite3_column_text(statement, col).map { String(cString: $0) } ?? "" }
    func int(_ col: Int32) -> Int64 { sqlite3_column_int64(statement, col) }
    func double(_ col: Int32) -> Double { sqlite3_column_double(statement, col) }
    func blob(_ col: Int32, limit: Int) -> Data? {
        let size = Int(sqlite3_column_bytes(statement,col))
        guard size > 0, size <= limit, let bytes = sqlite3_column_blob(statement,col) else { return nil }
        return Data(bytes:bytes,count:size)
    }
}

final class LibraryDatabase {
    let handle: OpaquePointer
    init(at url: URL, catalog: Bool = false, waves: Bool = false) throws {
        if !catalog {
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        }
        var connection: OpaquePointer?
        let flags = catalog ? SQLITE_OPEN_READONLY : SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE
        let status = sqlite3_open_v2(url.path, &connection, flags | SQLITE_OPEN_FULLMUTEX, nil)
        guard status == SQLITE_OK, let connection else {
            let issue = databaseError(connection)
            if let connection { sqlite3_close_v2(connection) }
            throw issue
        }
        handle = connection
        sqlite3_busy_timeout(handle, 2500)
        let version = try scalar("PRAGMA user_version")
        if waves {
            if version == 0, try scalar("SELECT count(*) FROM sqlite_master WHERE type='table'") == 0 {
                try exec("""
                    BEGIN IMMEDIATE;
                    CREATE TABLE waves(path TEXT NOT NULL,track INTEGER NOT NULL,bytes INTEGER NOT NULL,
                        tick INTEGER NOT NULL,duration REAL NOT NULL,approx INTEGER NOT NULL,
                        small BLOB NOT NULL,full BLOB,saved REAL NOT NULL, PRIMARY KEY(path,track));
                    CREATE INDEX recentWave ON waves(saved DESC);
                    CREATE INDEX recentDetail ON waves(saved DESC) WHERE full IS NOT NULL;
                    PRAGMA application_id=1397119026;
                    PRAGMA user_version=1;
                    COMMIT;
                    """)
            }
            guard try scalar("PRAGMA application_id")==1397119026, try scalar("PRAGMA user_version")==1 else {
                throw AudioProblem("无法使用波形缓存。")
            }
            try exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA cache_size=-4096;")
            return
        }
        if catalog {
            guard (1...2).contains(version), try scalar("PRAGMA application_id") == 1397119025 else {
                throw AudioProblem("标签库版本不匹配，普通文件搜索仍可用。")
            }
            try exec("PRAGMA query_only=ON; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-24576;")
            return
        }
        guard version == 0 || version == 1 else { throw AudioProblem("索引来自其他版本，已停止写入。") }
        if version == 0 {
            guard try scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table'") == 0 else {
                throw AudioProblem("本机索引结构无法识别，已保留原数据。")
            }
            try exec("""
                BEGIN IMMEDIATE;
                CREATE TABLE sources(path TEXT PRIMARY KEY, single INTEGER NOT NULL, pending INTEGER NOT NULL, lastOK REAL NOT NULL);
                CREATE TABLE folders(path TEXT PRIMARY KEY, stamp REAL NOT NULL, children TEXT NOT NULL);
                CREATE TABLE media(path TEXT UNIQUE NOT NULL, parent TEXT NOT NULL, name TEXT NOT NULL,
                    phrase TEXT NOT NULL, bytes INTEGER NOT NULL, modified REAL NOT NULL, live INTEGER NOT NULL);
                CREATE INDEX inFolder ON media(parent,live);
                CREATE INDEX browse ON media(name,path,phrase) WHERE live=1;
                PRAGMA user_version=1;
                COMMIT;
                """)
        } else {
            // Fail closed on schema damage. Never recreate or replace an existing database.
            _ = try statement("SELECT path,single,pending,lastOK FROM sources")
            _ = try statement("SELECT path,stamp,children FROM folders")
            _ = try statement("SELECT path,parent,name,phrase,bytes,modified,live FROM media")
        }
        try exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-32768;")
    }
    deinit { sqlite3_close_v2(handle) }

    func statement(_ sql: String) throws -> SQLStatement { try SQLStatement(handle, sql) }
    func scalar(_ sql: String, _ args: [SQLField] = []) throws -> Int {
        let st = try statement(sql)
        try st.bind(args)
        guard try st.next() else { throw databaseError(handle) }
        return Int(st.int(0))
    }
    func exec(_ sql: String) throws {
        guard sqlite3_exec(handle, sql, nil, nil, nil) == SQLITE_OK else { throw databaseError(handle) }
    }
    func transaction<T>(_ body: () throws -> T) throws -> T {
        try exec("BEGIN IMMEDIATE")
        do {
            let result = try body()
            try Task.checkCancellation()
            try exec("COMMIT")
            return result
        } catch {
            try? exec("ROLLBACK")
            throw error
        }
    }
}
