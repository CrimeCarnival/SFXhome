import Foundation
import AVFoundation
import Accelerate

struct WaveVersion: Hashable {
    let bytes: Int64
    let tick: Int64
    init(bytes: Int64, modified: Double) {
        self.bytes = bytes
        self.tick = Int64(exactly:(modified * 1_000).rounded()) ?? .min
    }
    init(_ stamp: FileStamp) {
        self.init(bytes:Int64(stamp.size),modified:stamp.modified.timeIntervalSince1970)
    }
}

struct MiniWave: Equatable {
    static let bins = 128
    let peaks: [Float]
    let seconds: Double
    let sampled: Bool

    // A sparse pass can miss nearly every transient in a sequence of footsteps.
    static func needsSampling(seconds:Double, bytes:Int64) -> Bool {
        seconds > 90 || bytes > 18 * 1024 * 1024
    }

    static func reduced(_ peaks: [Float], seconds: Double) -> MiniWave {
        let count = min(peaks.count,bins)
        let values = (0..<count).map { p -> Float in
            let lo = p*peaks.count/count
            let hi = (p+1)*peaks.count/count
            return peaks[lo..<hi].max() ?? 0
        }
        return MiniWave(peaks:values,seconds:seconds,sampled:false)
    }
}

// One reader for the visible rows. It holds no database lock during NAS I/O.
// The selected clip always uses an independent, higher-priority task.
actor ThumbnailReader {
    func read(_ url: URL, version: WaveVersion) throws -> MiniWave {
        try Task.checkCancellation()
        return try autoreleasepool {
            let stamp = try FileStamp(url)
            guard WaveVersion(stamp) == version else { throw AudioProblem("文件已变更，请刷新音效库。") }
            try Task.checkCancellation()
            let file = try AVAudioFile(forReading:url)
            let frames = file.length
            let rate = file.processingFormat.sampleRate
            guard rate > 0, rate.isFinite, frames > 0, frames <= Int64(UInt32.max) else {
                throw AudioProblem("无法取得有效时长。")
            }
            let seconds = Double(frames)/rate
            let sample = MiniWave.needsSampling(seconds:seconds, bytes:version.bytes)
            let peaks = sample ? try overview(file) : try Clip.readPeaks(file,limit:MiniWave.bins)
            try Task.checkCancellation()
            try stamp.verify(url)
            return MiniWave(peaks:peaks,seconds:seconds,sampled:sample)
        }
    }

    // 32 short windows from head through tail, including a peak for each quarter window.
    // A complete envelope replaces this approximate long-file overview after selection.
    private func overview(_ file: AVAudioFile) throws -> [Float] {
        let width = min(Int64(4096),file.length)
        guard let buffer = AVAudioPCMBuffer(pcmFormat:file.processingFormat,frameCapacity:UInt32(width)),
              !file.processingFormat.isInterleaved, let samples = buffer.floatChannelData else {
            throw AudioProblem("无法读取预览采样。")
        }
        let windows = MiniWave.bins/4
        var bins = [Float](repeating:0,count:MiniWave.bins)
        for i in 0..<windows {
            try Task.checkCancellation()
            let pos = (file.length-width)*Int64(i)/Int64(windows-1)
            if file.framePosition != pos { file.framePosition = pos }
            try file.read(into:buffer,frameCount:UInt32(width))
            let n = Int(buffer.frameLength)
            guard n >= 4 else { throw AudioProblem("无法定位预览采样。") }
            for q in 0..<4 {
                let lo = q*n/4, hi = (q+1)*n/4
                for ch in 0..<Int(file.processingFormat.channelCount) {
                    var peak: Float = 0
                    vDSP_maxmgv(samples[ch]+lo,1,&peak,vDSP_Length(hi-lo))
                    bins[i*4+q] = max(bins[i*4+q],peak)
                }
            }
        }
        return bins
    }
}

