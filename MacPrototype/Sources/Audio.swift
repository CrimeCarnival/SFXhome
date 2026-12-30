import Foundation
import AVFoundation
import AudioToolbox
import Accelerate

struct AudioProblem: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

struct FileStamp: Equatable {
    let size: Int
    let modified: Date
    let identifier: UInt64

    init(_ url: URL) throws {
        let a = try FileManager.default.attributesOfItem(atPath: url.path)
        guard a[.type] as? FileAttributeType == .typeRegular,
              let size = a[.size] as? NSNumber, let modified = a[.modificationDate] as? Date
        else { throw AudioProblem("无法读取音频。请检查文件位置和权限。") }
        self.size = size.intValue
        self.modified = modified
        self.identifier = (a[.systemFileNumber] as? NSNumber)?.uint64Value ?? 0
    }

    func verify(_ file: URL) throws {
        guard (try? FileStamp(file)) == self else {
            throw AudioProblem("文件已更改或离线，请接回磁盘并重新打开文件。")
        }
    }
}

struct Clip {
    let url: URL
    let stamp: FileStamp
    let preview: PreviewPCM?
    private let previewStamp: FileStamp?
    var pcmURL: URL { preview?.url ?? url }
    let frames: Int64
    let rate: Double
    let bits: Int
    let channels: Int
    let streamed: Bool
    private(set) var peaks: [Float]
    var duration: Double { Double(frames) / rate }

    static func isPackedPCM(_ f: AudioStreamBasicDescription) -> Bool {
        f.mFormatID == kAudioFormatLinearPCM &&
        f.mFormatFlags & kAudioFormatFlagIsFloat == 0 &&
        f.mFormatFlags & kAudioFormatFlagIsSignedInteger != 0 &&
        [16,24].contains(f.mBitsPerChannel) && [1,2].contains(f.mChannelsPerFrame) &&
        f.mBytesPerFrame == f.mBitsPerChannel / 8 * f.mChannelsPerFrame
    }

    func verify() throws {
        try stamp.verify(url)
        try previewStamp?.verify(pcmURL)
    }

    static func canStream(_ file: AVAudioFile, at url: URL) -> Bool {
        let src = file.fileFormat.streamDescription.pointee
        guard [1,2].contains(src.mChannelsPerFrame), file.processingFormat.channelCount == src.mChannelsPerFrame,
              file.processingFormat.commonFormat == .pcmFormatFloat32, !file.processingFormat.isInterleaved,
              file.length > 0, file.length <= Int64(UInt32.max) else { return false }
        switch url.pathExtension.lowercased() {
        case "mp3": return src.mFormatID == kAudioFormatMPEGLayer3
        case "flac": return src.mFormatID == kAudioFormatFLAC
        case "m4a": return src.mFormatID == kAudioFormatMPEG4AAC || src.mFormatID == kAudioFormatAppleLossless
        default: return false
        }
    }

    init(_ url: URL, waveform: Bool = true, preview: PreviewPCM? = nil,
         opened: AVAudioFile? = nil, original: FileStamp? = nil) throws {
        self.url = url
        stamp = try original ?? FileStamp(url)
        self.preview = preview
        previewStamp = try preview.map { try FileStamp($0.url) }
        let audio = try opened ?? AVAudioFile(forReading: preview?.url ?? url)
        let format = audio.fileFormat.streamDescription.pointee
        streamed = preview == nil && Self.canStream(audio, at:url)
        rate = audio.processingFormat.sampleRate
        bits = streamed ? 24 : Int(format.mBitsPerChannel)
        channels = Int(format.mChannelsPerFrame)
        frames = audio.length
        guard streamed || Self.isPackedPCM(format), rate.isFinite, rate > 0, frames > 0, frames <= Int64(UInt32.max)
        else { throw AudioProblem("音频为空、过长或不能转为单声道或立体声。") }
        peaks = waveform ? try Self.readPeaks(audio) : []
        try verify()
    }

    // Decode in blocks. Preserve the strongest sample in either channel, including the last frame.
    func withPeaks(_ values: [Float]) -> Clip {
        var copy = self
        copy.peaks = values
        return copy
    }

    func detailedPeaks() throws -> [Float] {
        try Task.checkCancellation()
        let file = try AVAudioFile(forReading:pcmURL)
        guard file.length == frames else { throw AudioProblem("读取期间文件长度变化，请重新打开。") }
        let values = try Self.readPeaks(file)
        try verify()
        return values
    }

