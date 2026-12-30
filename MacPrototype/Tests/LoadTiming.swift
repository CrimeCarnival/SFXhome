import AVFoundation
import Foundation

@main
enum LoadTiming {
    static func now() -> Double { ProcessInfo.processInfo.systemUptime * 1000 }
    static func main() async throws {
        let args = CommandLine.arguments
        let paths = try JSONDecoder().decode([String].self, from: Data(contentsOf: URL(fileURLWithPath: args[1])))
        let fast = args.contains("--deferred")
        print("index ext MiB seconds probeMS clipMS openAgainMS directOpenMS firstReadMS directFrames originalFrames peaksMS")
        for (i,path) in paths.enumerated() {
            let url = URL(fileURLWithPath:path,isDirectory:false)
            do {
                let begin = now()
                let source = try await MediaSource(url)
                let probe = now()
                let clip = try await source.clip(waveform:!fast)
                let ready = now()
                _ = try Audition.prepare(clip)
                let reopened = now()
                let file = try AVAudioFile(forReading:url)
                let length = file.length
                let open = now()
                guard let buffer = AVAudioPCMBuffer(pcmFormat:file.processingFormat,frameCapacity:4096) else { exit(2) }
                try file.read(into:buffer)
                let read = now()
                let values = [Double(clip.stamp.size)/1048576,clip.duration,probe-begin,ready-probe,reopened-ready,open-reopened,read-open]
                if fast { _ = try clip.detailedPeaks() }
                print(i,url.pathExtension.lowercased(),values.map{String(format:"%.1f",$0)}.joined(separator:" "),length,clip.frames,Int(now()-read))
            } catch { print(i, "error",error.localizedDescription) }
            fflush(stdout)
        }
    }
}
