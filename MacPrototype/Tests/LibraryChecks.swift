import Foundation

@main @MainActor
struct LibraryChecks {
    static func require(_ condition: Bool, _ message: String) throws {
        if !condition { throw AudioProblem(message) }
    }

    static func fixture(_ dir: URL, _ path: String) throws {
        let file = dir.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data([1,2,3]).write(to: file, options: .withoutOverwriting)
    }

    static func runFixtures(_ dir: URL) async throws {
        let db = dir.appendingPathComponent("Testing.sqlite3")
        let store = LibraryIndex(location: db)
        let base = dir.appendingPathComponent("FX", isDirectory: true)
        for i in 0..<451 { try fixture(base, "Clip\(i).WAV") }
        for f in ["脚步/RaIn 100%_1.flac", "城外/RaIn 100%_1.flac", "城外/Café.mp3",
                  "Eagle.library/images/other.info/hidden.wav", "Film.fcpbundle/hidden.mp4",
                  ".hidden.wav", "@eaDir/hidden.m4a", "#recycle/sound.mp3", "draft.wma"] {
            try fixture(base,f)
        }
        let sibling = dir.appendingPathComponent("FX2", isDirectory: true)
        try fixture(sibling,"Clip1.WAV")
        try FileManager.default.createSymbolicLink(at: base.appendingPathComponent("link"), withDestinationURL: sibling)
        let root = try LibraryScan.resolve(base)
        do {
            _ = try LibraryScan.resolve(base.appendingPathComponent("Eagle.library/images/other.info/hidden.wav"))
            throw AudioProblem("unexpected package access")
        } catch let e as AudioProblem where e.localizedDescription.contains("Eagle") {}
        do {
            _ = try await Task {
                try await LibraryScan.run(root, index: store) { state in
                    if state.inspected > 0 { withUnsafeCurrentTask { $0?.cancel() } }
                }
            }.value
            throw AudioProblem("cancel ignored")
        } catch is CancellationError {}
        let reopened = LibraryIndex(location: db)
        let partial = try await reopened.page()
        try require(partial.count == 200, "incomplete page after interruption")
        try require(try await reopened.roots().first?.pending == true, "resume flag")
        let resumed = try await LibraryScan.run(root, index: reopened)
        try require(resumed.changed == 254 && resumed.directories == 3, "resume, package or symlink exclusion")
        let unchanged = try await LibraryScan.run(root, index: reopened)
        try require(unchanged.reused == 3 && unchanged.changed == 0 && unchanged.inspected == 0, "incremental pass")
        let sub = try LibraryScan.resolve(base.appendingPathComponent("脚步"))
        _ = try await LibraryScan.run(sub, index: reopened)
        _ = try await LibraryScan.run(try LibraryScan.resolve(sibling), index: reopened)
        try require(try await reopened.roots().count == 2, "overlapping sources")
        let first = try await reopened.page()
        let second = try await reopened.page(offset: 200, selected: first.urls.first?.path)
        let last = try await reopened.page(offset: 99_000)
        try require(second.keepsSelection && last.offset == 400 && last.urls.count == 55, "page edge")
        try require(Set(first.urls + second.urls + last.urls).count == 455, "duplicate path or page gap")
        try require(try await reopened.page(scope: root.path).count == 454, "sibling prefix")
        try require(try await reopened.page("RAIN %_").count == 2, "case, literal wildcard, duplicate basename")
        let found = try await reopened.page("  脚步  rain .flAC",selected: first.urls.first?.path)
        try require(found.count == 1 && !found.keepsSelection, "multiple terms or selection")
        try require(try await reopened.page("Cafe\u{301}").count == 1, "Unicode normalization")
        try require(try await reopened.page("' OR 1=1").count == 0, "SQL punctuation")
        print("PASS cancellation, reopen, resume, exclusions, stable pages, scope, mixed-language search")

        try fixture(base,"脚步/new.m4v")
        let nested = try await LibraryScan.run(root, index: reopened)
        try require(nested.reused == 2 && nested.changed == 1, "addition in nested folder")
        let phantom = root.path + "/missing.mp3"
        _ = try await reopened.put([IndexedSound(path:phantom,bytes:1,modified:0)],in:root.path)
        let old = root.path + "/old"
        try await reopened.checkpoint(old, DirectoryRecord(stamp:1,children:[]))
        _ = try await reopened.put([IndexedSound(path:old+"/phantom.wav",bytes:1,modified:0)],in:old)
        do {
            _ = try await Task {
                try await LibraryScan.run(root, index: reopened, deep:true) { _ in
                    withUnsafeCurrentTask { $0?.cancel() }
                }
            }.value
            throw AudioProblem("cancel ignored")
        } catch is CancellationError {}
        try require(try await reopened.page().count == 458, "early disappearance")
        // A cancelled pass keeps the batches it already wrote. Inject the stale size after it exits.
        _ = try await reopened.put([IndexedSound(path:root.path+"/Clip1.WAV",bytes:999,modified:0)],in:root.path)
        let deep = try await LibraryScan.run(root, index: reopened, deep: true)
        try require(deep.hidden == 2 && deep.changed == 1, "deep refresh \(deep)")
        try require(try await reopened.page().count == 456, "healthy reconciliation")
        let empty = dir.appendingPathComponent("Empty")
        try FileManager.default.createDirectory(at: empty, withIntermediateDirectories: false)
        let scratch = try LibraryScan.resolve(empty)
        _ = try await reopened.put([IndexedSound(path:scratch.path+"/previous.mp3",bytes:3,modified:0)],in:scratch.path)
        do {
            _ = try await LibraryScan.run(scratch, index:reopened)
            throw AudioProblem("empty scan hid entire library")
        } catch let e as AudioProblem where e.localizedDescription.contains("意外为空") {}
        try require(try await reopened.page(scope:scratch.path).count == 1, "empty scan rollback")
        let broken = dir.appendingPathComponent("Broken.sqlite3")
        let sample = Data(repeating:42,count:512)
        try sample.write(to:broken,options:.withoutOverwriting)
        do {
            _ = try await LibraryIndex(location:broken).page()
            throw AudioProblem("corrupt index accepted")
        } catch let e as AudioProblem where e.localizedDescription.contains("本机索引") {}
        try require(try Data(contentsOf:broken) == sample, "corrupt index overwritten")
        print("PASS nested delta, interrupted reconciliation, complete check, missing files, empty and damaged index protection")

        let standalone = LibraryIndex(location: dir.appendingPathComponent("Reconnect.sqlite3"))
        let disk = dir.appendingPathComponent("Returning",isDirectory:true)
        let returning = LibraryRoot(path:disk.path,single:false)
        _ = try await standalone.begin(returning)
        _ = try await standalone.put([IndexedSound(path:disk.path+"/clip.mp3",bytes:3,modified:0)],in:disk.path)
        let studio = Studio(index:standalone)
        try await studio.reloadRoots()
        studio.checkAvailability()
        await studio.checkJob?.value
        try require(studio.unavailable == [disk.path], "missing root")
        try fixture(disk,"clip.mp3")
        try fixture(disk,"new.wav")
        studio.checkAvailability()
        await studio.checkJob?.value
        await studio.scanJob?.value
        try require(studio.unavailable.isEmpty && studio.total == 2 && studio.sources.first?.pending == false, "reconnect")
        studio.search = "wav"
        studio.search = "nonsense"
        studio.search = "clip mp3"
        await studio.pageJob?.value
        try require(studio.files.count == 1 && studio.files.first?.lastPathComponent == "clip.mp3", "stale query")
        studio.rescan(deep:true)
        studio.cancelScan()
        try require(studio.paused && !studio.scanning && studio.total==1, "pause lost search")
        studio.resumeScan()
        await studio.scanJob?.value
        try require(!studio.paused && !studio.scanning && studio.queuedRoots.isEmpty && studio.total==1 &&
                    studio.progress.directories==1 && studio.progress.inspected==2, "resume did not finish full scan")
        print("PASS disconnected folder, automatic refresh on return, latest query wins, pause/resume with filter")
    }