actor WaveCache {
    nonisolated let reader = ThumbnailReader()
    private let location: URL
    private var connection: LibraryDatabase?
    private var writes = 0

    init(index:URL) {
        let base = index == LibraryIndex.defaultURL ?
            FileManager.default.urls(for:.cachesDirectory,in:.userDomainMask)[0]
                .appendingPathComponent("SFXhome-Mac",isDirectory:true) : index.deletingLastPathComponent()
        location = base.appendingPathComponent("Waves-v1.sqlite3",isDirectory:false)
    }

    private func database() throws -> LibraryDatabase {
        if let connection { return connection }
        let db = try LibraryDatabase(at:location,waves:true)
        connection = db
        return db
    }

    private func key(_ url:URL,_ track:Int,_ version:WaveVersion) -> [SQLField] {
        [.text(url.path),.number(Int64(track)),.number(version.bytes),.number(version.tick)]
    }

    private func floats(_ data:Data?) -> [Float]? {
        guard let data, data.count % 4 == 0 else { return nil }
        var out = [Float](repeating:0,count:data.count/4)
        _ = out.withUnsafeMutableBytes { data.copyBytes(to:$0) }
        guard out.allSatisfy({ $0.isFinite && $0 >= 0 }) else { return nil }
        return out
    }

    func thumbnail(_ url:URL, version:WaveVersion, track:Int = 0) -> MiniWave? {
        do {
            try Task.checkCancellation()
            let read = try database().statement("""
                SELECT small,duration,approx FROM waves WHERE path=? AND track=? AND bytes=? AND tick=?
                """)
            try read.bind(key(url,track,version))
            guard try read.next(), let values = floats(read.blob(0,limit:MiniWave.bins*4)),
                  read.double(1).isFinite, read.double(1)>0 else { return nil }
            return MiniWave(peaks:values,seconds:read.double(1),sampled:read.int(2) != 0)
        } catch { return nil }
    }

    func detail(_ clip:Clip, track:Int) -> [Float]? {
        do {
            try Task.checkCancellation()
            let read = try database().statement("""
                SELECT full,duration FROM waves WHERE path=? AND track=? AND bytes=? AND tick=?
                """)
            try read.bind(key(clip.url,track,WaveVersion(clip.stamp)))
            guard try read.next(), read.double(1) == clip.duration,
                  let values = floats(read.blob(0,limit:65536*4)), values.count == min(Int(clip.frames),65536)
            else { return nil }
            return values
        } catch { return nil }
    }

    func store(_ mini:MiniWave, url:URL, version:WaveVersion, track:Int = 0, detail:[Float]? = nil) {
        do {
            try Task.checkCancellation()
            let db = try database()
            let args = key(url,track,version) + [
                .real(mini.seconds),.number(mini.sampled ? 1 : 0),.blob(mini.peaks.withUnsafeBytes { Data($0) }),
                .blob((detail ?? []).withUnsafeBytes { Data($0) }),.real(Date().timeIntervalSince1970)
            ]
            // Never replace a detailed result with a late, sampled thumbnail.
            try db.statement("""
                INSERT INTO waves(path,track,bytes,tick,duration,approx,small,full,saved)
                VALUES(?,?,?,?,?,?,?,NULLIF(?,X''),?)
                ON CONFLICT(path,track) DO UPDATE SET bytes=excluded.bytes,tick=excluded.tick,
                    duration=excluded.duration,approx=excluded.approx,small=excluded.small,
                    full=excluded.full,saved=excluded.saved
                WHERE waves.bytes!=excluded.bytes OR waves.tick!=excluded.tick OR
                      waves.full IS NULL OR excluded.full IS NOT NULL
                """).execute(args)
            writes += 1
            if detail != nil {
                try db.exec("""
                    UPDATE waves SET full=NULL WHERE rowid IN
                      (SELECT rowid FROM waves WHERE full IS NOT NULL ORDER BY saved DESC LIMIT -1 OFFSET 96)
                    """)
            }
            if writes % 64 == 0 {
                try db.exec("""
                    DELETE FROM waves WHERE rowid IN (SELECT rowid FROM waves ORDER BY saved DESC LIMIT -1 OFFSET 20000)
                    """)
            }
        } catch { /* A full or unavailable cache never blocks playback. */ }
    }
}
