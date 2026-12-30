import AppKit
import AVFoundation
import AudioToolbox

// Opening and decoding are separate so users can pick another track even if the first fails.
struct MediaSource {
    static let movies: Set<String> = ["mp4", "m4v", "mov"]
    static let extensions = ["wav", "wave", "aiff", "aif", "aifc", "caf",
                             "mp3", "flac", "m4a", "aac"] + movies.sorted()
    let url: URL
    private let stamp: FileStamp
    private let asset: AVURLAsset?
    private let direct: AVAudioFile?
    private let tracks: [AVAssetTrack]
    var trackCount: Int { max(1, tracks.count) }

    init(_ url: URL) async throws {
        self.url = url
        stamp = try FileStamp(url)
        try Task.checkCancellation()
        let ext = url.pathExtension.lowercased()
        if ["wav", "wave", "aiff", "aif", "aifc", "caf", "mp3", "flac"].contains(ext),
           let file = try? AVAudioFile(forReading: url),
           Clip.isPackedPCM(file.fileFormat.streamDescription.pointee) || Clip.canStream(file,at:url) {
            asset = nil
            direct = file
            tracks = []
            return
        }
        let input = AVURLAsset(url: url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])
        do {
            guard try await !input.load(.hasProtectedContent) else {
                throw AudioProblem("这个文件受保护，无法提取声音。")
            }
            tracks = try await input.loadTracks(withMediaType: .audio)
            guard !tracks.isEmpty else { throw AudioProblem("没有找到音轨。请换一个带声音的文件。") }
        } catch let problem as AudioProblem { throw problem }
        catch {
            try Task.checkCancellation()
            throw AudioProblem("无法读取音轨。请检查文件是否损坏或编码是否受 macOS 支持。")
        }
        if ext == "m4a", tracks.count == 1, let file = try? AVAudioFile(forReading:url),
           Clip.canStream(file,at:url) {
            direct = file
            asset = nil
        } else {
            direct = nil
            asset = input
        }
    }

    func clip(track index: Int = 0, waveform: Bool = true) async throws -> Clip {
        try Task.checkCancellation()
        guard index >= 0 && index < trackCount else { throw AudioProblem("音轨不存在，请重新打开文件。") }
        guard let asset else { return try Clip(url,waveform:waveform,opened:direct,original:stamp) }
        try stamp.verify(url)
        let track = tracks[index]
        let descriptions = try await track.load(.formatDescriptions)
        guard let desc = descriptions.first,
              let info = CMAudioFormatDescriptionGetStreamBasicDescription(desc)?.pointee,
              info.mSampleRate.isFinite, info.mSampleRate > 0, info.mChannelsPerFrame > 0
        else { throw AudioProblem("无法识别这条音轨的格式，请换一条音轨。") }
        try Task.checkCancellation()
        let pcm = try PreviewPCM(asset: asset, track: track, index: index, count: trackCount, info: info)
        try stamp.verify(url)
        let result = try Clip(url, waveform:waveform, preview: pcm)
        try stamp.verify(url)
        return result
    }
}

// One seekable PCM file for drawing, playback and export. Never exposed as the drag URL.
// The app only owns this newly created scratch file, never the original or project WAV.
final class PreviewPCM {
    let url: URL
    let trackIndex: Int
    let trackCount: Int
    let sourceChannels: Int
    private var termination: NSObjectProtocol?
    private var owned = false

    init(asset: AVURLAsset, track: AVAssetTrack, index: Int, count: Int,
         info: AudioStreamBasicDescription) throws {
        url = FileManager.default.temporaryDirectory.appendingPathComponent("SFXhome-preview-\(UUID().uuidString).caf")
        trackIndex = index
        trackCount = count
        sourceChannels = Int(info.mChannelsPerFrame)
        let channels = min(sourceChannels, 2)
        let settings: [String: Any] = [
            AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: info.mSampleRate,
            AVNumberOfChannelsKey: channels, AVLinearPCMBitDepthKey: 24,
            AVLinearPCMIsFloatKey: false, AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false
        ]
        let reader = try AVAssetReader(asset: asset)
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: settings)
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { throw AudioProblem("系统无法解码这条音轨。") }
        reader.add(output)
        guard reader.startReading() else { throw AudioProblem("无法读取声音，请检查媒体编码和读取权限。") }
        defer { if reader.status == .reading { reader.cancelReading() } }