    static func offline(_ db: URL, count: Int) async throws {
        let studio = Studio(index: LibraryIndex(location:db))
        try await studio.reloadRoots()
        try require(studio.sources.count == 1 && studio.sources[0].path.hasPrefix("/Volumes/SFXhome-Offline-"), "test copy only")
        studio.requestPage(0)
        studio.checkAvailability(refresh:true)
        await studio.checkJob?.value
        await studio.pageJob?.value
        try require(studio.unavailable.count == 1 && studio.total == count, "offline cache not available")
        if let file = studio.files.first {
            studio.select(file,autoplay:true)
            try require(studio.isOffline(file) && !studio.playing && !studio.loading && !studio.saveAllowed, "offline playback")
        }
        if count > 200 {
            studio.turnPage(1)
            await studio.pageJob?.value
            try require(studio.offset == 200, "offline page")
        }
        studio.search = "脚步"
        await studio.pageJob?.value
        let hits = studio.total
        studio.search = ""
        await studio.pageJob?.value
        studio.rescan(deep:true)
        await studio.scanJob?.value
        try require(studio.total == count && studio.unavailable.count == 1 && studio.warning != nil, "offline rescan")
        let after = try await LibraryIndex(location:db).page()
        try require(after.count == count, "offline records lost")
        print("PASS disconnected copy \(count) records, 脚步 \(hits), page, playback guard, failed refresh, reopen \(after.count)")
        let terms = ["转场","脚步","雨","rain","hit","whoosh","鼓","钢琴","古风","悬疑","企业","紧张","落","云","音效","环境","song","fx","门","恐怖"]
        var times = [Double]()
        for i in 0..<100 {
            let started = ProcessInfo.processInfo.systemUptime
            studio.search = terms[i % terms.count]
            await studio.pageJob?.value
            try require(!studio.querying && studio.files.count == min(SoundPage.size,studio.total), "published page")
            times.append((ProcessInfo.processInfo.systemUptime - started)*1000)
        }
        times.sort()
        print("PASS offline model including typing delay p50=\(times[49]) ms p95=\(times[94]) ms max=\(times[99]) ms")
    }

    static func main() async {
        let args = CommandLine.arguments
        do {
            let dir = URL(fileURLWithPath:args[1],isDirectory:true).resolvingSymlinksInPath()
            try await runFixtures(dir)
            if args.count == 3, let count = Int(args[2]) {
                try await offline(dir.appendingPathComponent("Offline.sqlite3"), count:count)
            }
        } catch {
            print("FAIL \(error.localizedDescription)")
            exit(1)
        }
    }
}
