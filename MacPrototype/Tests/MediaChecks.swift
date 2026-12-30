import AVFoundation
import Foundation

@main
struct MediaChecks {
    static func check(_ ok: Bool, _ label: String) throws {
        guard ok else { throw AudioProblem(label) }
    }

    // Only called with the five-second generated fixtures and their exports.
    static func samples(_ url: URL) throws -> [[Float]] {
        let file = try AVAudioFile(forReading: url)
        guard file.length > 0, file.length < 500000,
              let buffer = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: UInt32(file.length))
        else { throw AudioProblem("unexpected fixture size") }
        try file.read(into: buffer)
        guard let data = buffer.floatChannelData, buffer.frameLength == file.length else { throw AudioProblem("short read") }
        return (0..<Int(buffer.format.channelCount)).map {
            Array(UnsafeBufferPointer(start: data[$0], count: Int(buffer.frameLength)))
        }
    }

    static func audit(_ source: MediaSource, track: Int, number: Int, project: URL, reference: [[Float]]) async throws -> URL? {
        let clip = try await source.clip(track: track)
        let mono = number == 14 || number == 15 || track == 1
        try check(clip.rate == (number == 14 || number == 15 ? 44100 : 48000), "rate")
        try check(clip.channels == (mono ? 1 : 2), "channel count")
        try check(abs(clip.duration - 5) < 0.08, "duration \(clip.duration)")
        try check(clip.peaks.count == 65536 && clip.peaks.max()! > 0.035, "waveform")
        if number == 16 { try check(clip.preview?.sourceChannels == 6, "downmix source") }
        let start = clip.frame(0.375)
        let end = clip.frame(4.375)
        let whole = try ProjectAudio.save(clip, selection: Region(), project: project)
        let cut = try ProjectAudio.save(clip, selection: Region(first: start, last: end), project: project)
        try check(cut.frames == Int64(clip.rate * 4) && whole.frames == clip.frames, "export length")
        try check(whole.url.pathExtension == "wav" && cut.url.pathExtension == "wav", "extension")
        if source.trackCount > 1 {
            try check(whole.url.lastPathComponent.contains("_T\(track+1)_"), "track name")
        }
        let a = try samples(whole.url)
        let b = try samples(cut.url)
        for channel in a.indices {
            try check(b[channel] == Array(a[channel][Int(start)..<Int(end)]), "wrong range, channel \(channel)")
        }
        if [1,3,5,12].contains(number) {
            try check(a == reference, "lossless PCM differs from WAV")
        }
        let head = b[0].prefix(Int(clip.rate / 3)).map { abs($0) }.max()!
        let tail = b.last!.suffix(Int(clip.rate / 3)).map { abs($0) }.max()!
        try check(track == 1 ? head < 0.001 : head > 0.03, "wrong first marker")
        try check(tail > 0.03, "missing end marker")
        if !mono {
            try check(b[1].prefix(15000).allSatisfy { abs($0) < 0.01 } &&
                      b[0].suffix(15000).allSatisfy { abs($0) < 0.01 }, "channel crossover")
        }
        try clip.verify()
        print("PASS \(source.url.lastPathComponent) T\(track+1) \(clip.frames) frames -> \(cut.frames) cut \(clip.channels)ch \(clip.bits)bit")
        return clip.preview?.url
    }

    static func main() async {
        let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let dir = URL(fileURLWithPath: CommandLine.arguments[2], isDirectory: true)
        let fm = FileManager.default
        var failures = 0
        var cases = 0
        do {
            let files = try fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)
                .sorted { $0.lastPathComponent < $1.lastPathComponent }
            try check(files.count == 18, "wrong fixture count")
            let reference = try samples(dir.appendingPathComponent("01 Reference.wav"))
            for file in files {
                guard let number = Int(file.lastPathComponent.prefix(2)) else { throw AudioProblem("fixture name") }
                do {
                    try check(MediaSource.extensions.contains(file.pathExtension.lowercased()), "unsupported extension")
                    let original = try FileStamp(file)
                    if number == 9 || number == 18 {
                        do {
                            _ = try await MediaSource(file).clip()
                        } catch {
                            if number == 9 { try check(error.localizedDescription.contains("没有找到音轨"), "unexpected missing track error") }
                            print("PASS rejected \(file.lastPathComponent) \(error.localizedDescription)")
                            cases += 1
                            continue
                        }
                        throw AudioProblem("should have been rejected")
                    }
                    let source = try await MediaSource(file)
                    try check(source.trackCount == (number == 13 ? 2 : 1), "track count")
                    for index in 0..<source.trackCount {
                        let temp = try await audit(source, track: index, number: number, project: root, reference: reference)
                        if let temp { try check(!fm.fileExists(atPath: temp.path), "preview not released") }
                        cases += 1
                    }
                    try original.verify(file)
                } catch {
                    failures += 1
                    print("FAIL \(file.lastPathComponent): \(error.localizedDescription)")
                }
            }
            let project = root.appendingPathComponent(ProjectAudio.folderName)
            let exports = try fm.contentsOfDirectory(at: project, includingPropertiesForKeys: nil)
            try check(exports.count == 34 && cases == 19 && failures == 0, "\(failures) failed, \(cases)/19 checks, \(exports.count)/34 WAVs")
            for wav in exports {
                let entry = try Clip(wav, waveform: false)
                try check(entry.frames > 0, "unreadable WAV")
            }
            print("PASS 19/19 media checks, 34 project WAVs reopened after preview release")
        } catch {
            print("FAIL \(error.localizedDescription)")
            exit(1)
        }
    }
}