    static func readPeaks(_ audio: AVAudioFile, limit: Int = 65536) throws -> [Float] {
        guard audio.length > 0, audio.length <= Int64(UInt32.max), limit > 0 else {
            throw AudioProblem("无法读取空音频或过长的波形。")
        }
        let count = min(limit, Int(audio.length))
        var peaks = [Float](repeating: 0, count: count)
        guard let buffer = AVAudioPCMBuffer(pcmFormat: audio.processingFormat, frameCapacity: 65536),
              !audio.processingFormat.isInterleaved,
              let samples = buffer.floatChannelData else { throw AudioProblem("无法读取波形。") }
        var start = 0
        let length = Int(audio.length)
        let channels = Int(audio.processingFormat.channelCount)
        if audio.framePosition != 0 { audio.framePosition = 0 }
        while start < length {
            try Task.checkCancellation()
            try audio.read(into: buffer, frameCount: UInt32(min(65536, length - start)))
            guard buffer.frameLength > 0 else { throw AudioProblem("音频提前结束，文件可能不完整。") }
            var i = 0
            while i < Int(buffer.frameLength) {
                let p = (start + i) * count / length
                let end = min(Int(buffer.frameLength), ((p + 1) * length + count - 1) / count - start)
                for channel in 0..<channels {
                    var peak: Float = 0
                    vDSP_maxmgv(samples[channel] + i, 1, &peak, vDSP_Length(end-i))
                    peaks[p] = max(peaks[p], peak)
                }
                i = end
            }
            start += Int(buffer.frameLength)
        }
        return peaks
    }

    func frame(_ seconds: Double) -> Int64 {
        Int64((min(duration, max(0, seconds)) * rate).rounded())
    }
}

// All cuts use the same half-open frame interval for audition and export.
struct Region: Equatable {
    var first: Int64?
    var last: Int64?

    func range(in clip: Clip) -> Range<Int64>? {
        if first == nil && last == nil { return 0..<clip.frames }
        guard let first, let last, first >= 0, first < last, last <= clip.frames else { return nil }
        return first..<last
    }

    var empty: Bool { first == nil && last == nil }
}

struct Delivery {
    let url: URL
    let stamp: FileStamp
    let frames: Int64
    let rate: Double

    func verify() throws { try stamp.verify(url) }
}

enum ProjectAudio {
    static let folderName = "SFXhome Audio"

