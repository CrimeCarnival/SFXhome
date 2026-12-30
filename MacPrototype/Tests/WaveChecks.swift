import AVFoundation
import Foundation

@main @MainActor
struct WaveChecks {
    static func check(_ condition:Bool,_ label:String) throws {
        if !condition { throw AudioProblem(label) }
    }
    static func wait(_ condition: () -> Bool) async throws {
        let limit = Date().addingTimeInterval(45)
        while !condition() {
            if Date() > limit { throw AudioProblem("test timed out") }
            try await Task.sleep(nanoseconds:5_000_000)
        }
    }
    static func now() -> Double { ProcessInfo.processInfo.systemUptime * 1000 }

    static func main() async {
        do {
            let args = CommandLine.arguments
            let index = URL(fileURLWithPath:args[1],isDirectory:true).appendingPathComponent("Check.sqlite3")
            let input = URL(fileURLWithPath:args[2],isDirectory:false)
            let paths = try JSONDecoder().decode([String].self,from:Data(contentsOf:input))
            let cache = WaveCache(index:index)
            let reopened = WaveCache(index:index)
            var urls: [URL] = []
            var failures = 0
            var cachedMS = 0.0
            for (i,path) in paths.enumerated() {
                let file = URL(fileURLWithPath:path,isDirectory:false)
                let version = WaveVersion(try FileStamp(file))
                let start = now()
                do {
                    let thumb = try await cache.reader.read(file,version:version)
                    let ms = now()-start
                    try check(!thumb.peaks.isEmpty && thumb.peaks.count<=128 && thumb.peaks.allSatisfy { $0.isFinite && $0>=0 }, "thumbnail")
                    try check(thumb.sampled == (thumb.seconds>90 || version.bytes>18*1024*1024), "preview coverage")
                    await cache.store(thumb,url:file,version:version)
                    let t = now()
                    let loaded = await reopened.thumbnail(file,version:version)
                    cachedMS += now()-t
                    try check(loaded==thumb, "thumbnail persistence")
                    try check(await reopened.thumbnail(file,version:version,track:1)==nil, "track identity")
                    let changed = WaveVersion(bytes:version.bytes+1,modified:Double(version.tick)/1000)
                    try check(await reopened.thumbnail(file,version:changed)==nil, "size invalidation")
                    let newer = WaveVersion(bytes:version.bytes,modified:Double(version.tick)/1000+1)
                    try check(await reopened.thumbnail(file,version:newer)==nil, "timestamp invalidation")
                    urls.append(file)
                    print(i,file.pathExtension,thumb.sampled ? "sampled" : "exact",Int(ms),"ms",Int(thumb.seconds),"s")
                } catch {
                    print("ERROR",i,file.pathExtension,error.localizedDescription)
                    failures += 1
                }
                fflush(stdout)
            }
            print("cached page",cachedMS,"ms")
            try check(failures==0 && urls.count>1, "failed thumbnails \(failures)")
            let studio = Studio(index:LibraryIndex(location:index))
            studio.select(urls[0])
            try await wait { !studio.loading }
            guard let first = studio.clip else { throw AudioProblem(studio.warning ?? "no clip") }
            try check(studio.preparingWave && studio.saveAllowed,"waveform blocked clip readiness")
            studio.setRange(Region(first:0,last:min(first.frames,128)))
            try await wait { !studio.preparingWave }
            guard let peaks = studio.clip?.peaks else { throw AudioProblem("lost clip") }
            try check(peaks.count == min(65536,Int(first.frames)) && studio.selection.first == 0,"lost selection")
            let thumb = MiniWave(peaks:[0],seconds:first.duration,sampled:true)
            await cache.store(thumb,url:first.url,version:WaveVersion(first.stamp))
            try check(await reopened.detail(first,track:0)==peaks,"late preview replaced details")
            try check(await reopened.detail(first,track:1)==nil,"stale detail")
            studio.select(urls.last!)
            studio.select(urls[0])
            try await wait { !studio.loading && !studio.preparingWave }
            try check(studio.clip?.url == urls[0] && studio.clip?.peaks == peaks,"late switch")
            studio.clear()
            print("PASS detail, cache, invalidation, track isolation, preserved range and rapid selection")

            // Overlap a queued thumbnail with each new selection. The GUI normally cancels
            // the thumbnail when selection starts, so this also tests a slow read in flight.
            for i in urls.indices {
                let other = urls[(i+1) % urls.count]
                let version = WaveVersion(try FileStamp(other))
                let reader = studio.waves.reader
                let background = Task.detached(priority:.utility) {
                    try await reader.read(other,version:version)
                }
                let start = now()
                studio.select(urls[i])
                try await wait { !studio.loading }
                let elapsed = now()-start
                background.cancel()
                _ = await background.result
                try check(studio.clip?.url == urls[i] && studio.saveAllowed, studio.warning ?? "blocked selection")
                studio.clear()
                print(i,urls[i].pathExtension,"selectionMS",Int(elapsed))
                fflush(stdout)
            }
            print("PASS selection with thumbnail worker")
        } catch {
            print("FAIL",error.localizedDescription)
            exit(1)
        }
    }
}
