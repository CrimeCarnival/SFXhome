import Foundation
import AVFoundation

@main
struct Checks {
    static func require(_ ok: Bool, _ label: String) throws {
        guard ok else { throw AudioProblem("FAIL " + label) }
    }

    static func main() throws {
        let fm = FileManager.default
        let args = CommandLine.arguments
        let root = URL(fileURLWithPath: args[1], isDirectory: true)
        let inputs = args.count > 3 ? URL(fileURLWithPath: args[3], isDirectory: true) : root.appendingPathComponent("Originals")
        let project = root.appendingPathComponent("Project")
        let source1 = inputs.appendingPathComponent("01 Door Lock.wav")
        let source2 = inputs.appendingPathComponent("02 Window Rain.wav")
        let span = Region(first: 1737600, last: 1929600)
        let sound1 = project.appendingPathComponent("SFXhome Audio/01 Door Lock_full_v01.wav")
        let sound2 = project.appendingPathComponent("SFXhome Audio/02 Window Rain_036200-040200_v01.wav")
        if args[2] == "reopen" || args[2] == "play" {
            let click = try Clip(sound1)
            let rain = try Clip(sound2)
            try require(click.frames == 19200 && rain.frames == 192000, "saved audio lengths")
            try require(rain.peaks.max()! > 0.18 && click.peaks.max()! > 0.15, "non-silent")
            print("PASS reopen \(click.duration)s + \(rain.duration)s. Source reachable = \(fm.fileExists(atPath: source2.path))")
            if args[2] == "play" {
                let player = Audition()
                player.volume = 0.25
                for clip in [click, rain] {
                    var finished = false
                    let start = Date()
                    let preview = clip.frames == 192000 ? 2400..<Int64(clip.frames-2400) : 0..<clip.frames
                    try player.play(clip, frames: preview) { finished = true }
                    var peakFrame = preview.lowerBound
                    while !finished && Date().timeIntervalSince(start) < clip.duration + 3 {
                        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.01))
                        peakFrame = max(peakFrame, player.playhead)
                    }
                    let elapsed = Date().timeIntervalSince(start)
                    try require(finished && peakFrame > preview.lowerBound && elapsed >= Double(preview.count)/clip.rate - 0.1, "playback")
                    print("PASS dataPlayedBack \(clip.channels)ch, \(elapsed)s, playhead reached \(peakFrame)/\(preview.upperBound)")
                }
            }
            return
        }
        try fm.createDirectory(at: project, withIntermediateDirectories: false)
        let click = try Clip(source1)
        let rain = try Clip(source2)
        try require(click.duration == 0.4 && rain.duration == 120, "duration")
        try require(rain.frame(36.2) == span.first && rain.frame(40.2) == span.last, "selection bounds")
        try require(rain.peaks.count == 65536 && rain.peaks.last! > 0, "full waveform")
        try require(Region(first: 2, last: 2).range(in: click) == nil && Region(last: 17).range(in: click) == nil, "invalid selection")
        let full = try ProjectAudio.save(click, selection: Region(), project: project)
        let cut = try ProjectAudio.save(rain, selection: span, project: project)
        try require(full.url.resolvingSymlinksInPath().path == sound1.resolvingSymlinksInPath().path &&
                    cut.url.resolvingSymlinksInPath().path == sound2.resolvingSymlinksInPath().path, "paths")
        try require(Data(contentsOf: full.url) == Data(contentsOf: source1), "intact file")
        try require(cut.frames == 192000, "4 second clip")
        let again = try ProjectAudio.save(rain, selection: span, project: project)
        try require(again.url.lastPathComponent.hasSuffix("v02.wav"), "no overwrite")
        try cut.verify()
        try rain.stamp.verify(source2)
        let extended = try ProjectAudio.save(rain, selection: Region(first: span.first, last: rain.frame(40.7)), project: project)
        try require(extended.frames == 216000, "longer tail")
        try cut.verify()
        let unsafe = project.appendingPathComponent("Unsupported.fcpbundle")
        try fm.createDirectory(at: unsafe, withIntermediateDirectories: false)
        try require((try? ProjectAudio.save(click, selection: Region(), project: unsafe)) == nil, "reject library")
        print("PASS waveform, full file, selection, versioning, extension, .fcpbundle protection")
        let formats = try fm.contentsOfDirectory(at: root.appendingPathComponent("Formats"), includingPropertiesForKeys: nil)
        for url in formats {
            let clip = try Clip(url)
            try require(clip.peaks.last! > 0.49, "last sample")
            let partial = Region(first: 7, last: clip.frames)
            let delivery = try ProjectAudio.save(clip, selection: partial, project: project)
            let decoded = try AVAudioFile(forReading: delivery.url)
            let original = try AVAudioFile(forReading: url.deletingPathExtension().appendingPathExtension("wav"))
            original.framePosition = 7
            let a = AVAudioPCMBuffer(pcmFormat: original.processingFormat, frameCapacity: UInt32(delivery.frames))!
            let b = AVAudioPCMBuffer(pcmFormat: decoded.processingFormat, frameCapacity: UInt32(delivery.frames))!
            try original.read(into: a)
            try decoded.read(into: b)
            try require(a.frameLength == b.frameLength && Int64(b.frameLength) == delivery.frames, "matrix length")
            for ch in 0..<clip.channels {
                try require(memcmp(a.floatChannelData![ch], b.floatChannelData![ch], Int(b.frameLength) * 4) == 0, "PCM mismatch \(url)")
            }
        }
        try require(formats.count == 16, "matrix count")
        print("PASS sample-exact 16 WAV/AIFF cases (44.1/48 kHz, 1/2 channels, 16/24 bit)")
    }
}