    static func destination(_ project: URL) throws -> URL {
        let root = project.standardizedFileURL.resolvingSymlinksInPath()
        guard try root.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true,
              !root.pathComponents.contains(where: { $0.lowercased().hasSuffix(".fcpbundle") })
        else { throw AudioProblem("请选择普通项目文件夹，请勿写入 Final Cut Pro 资源库包。") }
        let dir = root.lastPathComponent == folderName ? root : root.appendingPathComponent(folderName, isDirectory: true)
        if !FileManager.default.fileExists(atPath: dir.path) {
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: false)
        }
        let values = try dir.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
        guard values.isDirectory == true, values.isSymbolicLink != true else {
            throw AudioProblem("项目音效目录不可用，请选择其他位置。")
        }
        return dir
    }

    static func save(_ clip: Clip, selection: Region, project: URL) throws -> Delivery {
        guard let range = selection.range(in: clip) else { throw AudioProblem("请先设置有效的入点和出点。") }
        try clip.verify()
        let dir = try destination(project)
        let length = Int64(range.count)
        let bytes = range.count * clip.channels * (clip.bits / 8)
        guard bytes < Int(UInt32.max) - 65536 else { throw AudioProblem("WAV 超过 4 GB，请缩短选区。") }
        let temp = dir.appendingPathComponent(".sfxhome-\(UUID().uuidString).wav")
        let wholeWAV = selection.empty && clip.preview == nil && ["wav","wave"].contains(clip.url.pathExtension.lowercased())
        if wholeWAV {
            try FileManager.default.copyItem(at: clip.url, to: temp)
        } else if clip.streamed {
            try autoreleasepool { try renderStream(clip, range:range, to:temp) }
        } else {
            try render(clip, range: range, to: temp)
        }
        // Only this invocation's newly created staging file can be discarded.
        var staged = true
        defer { if staged { try? FileManager.default.removeItem(at: temp) } }
        try clip.verify()
        let check = try Clip(temp, waveform: false)
        guard check.frames == length, check.rate == clip.rate, check.channels == clip.channels, check.bits == clip.bits
        else { throw AudioProblem("文件校验未通过，请检查磁盘空间。") }

        var title = clip.url.deletingPathExtension().lastPathComponent
        while title.utf8.count > 155 { title.removeLast() }
        if title.hasPrefix(".") || title.isEmpty { title = "SFX_" + title }
        if let preview = clip.preview, preview.trackCount > 1 {
            title += "_T\(preview.trackIndex + 1)"
        }
        func ms(_ f: Int64) -> String { String(format: "%06lld", Int64((Double(f) * 1000 / clip.rate).rounded())) }
        let tag = selection.empty ? "full" : "\(ms(range.lowerBound))-\(ms(range.upperBound))"
        for number in 1...9999 {
            let name = String(format: "%@_%@_v%02d.wav", title, tag, number)
            let target = dir.appendingPathComponent(name)
            // Exclusive same-directory rename prevents overwrites even when saves race.
            if renamex_np(temp.path, target.path, UInt32(RENAME_EXCL)) == 0 {
                staged = false
                return Delivery(url: target, stamp: try FileStamp(target), frames: length, rate: clip.rate)
            }
            if errno != EEXIST { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        }
        throw AudioProblem("同名版本过多，请选择其他项目文件夹。")
    }

    // Use the same decoder as playback. Decode from zero so a seek table or MP3 preroll
    // cannot shift the saved range relative to the corresponding full-file export.
    private static func renderStream(_ clip: Clip, range: Range<Int64>, to url: URL) throws {
        let input = try AVAudioFile(forReading:clip.url)
        guard input.length == clip.frames, input.processingFormat.sampleRate == clip.rate,
              input.processingFormat.channelCount == clip.channels,
              let buffer = AVAudioPCMBuffer(pcmFormat:input.processingFormat,frameCapacity:65536) else {
            throw AudioProblem("原文件发生变化，请重新打开。")
        }
        let settings: [String:Any] = [
            AVFormatIDKey:kAudioFormatLinearPCM, AVNumberOfChannelsKey:clip.channels, AVSampleRateKey:clip.rate,
            AVLinearPCMBitDepthKey:24, AVLinearPCMIsFloatKey:false, AVLinearPCMIsBigEndianKey:false,
            AVLinearPCMIsNonInterleaved:false
        ]
        var done = false
        let output = try AVAudioFile(forWriting:url,settings:settings,commonFormat:.pcmFormatFloat32,interleaved:false)
        defer { if !done { try? FileManager.default.removeItem(at:url) } }
        var position: Int64 = 0
        while position < range.upperBound {
            try Task.checkCancellation()
            let end = position < range.lowerBound ? range.lowerBound : range.upperBound
            try input.read(into:buffer,frameCount:UInt32(min(65536,end-position)))
            guard buffer.frameLength > 0 else { throw AudioProblem("音频读取中断，未保存。") }
            if position >= range.lowerBound { try output.write(from:buffer) }
            position += Int64(buffer.frameLength)
        }
        done = true
    }

    // Transfer packed PCM without a float round-trip or any influence from the preview gain.
    private static func render(_ clip: Clip, range: Range<Int64>, to url: URL) throws {
        var input: AudioFileID?
        guard AudioFileOpenURL(clip.pcmURL as CFURL, .readPermission, 0, &input) == noErr, let input
        else { throw AudioProblem("无法重新打开原音频。") }
        defer { AudioFileClose(input) }
        var format = AudioStreamBasicDescription()
        var n = UInt32(MemoryLayout.size(ofValue: format))
        guard AudioFileGetProperty(input, kAudioFilePropertyDataFormat, &n, &format) == noErr,
              format.mBytesPerFrame == clip.channels * clip.bits / 8,
              format.mFramesPerPacket == 1 else { throw AudioProblem("不支持该音频的采样布局。") }
        let bigEndian = format.mFormatFlags & kAudioFormatFlagIsBigEndian != 0
        format.mFormatFlags = kAudioFormatFlagIsSignedInteger | kAudioFormatFlagIsPacked
        var output: AudioFileID?
        guard AudioFileCreateWithURL(url as CFURL, kAudioFileWAVEType, &format, [], &output) == noErr, let output
        else { throw AudioProblem("无法写入项目文件夹，请检查权限和剩余空间。") }
        var finished = false
        var open = true
        defer {
            if open { AudioFileClose(output) }
            if !finished { try? FileManager.default.removeItem(at: url) }
        }
        let frameBytes = Int(format.mBytesPerFrame)
        var buffer = [UInt8](repeating: 0, count: 16384 * frameBytes)
        let total = range.count * frameBytes
        var written = 0
        while written < total {
            let amount = min(buffer.count, total - written)
            var size = UInt32(amount)
            let status = AudioFileReadBytes(input, false, range.lowerBound * Int64(frameBytes) + Int64(written), &size, &buffer)
            guard (status == noErr || status == kAudioFileEndOfFileError), size == amount else {
                throw AudioProblem("音频读取中断，未保存。")
            }
            if bigEndian {
                let width = clip.bits / 8
                for i in stride(from: 0, to: amount, by: width) { buffer.swapAt(i, i + width - 1) }
            }
            guard AudioFileWriteBytes(output, false, Int64(written), &size, buffer) == noErr, size == amount
            else { throw AudioProblem("写入中断，请检查项目磁盘。") }
            written += amount
        }
        let status = AudioFileClose(output)
        open = false
        guard status == noErr else { throw AudioProblem("无法完成 WAV 写入。") }
        finished = true
    }
}