        let stride = UInt32(channels * 3)
        var format = AudioStreamBasicDescription(mSampleRate: info.mSampleRate, mFormatID: kAudioFormatLinearPCM,
            mFormatFlags: kAudioFormatFlagIsSignedInteger | kAudioFormatFlagIsPacked,
            mBytesPerPacket: stride, mFramesPerPacket: 1, mBytesPerFrame: stride,
            mChannelsPerFrame: UInt32(channels), mBitsPerChannel: 24, mReserved: 0)
        var handle: AudioFileID?
        guard AudioFileCreateWithURL(url as CFURL, kAudioFileCAFType, &format, [], &handle) == noErr,
              let handle else { throw AudioProblem("无法创建试听文件，请检查 Mac 的可用空间。") }
        owned = true
        let path = url
        termination = NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification,
                                                              object: nil, queue: nil) { _ in
            try? FileManager.default.removeItem(at: path)
        }
        var open = true
        defer { if open { AudioFileClose(handle) } }
        var bytes: Int64 = 0
        var buffer: [UInt8] = []
        while true {
            try Task.checkCancellation()
            let more = try autoreleasepool { () throws -> Bool in
                guard let sample = output.copyNextSampleBuffer() else { return false }
                let frames = CMSampleBufferGetNumSamples(sample)
                if frames == 0 { return true }
                guard let desc = CMSampleBufferGetFormatDescription(sample),
                      let actual = CMAudioFormatDescriptionGetStreamBasicDescription(desc)?.pointee,
                      actual.mFormatID == kAudioFormatLinearPCM, actual.mSampleRate == format.mSampleRate,
                      actual.mChannelsPerFrame == format.mChannelsPerFrame,
                      actual.mBytesPerFrame == stride, actual.mBitsPerChannel == 24,
                      actual.mFormatFlags & (kAudioFormatFlagIsBigEndian | kAudioFormatFlagIsNonInterleaved |
                                               kAudioFormatFlagIsFloat) == 0,
                      let block = CMSampleBufferGetDataBuffer(sample)
                else { throw AudioProblem("这条音轨的采样格式不受支持。") }
                let size = CMBlockBufferGetDataLength(block)
                guard size == frames * Int(stride), size <= Int(UInt32.max),
                      bytes / Int64(stride) + Int64(frames) <= Int64(UInt32.max)
                else { throw AudioProblem("音轨过长或不完整，无法生成试听文件。") }
                if buffer.count < size { buffer = [UInt8](repeating: 0, count: size) }
                var amount = UInt32(size)
                let status = buffer.withUnsafeMutableBytes { raw -> OSStatus in
                    let address = raw.baseAddress!
                    let copied = CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: size, destination: address)
                    guard copied == noErr else { return copied }
                    return AudioFileWriteBytes(handle, false, bytes, &amount, address)
                }
                guard status == noErr, amount == size else {
                    throw AudioProblem("写入试听文件失败，请检查 Mac 的可用空间。")
                }
                bytes += Int64(size)
                return true
            }
            if !more { break }
        }
        try Task.checkCancellation()
        guard reader.status == .completed, bytes > 0 else {
            throw AudioProblem("音轨为空或解码中断。请尝试其他音轨或检查文件。")
        }
        open = false
        guard AudioFileClose(handle) == noErr else { throw AudioProblem("无法写完试听文件，请检查 Mac 的可用空间。") }
    }

    deinit {
        if let termination { NotificationCenter.default.removeObserver(termination) }
        if owned { try? FileManager.default.removeItem(at: url) }
    }
}
